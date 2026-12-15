using ILWorkFlow.Tests.Infrastructure;
using static ILWorkFlow.Tests.Infrastructure.LiveApi;

namespace ILWorkFlow.Tests;

/// <summary>
/// Runs every sample <c>.http</c> file end to end against the live API, exactly as written, so a sample cannot drift from the
/// API. The runner fills what a person would paste: <c>@xxxId</c> and <c>@xxxGroupId</c> from the <c>configured-xxx</c> users and
/// groups that Authentication.http creates, and a fresh value for every <c>...DefinitionId</c> so the file can run again. Requests marked <c># @expect 400</c>
/// must fail that way. Requires the users from Authentication.http and <c>ElsaApi:Enabled</c> (on in Development): the samples
/// log in through Elsa's own login endpoint.
/// </summary>
public sealed class HttpFileSequenceTests(ITestOutputHelper output) : IDisposable
{
    private static readonly string[] FinishedNames = ["finishedInstance"];

    private readonly LiveApi api = new(TimeSpan.FromSeconds(30));
    private readonly Dictionary<string, JsonNode?> responses = new();
    private readonly Dictionary<string, string> variables = new();

    public void Dispose() => api.Dispose();

    /// <param name="files">One sample, or several that run in sequence separated by "+" (the second uses the first's workflow).</param>
    [Theory]
    [InlineData("Workflow-Configuration.http+Ticket-Workflow.http")]
    [InlineData("Assignment-Policies.http")]
    [InlineData("Attribute-Rules.http")]
    [InlineData("Fork-Join-Example.http")]
    [InlineData("Parallel-Approvals.http")]
    [InlineData("Groups.http")]
    [InlineData("Users.http")]
    [InlineData("Roles.http")]
    [InlineData("Monitors.http")]
    [InlineData("Dashboard.http")]
    public async Task Sample_runs_end_to_end(string files)
    {
        LiveSettings.Require();
        await api.LoginAsync("admin", "admin", "password");
        foreach (var user in (await api.GetAsync("/elsa/api/identity/users"))["users"]!.AsArray())
            if (((string)user!["name"]!).StartsWith("configured-", StringComparison.Ordinal))
                variables[((string)user["name"]!)["configured-".Length..] + "Id"] = (string)user["id"]!;
        // Role ids are generated: "Agent" -> agentRoleId.
        foreach (var role in (await api.GetAsync("/api/v1/roles")).AsArray())
            variables[char.ToLowerInvariant(((string)role!["name"]!)[0]) + ((string)role["name"]!)[1..] + "RoleId"] = (string)role["id"]!;
        foreach (var group in (await api.GetAsync("/api/v1/groups")).AsArray())
            if (((string)group!["name"]!).StartsWith("configured-", StringComparison.Ordinal))
                variables[((string)group["name"]!)["configured-".Length..] + "GroupId"] = (string)group["id"]!;
        var count = await RunAsync(files.Split('+'));
        output.WriteLine($"PASS {count} requests of {files}");
    }

    private async Task<int> RunAsync(string[] files)
    {
        var count = 0;
        foreach (var filename in files)
        {
            var file = new HttpFile(Path.Combine(LiveSettings.RepoRoot, filename));
            foreach (var (key, value) in file.Variables)
            {
                if (value.StartsWith("PASTE_", StringComparison.Ordinal) && variables.ContainsKey(key)) continue; // filled by the runner
                variables[key] = key.EndsWith("efinitionId", StringComparison.Ordinal) && !value.StartsWith("PASTE_", StringComparison.Ordinal)
                    ? $"{value}-{Hex()[..8]}" // a new definition every run
                    : value;
            }
            variables["baseUrl"] = api.BaseUrl;
            if (filename == "Ticket-Workflow.http") variables["definitionId"] = (string)responses["publishConfiguration"]!["data"]!["workflow_definition_id"]!;

            foreach (var request in file.Requests)
            {
                var name = request.Name;
                var (method, url, headers, body) = HttpFile.Expand(request, variables, responses);
                var sent = url + (body is null ? "" : System.Text.Encoding.UTF8.GetString(body));
                Assert.False(sent.Contains("PASTE_", StringComparison.Ordinal),
                    $"{filename} {name}: a PASTE_ placeholder is still unfilled; run Authentication.http to create the configured-* users and groups.");
                // Tasks and finished states appear a moment after the command that causes them: retry until they do.
                // A list asserted to be empty must not wait for items.
                var isTaskList = method == "POST" && url.EndsWith("/api/v1/instance-management/tasks", StringComparison.Ordinal)
                    && !request.Template.Contains("# @assert $.data.total_count == 0", StringComparison.Ordinal);
                var isTicketTasks = method == "GET" && url.EndsWith("/tasks", StringComparison.Ordinal);
                JsonNode? result = null;
                var status = 0;
                var waiting = true;
                for (var attempt = 0; attempt < 60 && waiting; attempt++)
                {
                    (status, result) = await RawAsync(method, url, headers, body, request.Expected);
                    waiting = (isTaskList && result?["data"]?["items"]?.AsArray().Count == 0)
                        || (isTicketTasks && result?["data"]?.AsArray().Count == 0)
                        || (FinishedNames.Contains(name) && (string?)result?["data"]?["status"] != "Finished");
                    if (waiting) await Task.Delay(100, TestContext.Current.CancellationToken);
                }
                Assert.False(waiting, $"{filename} {name}: the expected task or finished state never appeared.");
                if (name == "startTicket") Assert.Equal("Suspended", (string)result!["data"]!["sub_status"]!);
                foreach (var (path, expected) in HttpFile.Assertions(request, variables, responses))
                    Assert.True(HttpFile.Read(result, path) == expected, $"{filename} {name}: {path} is {HttpFile.Read(result, path)}, expected {expected}");
                responses[name] = result;
                count++;

                if (FinishedNames.Contains(name)) Assert.Equal("APPROVE", (string)result!["data"]!["last_decision"]!);
                output.WriteLine($"PASS {filename}: {name} HTTP {status}");
            }
        }
        return count;
    }

    private static readonly HttpClient Raw = new() { Timeout = TimeSpan.FromSeconds(30) };

    private static async Task<(int Status, JsonNode? Body)> RawAsync(string method, string url, Dictionary<string, string> headers, byte[]? body, int[] expected)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), url);
        if (body is not null) request.Content = new ByteArrayContent(body);
        foreach (var (key, value) in headers)
            if (!request.Headers.TryAddWithoutValidation(key, value)) request.Content?.Headers.TryAddWithoutValidation(key, value);
        using var response = await Raw.SendAsync(request, TestContext.Current.CancellationToken);
        var status = (int)response.StatusCode;
        var raw = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(expected.Contains(status), $"{method} {url}: HTTP {status}: {Truncate(raw, 500)}");
        // Error responses with an expected status are not parsed, matching the original runner.
        return (status, status >= 400 || string.IsNullOrWhiteSpace(raw) ? null : JsonNode.Parse(raw));
    }
}
