using IlWorkflow.Infrastructure.Tickets;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IlWorkflow.API.Controllers;

/// <summary>Submit and read tickets. The rules live in <see cref="TicketService"/>; this only binds HTTP.</summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/tickets")]
[Produces("application/json")]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status400BadRequest)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)] // written by the token check before any controller runs: no Result body
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status409Conflict)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status500InternalServerError)]
[Authorize]
public sealed class TicketsController(TicketService tickets) : ControllerBase
{
    /// <summary>Start a ticket on the published version. The requester is always the caller; it is never read from the body.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(Result<TicketResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Result<object>), StatusCodes.Status413PayloadTooLarge)]
    [RequestSizeLimit(1024 * 1024)]
    public async Task<IActionResult> Start([FromBody] StartTicketRequest request, CancellationToken ct) =>
        ApiResultHelper.Ok(await tickets.StartAsync(User, request, ct));

    /// <summary>Read a ticket: supervisors, the requester, listed workflow supervisors and task participants only.</summary>
    [HttpGet("{id}")]
    [ProducesResponseType(typeof(Result<TicketResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(string id, CancellationToken ct) => ApiResultHelper.Ok(await tickets.GetAsync(User, id, ct));

    /// <summary>The ticket's journey as Elsa recorded it, oldest first. Same read rule as the ticket itself.</summary>
    [HttpGet("{id}/journal")]
    [ProducesResponseType(typeof(Result<TicketJournal>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Journal(string id, [FromQuery] int skip = 0, [FromQuery] int take = 100, CancellationToken ct = default) =>
        ApiResultHelper.Ok(await tickets.GetJournalAsync(User, id, skip, take, ct));
}
