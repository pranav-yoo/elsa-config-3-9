using Elsa.Workflows;
using Elsa.Workflows.Attributes;

namespace IlWorkflow.Infrastructure.Workflows;

/// <summary>First node of every generated workflow: records who submitted the ticket and its attributes.</summary>
[Activity("Tickets", "Tickets", "Initializes a ticket from the workflow input.")]
public sealed class InitializeTicket : Activity
{
    protected override async ValueTask ExecuteAsync(ActivityExecutionContext context)
    {
        // POST /api/v1/tickets has already validated the request and set the requester from the caller's token.
        TicketState.Initialize(context);
        await context.CompleteActivityAsync();
    }
}
