using ILWorkFlow.Tests.Infrastructure;
using static ILWorkFlow.Tests.Infrastructure.LiveApi;

namespace ILWorkFlow.Tests;

/// <summary>
/// Live checks for the configuration contract: ONE save endpoint keyed by workflow_definition_id / workflow_version (the Elsa version number).
/// <list type="bullet">
/// <item>No IDs: new definition with a generated ID and its first version.</item>
/// <item>workflow_definition_id only: that definition, or its next version once the latest is published (400 while a draft exists).</item>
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
            var body = new JsonObject { ["configuration"] = Setup(name), ["attrConfigVersionId"] = 1 };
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

        // 1. No IDs: refused. The workflow's attributes come from an attribute configuration, which belongs to a named definition.
        await Save(null, null, "Generated", "admin", 400);

        // 2. Definition ID only, new definition: the caller's ID is honoured. Its attribute configuration (the office saves it;
        //    here the Development seed) must exist first, and attr_config_version_id is required.
        var definitionId = "versions-" + Hex()[..12];
        await api.PostAsync("/api/v1/dev/attribute-configurations", Node(new
        {
            workFlowDefinitionId = definitionId, attrConfigVersionId = 1, status = "ACTIVE",
            configuration = new { section = new[] { new { sectionSequence = 1, sectionCode = "MAIN", sectionTitle = "Main", attributes = new[]
            {
                new { sequence = 1, attributeKey = "amount", displayName = "Amount", dataType = "Decimal", isMandatory = true, applicableInWorkflow = true },
            } } } },
        }));
        await api.PostAsync("/api/v1/workflow-configurations", new JsonObject { ["workflowDefinitionId"] = definitionId, ["configuration"] = Setup("x") },
            "admin", 400); // attr_config_version_id required
        var v1 = await Save(definitionId, null, "First");
        foreach (var retired in new[] { "id", "definitionId", "definitionVersionId", "definitionVersion", "workflowVersionId", "versionNumber" })
            Assert.False(v1.AsObject().ContainsKey(retired), $"retired field '{retired}' leaked into the response");
        // The workflow's attributes are the attribute configuration's applicable ones, typed by data_type.
        Assert.Equal("[{\"key\":\"amount\",\"type\":\"Number\",\"required\":true}]", v1["configuration"]!["attributes"]!.ToJsonString());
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
        await Save(definitionId, null, "Second draft", "admin", 400);

        // 5. Bad requests.
        await Save(null, (int)v1["workflowVersion"]!, "x", "admin", 400);                // version without a definition ID
        await Save(definitionId, 999, "x", "admin", 404);                          // unknown version number
        await Save(definitionId, 2, "x", "admin", 404);                            // that definition has no version 2 yet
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
        await Save(definitionId, (int)v1["workflowVersion"]!, "x", "admin", 400);

        // 8. Definition ID only, once the latest version is published: the next version opens as a draft. One draft at a time.
        var v2 = await Save(definitionId, null, "Second version");
        Assert.Equal((2, false), ((int)v2["workflowVersion"]!, (bool)v2["isPublished"]!));
        Assert.Equal(2, (int)(await Get(definitionId))["workflowVersion"]!);
        await Save(definitionId, null, "x", "admin", 400);
        // Unpublishing version 1 is refused while a newer version exists: publishing that one retires it.
        await Act("unpublish", v1c, 400);
        await Act("update-state", v1c, 400);

        // update-state moves a version one way: draft, published, retired. A retired one (replaced or unpublished) stays retired.
        Assert.True((bool)(await Act("update-state", v2))["isPublished"]!);
        await Act("update-state", v1c, 400);
        await Act("publish", v1c, 400);
        Assert.False((bool)(await Act("update-state", v2))["isPublished"]!);
        await Act("update-state", v2, 400);
        await Act("publish", v2, 400);
        await Act("unpublish", v2, 400);
        await Save(definitionId, 2, "x", "admin", 400);
        // With nothing published any more, the next version still opens, and publishes.
        var v3 = await Save(definitionId, null, "Third version");
        Assert.Equal(3, (int)v3["workflowVersion"]!);
        await Save(definitionId, 3, "Third version, edited");
        Assert.True((bool)(await Act("publish", v3))["isPublished"]!);
        var versions = (await api.PostAsync("/api/v1/workflow-configurations/get-version", new { workflowDefinitionId = definitionId })).AsArray();
        Assert.Equal(["Retired", "Retired", "Published"], versions.Select(v => (string)v!["status"]!));

        // 9. Permissions and unknown targets.
        await api.LoginAsync("approver", "config-version-approver@example.com", "Password123!");
        await Save(null, null, "x", "approver", 403);
        await Get(definitionId, 1, "approver", 403);
        await Get(definitionId, 999, "admin", 404);
        await api.PostAsync("/api/v1/workflow-configurations/publish", new { workflowDefinitionId = definitionId, workflowVersion = 999 }, "admin", 404);
        await api.SendAsync("POST", "/api/v1/workflow-configurations", new JsonObject { ["configuration"] = Setup("x") }, null, 401);

        output.WriteLine("PASS configuration versions: generated and named definitions, update by version, new version by omission, revision appends, publish rules");
    }

    /// <summary>Who monitors and who may raise is cached per saved revision: an edit must show on the very next read.</summary>
    [Fact]
    public async Task EditingGroups_ShowsOnTheNextDashboardCount()
    {
        LiveSettings.Require();
        using var api = new LiveApi(TimeSpan.FromSeconds(60));
        await api.LoginAsync("admin", "admin", "password");
        var groupId = await EnsureApproverGroupAsync(api);
        await api.LoginAsync("approver", "config-version-approver@example.com", "Password123!");
        var otherGroup = (string)(await api.PostAsync("/api/v1/groups", new { name = "config-version-others-" + Hex()[..8] }))["id"]!;
        var definitionId = "groups-" + Hex()[..12];
        await api.PostAsync("/api/v1/dev/attribute-configurations", Node(new
        {
            workFlowDefinitionId = definitionId, attrConfigVersionId = 1, status = "ACTIVE",
            configuration = new { section = new[] { new { sectionSequence = 1, sectionCode = "MAIN", sectionTitle = "Main", attributes = new[]
            {
                new { sequence = 1, attributeKey = "amount", displayName = "Amount", dataType = "Decimal", isMandatory = true, applicableInWorkflow = true },
            } } } },
        }));

        Task<JsonNode> Save(int? version, string[] monitors, string[] requesters)
        {
            var body = new JsonObject
            {
                ["workflowDefinitionId"] = definitionId, ["attrConfigVersionId"] = 1,
                ["configuration"] = Node(new
                {
                    startStage = "A", monitorGroups = monitors, requesterGroups = requesters,
                    stages = new[] { new { stageKey = "A", stageTitle = "A", assignment = new { policy = "Bucket", groups = new[] { groupId } },
                        actions = new[] { new { actionKey = "APPROVE", actionLabel = "Approve", kind = "End" } } } },
                }),
            };
            if (version is not null) body["workflowVersion"] = version;
            return api.PostAsync("/api/v1/workflow-configurations", body);
        }
        async Task<bool> Counted() => (await api.PostAsync("/api/v1/instance-management/dashboard-count", new { workflowDefinitionId = definitionId }, "approver"))
            ["workflows"]!.AsArray().Count > 0;
        Task<JsonNode> Act(string verb) => api.PostAsync($"/api/v1/workflow-configurations/{verb}", new { workflowDefinitionId = definitionId, workflowVersion = 1 });

        await Save(null, [groupId], [otherGroup]);
        Assert.True(await Counted());   // a monitor
        await Save(1, [otherGroup], [otherGroup]);
        Assert.False(await Counted());  // no longer
        await Save(1, [groupId], [otherGroup]);
        Assert.True(await Counted());   // and back
        await Act("publish");
        Assert.True(await Counted());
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
