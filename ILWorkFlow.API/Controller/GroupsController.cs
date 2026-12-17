using Microsoft.AspNetCore.Mvc.ModelBinding;
using ILWorkFlow.Infrastructure.Groups;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ILWorkFlow.API.Controller;

/// <summary>Member groups: the sets of users that configurations name. The rules live in <see cref="GroupService"/>.</summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/groups")]
[Produces("application/json")]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status400BadRequest)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)] // written by the token check before any controller runs: no Result body
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status409Conflict)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status500InternalServerError)]
[Authorize(Policy = "WorkflowConfigurator")] // configurators only: denied callers get a plain 403
public sealed class GroupsController(GroupService groups) : ControllerBase
{
    /// <summary>Create a group (no id), or edit, add/remove users, or soft-delete one (with id). Configurators only.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(Result<GroupResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Save([FromBody] SaveGroupRequest request, CancellationToken ct) =>
        await groups.SaveAsync(User, request, ct) is { } saved ? ApiResultHelper.Ok(saved) : ApiResultHelper.Ok<object?>(null, "Group deleted.");

    /// <summary>One group (id), groups whose name contains search, or every group (empty body).</summary>
    [HttpPost("get")]
    [ProducesResponseType(typeof(Result<Page<GroupResponse>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] GetGroupsRequest? request, CancellationToken ct) =>
        ApiResultHelper.Ok(await groups.GetAsync(User, request?.Id, request?.Search, request?.PageNo ?? 1, request?.PageSize ?? Paging.DefaultSize, ct));
}
