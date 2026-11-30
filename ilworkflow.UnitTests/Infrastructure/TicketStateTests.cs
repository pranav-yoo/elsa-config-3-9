using System.Text.Json;
using Elsa.Workflows.Management.Entities;
using Elsa.Workflows.State;
using IlWorkflow.Infrastructure.Workflows;

namespace IlWorkflow.UnitTests.Infrastructure;

public class TicketStateTests
{
    private static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);

    [Fact]
    public void Each_revision_replaces_the_attributes_and_is_kept_in_the_history()
    {
        var output = new Dictionary<string, object>();
        TicketState.AddAttributeRevision(output, Json(new { amount = 6000 }));
        TicketState.AddAttributeRevision(output, Json(new { amount = 4000 }));

        var ticket = TicketState.ToResponse(Instance(output));
        Assert.Equal(2, ticket.AttributeRevision);
        Assert.Equal(4000, ticket.Attributes!.Value.GetProperty("amount").GetInt32());
        var history = ticket.AttributeHistory!.Value.EnumerateArray().ToList();
        Assert.Equal([1, 2], history.Select(h => h.GetProperty("revision").GetInt32()));
        Assert.Equal(6000, history[0].GetProperty("attributes").GetProperty("amount").GetInt32());
    }

    [Fact]
    public void History_saved_by_Elsa_with_a_values_wrapper_is_read_back_unwrapped()
    {
        // Elsa's serializer stores collections as { "$id": ..., "$values": [...] }.
        var output = new Dictionary<string, object> { ["attributeHistory"] = Json(new Dictionary<string, object> { ["$values"] = new[] { new { revision = 1, attributes = new { } } } }) };
        TicketState.AddAttributeRevision(output, Json(new { amount = 1 }));
        Assert.Equal(2, TicketState.ToResponse(Instance(output)).AttributeRevision);
    }

    [Fact]
    public void The_response_carries_requester_stage_and_decision()
    {
        var output = new Dictionary<string, object> { ["requesterId"] = "req-1" };
        TicketState.SetStage(output, "B");
        TicketState.SetDecision(output, "APPROVE");

        var ticket = TicketState.ToResponse(Instance(output));
        Assert.Equal(("req-1", "B", "APPROVE"), (ticket.Requester, ticket.CurrentStage, ticket.LastDecision));
        Assert.Equal("req-1", TicketState.GetRequester(output));
    }

    private static WorkflowInstance Instance(Dictionary<string, object> output) =>
        new() { Id = "t1", DefinitionId = "claims", Version = 1, WorkflowState = new WorkflowState { Output = output } };
}
