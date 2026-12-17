using ILWorkFlow.Tests.Infrastructure;
using static ILWorkFlow.Tests.Infrastructure.LiveApi;

namespace ILWorkFlow.Tests;

/// <summary>
/// Live checks for the configuration contract: ONE save endpoint keyed by workflow_definition_id / workflow_version (the Elsa version number).
/// <list type="bullet">
/// <item>No IDs: new definition with a generated ID and its first version.</item>
/// <item>workflow_definition_id only: that definition, or its next version once the latest is published (409 while a draft exists).</item>
/// <item>Both IDs: update that draft version.</item>
/// <item>Revision is internal: returned, grows on every save and publish, never sent by clients.</item>
/// </list>
/// Tests write camelCase; <see cref="LiveApi"/> converts to the snake_case wire names (workflowDefinitionId = workflow_definition_id).
/// </summary>
public sealed class ConfigurationVersionTests(ITestOutputHelper output)
{
    [Fact]
    public async Task OneSaveEndpoint_CreatesAndUpdates_ByDefinitionAndVersionNumber()
    {
        LiveSettings.Require();
        using var api = new LiveApi(TimeSpan.FromSeconds(60));
        await api.LoginAsync("admin", "admin", "password");
        var groupId = await EnsureApproverGroupAsync(api);

        JsonNode Setup(string name) => Node(new
        {
            startStage = "A",
            stages = new[]
            {
                new
                {
                    stageKey = "A", stageTitle = name,
                    assignment = new { policy = "Bucket", groups = new[] { groupId } },
                    actions = new[]
                    {
                        new { actionKey = "APPROVE", actionLabel = "Approve", kind = "End" },
                        new { actionKey = "REJECT", actionLabel = "Reject", kind = "End" },
                    },
                },
            },
        });
        Task<JsonNode> Save(object? definitionId, int? versionId, string name, string? actor = "admin", params int[] expected)
        {
            var body = new JsonObject { ["configuration"] = Setup(name) };
            if (definitionId is not null) body["workflowDefinitionId"] = definitionId.ToString();
            if (versionId is not null) body["workflowVersion"] = versionId.Value;
            return api.PostAsync("/api/v1/workflow-configurations", body, actor, expected);
        }
        Task<JsonNode> Get(object definitionId, int? version = null, string? actor = "admin", params int[] expected)
        {
            var body = new JsonObject { ["workflowDefinitionId"] = definitionId.ToString() };
            if (version is not null) body["workflowVersion"] = version.Value;
            return api.PostAsync("/api/v1/workflow-configurations/get", body, actor, expected);
        }
        // validate, publish and unpublish: the version goes in the body.
        Task<JsonNode> Act(string verb, JsonNode config, params int[] expected) => api.PostAsync($"/api/v1/workflow-configurations/{verb}",
            new { workflowDefinitionId = (string)config["workflowDefinitionId"]!, workflowVersion = (int)config["workflowVersion"]! }, "admin", expected);

        // 1. No IDs: generated definition, first version, revision starts at 1. Retired fields are not exposed.
        var generated = await Save(null, null, "Generated");
        Assert.False(string.IsNullOrEmpty((string?)generated["workflowDefinitionId"]));
        Assert.Equal(1, (int)generated["workflowVersion"]!);
        Assert.Equal(1L, (long)generated["revision"]!);
        Assert.False((bool)generated["isPublished"]!);
        foreach (var retired in new[] { "id", "definitionId", "definitionVersionId", "definitionVersion", "workflowVersionId", "versionNumber" })
            Assert.False(generated.AsObject().ContainsKey(retired), $"retired field '{retired}' leaked into the response");

        // 2. Definition ID only, new definition: the caller's ID is honoured.
        var definitionId = "versions-" + Hex()[..12];
        var v1 = await Save(definitionId, null, "First");
        Assert.Equal(definitionId, (string)v1["workflowDefinitionId"]!);
        Assert.Equal(1, (int)v1["workflowVersion"]!);
        Assert.Equal(1L, (long)v1["revision"]!);

        // 3. Both IDs update the same version: the version ID stays, revision appends.
        var v1b = await Save(definitionId, (int)v1["workflowVersion"]!, "Renamed");
        Assert.Equal(1, (int)v1b["workflowVersion"]!);
        Assert.Equal(2L, (long)v1b["revision"]!);
        Assert.Equal("Renamed", (string)v1b["configuration"]!["stages"]![0]!["stageTitle"]!);
        var v1c = await Save(definitionId, (int)v1["workflowVersion"]!, "Renamed again");
        Assert.Equal(3L, (long)v1c["revision"]!);
        Assert.Equal(1, (int)v1c["workflowVersion"]!);
        Assert.Equal(v1c.ToJsonString(), (await Get(definitionId, 1)).ToJsonString());
        // GET without a version returns the latest version.
        Assert.Equal(v1c.ToJsonString(), (await Get(definitionId)).ToJsonString());
        await Get("no-such-definition", null, "admin", 404);
        await api.PostAsync("/api/v1/workflow-configurations/get", new JsonObject { ["workflowVersion"] = 1 }, "admin", 400); // definition required

        // 4. Definition ID only for an existing definition: refused.
        await Save(definitionId, null, "Second draft", "admin", 409);

        // 5. Bad requests.
        await Save(null, (int)v1["workflowVersion"]!, "x", "admin", 400);                // version without a definition ID
        await Save(definitionId, 999, "x", "admin", 404);                          // unknown version number
        await Save(generated["workflowDefinitionId"], 2, "x", "admin", 404);                   // that definition has no version 2
        foreach (var retired in new[] { "definitionId", "id", "expectedRevision", "workflowVersionId" })     // retired names must not silently create a stray definition
        {
            var body = new JsonObject { ["workflowDefinitionId"] = definitionId, ["workflowVersion"] = 1, ["configuration"] = Setup("x") };
            body[retired] = retired == "definitionId" ? "other" : 0;
            await api.PostAsync("/api/v1/workflow-configurations", body, "admin", 400);
        }
        await api.PostAsync("/api/v1/workflow-configurations", new JsonObject { ["workflowDefinitionId"] = definitionId }, "admin", 400); // configuration required

        // 6. Validate, then publish. Publish is idempotent; revision appends once per transition.
        Assert.True((bool)(await Act("validate", v1c))["valid"]!);
        var published = await Act("publish", v1c);
        Assert.True((bool)published["isPublished"]!);
        Assert.Equal(4L, (long)published["revision"]!);
        Assert.Equal(4L, (long)(await Act("publish", v1c))["revision"]!);

        // 7. A published version is immutable.
        await Save(definitionId, (int)v1["workflowVersion"]!, "x", "admin", 409);

        // 8. Definition ID only, once the latest version is published: the next version opens as a draft. One draft at a time.
        var v2 = await Save(definitionId, null, "Second version");
        Assert.Equal((2, false), ((int)v2["workflowVersion"]!, (bool)v2["isPublished"]!));
        Assert.Equal(2, (int)(await Get(definitionId))["workflowVersion"]!);
        await Save(definitionId, null, "x", "admin", 409);
        // Unpublishing version 1 now would leave two drafts: refused while a newer version exists.
        await Act("unpublish", v1c, 409);

        // 9. Permissions and unknown targets.
        await api.LoginAsync("approver", "config-version-approver@example.com", "Password123!");
        await Save(null, null, "x", "approver", 403);
        await Get(definitionId, 1, "approver", 403);
        await Get(definitionId, 999, "admin", 404);
        await api.SendAsync("POST", $"/api/v1/workflow-configurations/{definitionId}/versions/999/publish", null, "admin", 404);
        await api.SendAsync("POST", "/api/v1/workflow-configurations", new JsonObject { ["configuration"] = Setup("x") }, null, 401);

        output.WriteLine("PASS configuration versions: generated and named definitions, update by version, new version by omission, revision appends, publish rules");
    }

    /// <summary>A local Approver without configuration rights: eligible as a member and used for the 403 checks.</summary>
    /// <summary>A group with one approver in it (configurations name groups, never users).</summary>
    private static async Task<string> EnsureApproverGroupAsync(LiveApi api)
    {
        var userId = await EnsureApproverAsync(api);
        const string name = "config-version-approvers";
        var group = (await api.PostAllAsync("/api/v1/groups/get")).FirstOrDefault(g => (string)g!["name"]! == name)
            ?? await api.PostAsync("/api/v1/groups", new { name, addUsers = new[] { userId } });
        return group["id"]!.ToString();
    }

    private static async Task<string> EnsureApproverAsync(LiveApi api)
    {
        var role = (await api.PostAsync("/api/v1/roles/get", null)).AsArray().FirstOrDefault(r => (string)r!["name"]! == "Approver")
            ?? await api.PostAsync("/api/v1/roles", new
            {
                name = "Approver",
                permissions = new[] { "user-tasks:view", "user-tasks:claim", "user-tasks:complete" },
            });
        const string name = "config-version-approver";
        var user = (await api.PostAllAsync("/api/v1/users/get", new() { ["search"] = $"{name}@example.com" })).FirstOrDefault()
            ?? await api.PostAsync("/api/v1/users", new
            {
                empId = "TEST-" + name, name, email = $"{name}@example.com", password = "Password123!", role = role!["id"]!.ToString(),
            });
        return user!["id"]!.ToString();
    }
}
