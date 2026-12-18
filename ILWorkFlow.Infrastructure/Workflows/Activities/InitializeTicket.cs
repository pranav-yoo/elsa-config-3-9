using Elsa.Workflows;
using Elsa.Workflows.Attributes;

namespace ILWorkFlow.Infrastructure.Workflows;

/// <summary>First node of every generated workflow: records who submitted the ticket and its attributes.</summary>
[Activity("Tickets", "Tickets", "Initializes a ticket from the workflow input.")]
public sealed class InitializeTicket : Activity
{
    protected override async ValueTask ExecuteAsync(ActivityExecutionContext context)
    {
        // The workflow instance's first submit (POST /api/v1/workflow-instances/save) has already validated the request and set the requester from the caller's token.
        TicketState.Initialize(context);
        await context.CompleteActivityAsync();
    }
}
