using System.Text;
using System.Text.RegularExpressions;

namespace ILWorkFlow.Tests.Infrastructure;

/// <summary>One named request of a REST Client <c>.http</c> file, before variable expansion.</summary>
public sealed record HttpFileRequest(string Name, string Template, int[] Expected);

/// <summary>
/// Reads the MAIN SEQUENCE (everything before <c># END MAIN SEQUENCE</c>, or the whole file) of a <c>.http</c> file: every
/// request, named or not (unnamed ones are called "#n", n = section number), with <c># @expect</c> statuses. It
/// <c># @assert $.path == value</c> checks (value may use references), and expands <c>{{variable}}</c>, <c>{{$guid}}</c> and <c>{{name.response.body.$.path[0].x}}</c> references.
/// </summary>
public sealed partial class HttpFile
{
    public HttpFile(string path)
    {
        Source = File.ReadAllText(path).Split("# END MAIN SEQUENCE")[0];
        foreach (Match match in VariableRegex().Matches(Source))
            Variables[match.Groups[1].Value] = match.Groups[2].Value.TrimEnd('\r');
        var index = 0;
        foreach (var section in SectionRegex().Split(Source))
        {
            index++;
            // Every section with a live request line runs; commented-out requests ("# POST ...") do not.
            if (!RequestLineRegex().IsMatch(section.Replace("\r\n", "\n"))) continue;
            var named = NameRegex().Match(section);
            var expect = ExpectRegex().Match(section);
            var expected = expect.Success
                ? expect.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray()
                : [200, 201, 202];
            Requests.Add(new HttpFileRequest(named.Success ? named.Groups[1].Value : $"#{index}", section.Replace("\r\n", "\n"), expected));
        }
    }

    public string Source { get; }

    public Dictionary<string, string> Variables { get; } = new();

    public List<HttpFileRequest> Requests { get; } = [];

    /// <summary>Expands a request template into method, URL, headers and optional JSON body.</summary>
    public static (string Method, string Url, Dictionary<string, string> Headers, byte[]? Body) Expand(
        HttpFileRequest request, IReadOnlyDictionary<string, string> variables, IReadOnlyDictionary<string, JsonNode?> responses)
    {
        var expanded = ReferenceRegex().Replace(request.Template, match => Substitute(match.Groups[1].Value, variables, responses));
        var line = RequestLineRegex().Match(expanded);
        Assert.True(line.Success, $"{request.Name}: no request line");
        var rest = line.Groups[3].Value;
        var split = rest.IndexOf("\n\n", StringComparison.Ordinal);
        var headerText = split < 0 ? rest : rest[..split];
        var bodyText = split < 0 ? "" : rest[(split + 2)..];
        var headers = headerText.Split('\n')
            .Where(h => h.Contains(": "))
            .Select(h => h.Split(": ", 2))
            .ToDictionary(h => h[0], h => h[1].Trim());
        byte[]? body = null;
        if (!string.IsNullOrWhiteSpace(bodyText))
        {
            JsonNode.Parse(bodyText.Trim()); // the request body must be valid JSON after substitution
            body = Encoding.UTF8.GetBytes(bodyText.Trim());
        }
        return (line.Groups[1].Value, line.Groups[2].Value, headers, body);
    }

    /// <summary>The request's <c># @assert $.path == value</c> lines, with references in the value expanded.</summary>
    public static IReadOnlyList<(string Path, string Expected)> Assertions(
        HttpFileRequest request, IReadOnlyDictionary<string, string> variables, IReadOnlyDictionary<string, JsonNode?> responses) =>
        AssertRegex().Matches(request.Template)
            .Select(m => (m.Groups[1].Value, ReferenceRegex().Replace(m.Groups[2].Value.Trim(), r => Substitute(r.Groups[1].Value, variables, responses))))
            .ToList();

    /// <summary>The value at <paramref name="path"/> (<c>$.a.b[0].c</c>) as text: strings bare, null as "null", else JSON.</summary>
    public static string Read(JsonNode? node, string path)
    {
        foreach (Match segment in PathRegex().Matches(path.TrimStart('$', '.')))
            node = segment.Groups[2].Success ? node?[int.Parse(segment.Groups[2].Value)] : node?[segment.Groups[1].Value];
        return Text(node);
    }

    private static string Text(JsonNode? value) => value switch
    {
        null => "null",
        JsonValue v when v.TryGetValue<string>(out var s) => s,
        _ => value.ToJsonString(),
    };

    private static string Substitute(string expression, IReadOnlyDictionary<string, string> variables, IReadOnlyDictionary<string, JsonNode?> responses)
    {
        if (expression == "$guid") return Guid.NewGuid().ToString();
        if (variables.TryGetValue(expression, out var variable)) return variable;
        var parts = expression.Split(".response.body.$.", 2);
        Assert.True(parts.Length == 2 && responses.ContainsKey(parts[0]), $"Unresolved reference {{{{{expression}}}}}");
        var value = responses[parts[0]];
        foreach (Match segment in PathRegex().Matches(parts[1]))
            value = segment.Groups[2].Success ? value![int.Parse(segment.Groups[2].Value)] : value![segment.Groups[1].Value];
        return Text(value);
    }

    [GeneratedRegex(@"^@(\w+)\s*=\s*(.*)$", RegexOptions.Multiline)]
    private static partial Regex VariableRegex();

    [GeneratedRegex(@"^###.*$", RegexOptions.Multiline)]
    private static partial Regex SectionRegex();

    [GeneratedRegex(@"^# @name (\w+)\r?$", RegexOptions.Multiline)]
    private static partial Regex NameRegex();

    [GeneratedRegex(@"^# @expect ([\d ]+)\r?$", RegexOptions.Multiline)]
    private static partial Regex ExpectRegex();

    [GeneratedRegex(@"^# @assert (\$\S*) == (.*?)\r?$", RegexOptions.Multiline)]
    private static partial Regex AssertRegex();

    [GeneratedRegex(@"\{\{(.*?)\}\}")]
    private static partial Regex ReferenceRegex();

    [GeneratedRegex(@"^(GET|POST|PUT|PATCH|DELETE|HEAD) (\S+)\n(.*)", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex RequestLineRegex();

    [GeneratedRegex(@"(\w+)|\[(\d+)\]")]
    private static partial Regex PathRegex();
}
