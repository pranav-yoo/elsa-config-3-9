using System.Text.Json;
using Elsa.Extensions;
using Elsa.UserTasks.Models;
using Elsa.Workflows;
using Elsa.Workflows.Management.Entities;
using Elsa.Workflows.Models;

namespace ILWorkFlow.Infrastructure.Workflows;

/// <summary>
/// The ticket record: everything a ticket holds, kept in the workflow OUTPUT (saved with the instance after every step).
/// This is the only module that knows the output keys. Start a ticket with <see cref="StartInput"/>, record it with
/// <see cref="Initialize"/>, update it with <see cref="SetStage"/>, <see cref="SetDecision"/> and
/// <see cref="AddAttributeRevision"/>, read it with <see cref="GetRequester"/>, <see cref="GetAttributes"/> or
/// <see cref="ToResponse"/>.
/// </summary>
public static class TicketState
{
    private const string Requester = "requesterId";
    private const string CurrentStage = "currentStage";
    private const string LastDecision = "lastDecision";
    private const string Attributes = "attributes";
    private const string AttributeRevision = "attributeRevision";
    private const string AttributeHistory = "attributeHistory";

    /// <summary>The inputs every generated workflow declares; <see cref="StartInput"/> fills them.</summary>
    public static List<InputDefinition> Inputs() =>
        [new() { Name = Attributes, Type = typeof(object) }, new() { Name = Requester, Type = typeof(string) }];

    /// <summary>The outputs every generated workflow declares: the ticket record.</summary>
    public static List<OutputDefinition> Outputs() =>
    [
        new() { Name = Requester, Type = typeof(string) },
        new() { Name = CurrentStage, Type = typeof(string) },
        new() { Name = LastDecision, Type = typeof(string) },
        new() { Name = Attributes, Type = typeof(object) },
        new() { Name = AttributeRevision, Type = typeof(int) },
        new() { Name = AttributeHistory, Type = typeof(object) }
    ];

    /// <summary>The workflow input that starts a ticket.</summary>
    public static Dictionary<string, object> StartInput(string requester, Dictionary<string, JsonElement> attributes) =>
        new() { [Requester] = requester, [Attributes] = attributes };

    /// <summary>First step of every ticket: copy the start input into the record as attribute revision 1.</summary>
    public static void Initialize(ActivityExecutionContext context)
    {
        var requester = context.GetWorkflowInput<string>(Requester);
        if (string.IsNullOrWhiteSpace(requester))
            throw new InvalidOperationException("requesterId must be set by the workflow instance's first submit.");
        var output = context.WorkflowExecutionContext.Output;
        output[Requester] = requester;
        AddAttributeRevision(output, JsonSerializer.SerializeToElement(context.GetWorkflowInput<Dictionary<string, JsonElement>>(Attributes) ?? []));
    }

    public static string GetRequester(IDictionary<string, object> output) => output.TryGetValue(Requester, out var value) ? value?.ToString() ?? "" : "";

    public static JsonElement GetAttributes(IDictionary<string, object> output) =>
        output.TryGetValue(Attributes, out var value) ? JsonSerializer.SerializeToElement(value) : JsonSerializer.SerializeToElement(new { });

    public static void SetStage(IDictionary<string, object> output, string stageKey) => output[CurrentStage] = stageKey;

    public static void SetDecision(IDictionary<string, object> output, string actionKey) => output[LastDecision] = actionKey;

    /// <summary>Stores new attributes and appends them to the history as the next revision.</summary>
    public static void AddAttributeRevision(IDictionary<string, object> output, JsonElement attributes)
    {
        var history = ReadHistory(output);
        var revision = history.Count + 1;
        history.Add(JsonSerializer.SerializeToElement(new { revision, attributes }));

        output[Attributes] = attributes;
        output[AttributeRevision] = revision;
        output[AttributeHistory] = JsonSerializer.SerializeToElement(history);
    }

    /// <summary>The ticket record of an Elsa instance (instance sync reads its current stage).</summary>
    public static TicketResponse ToResponse(WorkflowInstance instance)
    {
        var output = instance.WorkflowState.Output;
        string? Text(string key) => output.TryGetValue(key, out var value) ? value?.ToString() : null;
        JsonElement? Json(string key) => output.TryGetValue(key, out var value) ? JsonSerializer.SerializeToElement(value) : null;
        return new(instance.Id, instance.DefinitionId, instance.Version, instance.Status.ToString(), instance.SubStatus.ToString(),
            instance.CorrelationId, Text(Requester), Text(CurrentStage), Text(LastDecision),
            Json(Attributes), int.TryParse(Text(AttributeRevision), out var revision) ? revision : null,
            output.ContainsKey(AttributeHistory) ? JsonSerializer.SerializeToElement(ReadHistory(output)) : null);
    }

    /// <summary>A task participant in Elsa's format, from one of our user IDs. The display name is what task lists show.</summary>
    public static ParticipantReference User(string id, string? displayName = null) => new("", "default", UserTaskParticipantType.User, id, displayName);

    /// <summary>A member group in Elsa's format. Elsa matches it against the user's "groups" claims (see ElsaUserPrincipal).</summary>
    public static ParticipantReference Group(string id, string? displayName = null) => new("", "default", UserTaskParticipantType.Group, id, displayName);

    private static List<JsonElement> ReadHistory(IDictionary<string, object> output)
    {
        if (!output.TryGetValue(AttributeHistory, out var stored) || stored is null) return [];
        var json = JsonSerializer.SerializeToElement(stored);
        // Elsa may store collections wrapped as { "$values": [...] }.
        if (json.ValueKind == JsonValueKind.Object && json.TryGetProperty("$values", out var values)) json = values;
        return json.EnumerateArray().Select(item => item.Clone()).ToList();
    }
}
