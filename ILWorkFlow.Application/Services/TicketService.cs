using System.Security.Claims;
using System.Text.Json;
using FluentValidation;

namespace ILWorkFlow.Application.Services;

/// <summary>
/// Ticket intake and reading: who may start or read a ticket, the pinned published version and the declared attributes.
/// <see cref="ITicketInfra"/> talks to Elsa. Errors are thrown (<see cref="DomainException"/>, <see cref="ValidationException"/>)
/// and become HTTP responses in the API.
/// </summary>
public sealed class TicketService(IWorkflowConfigurationService configurations, ITicketInfra tickets, WorkflowAccessService access)
{
    /// <summary>Start a ticket on the published version. The requester is always <paramref name="caller"/>, never the request.</summary>
    public async Task<TicketResponse> StartAsync(ClaimsPrincipal caller, StartTicketRequest request, CancellationToken ct)
    {
        await new StartTicketRequestValidator().ValidateAndThrowAsync(request, ct);
        var me = Caller.From(caller);
        if (!WorkflowAccess.CanSubmit(me)) throw new DomainException(ErrorCode.Forbidden, "Workflow execute permission is required.");
        var requester = me.Id;
        if (string.IsNullOrWhiteSpace(requester)) throw new DomainException(ErrorCode.Forbidden, "A stable authenticated user ID is required.");

        var (versionId, setup) = await configurations.GetPublishedAsync(request.WorkflowDefinitionId, ct);
        if (!WorkflowAccess.CanRaise(me, setup))
            throw new DomainException(ErrorCode.Forbidden, "Only members of this workflow's requester groups can raise tickets for it.");

        // Only the attributes this version declares, each of its type.
        var sent = request.Attributes is { ValueKind: JsonValueKind.Object } a ? a : JsonSerializer.SerializeToElement(new { });
        await new TicketAttributesValidator(setup.Attributes).ValidateAndThrowAsync(sent, ct);

        var id = await tickets.StartAsync(versionId, request.CorrelationId, requester, sent.Deserialize<Dictionary<string, JsonElement>>()!, ct);
        return await tickets.ReadAsync(id, ct);
    }

    /// <summary>Read a ticket: configurators, the requester, the workflow's monitors and task participants only (else 404).</summary>
    public async Task<TicketResponse> GetAsync(ClaimsPrincipal caller, string id, CancellationToken ct)
    {
        await EnsureCanReadAsync(caller, id, ct);
        return await tickets.ReadAsync(id, ct);
    }

    /// <summary>The ticket's journey as Elsa recorded it, oldest first. Same read rule as the ticket itself.</summary>
    public async Task<TicketJournal> GetJournalAsync(ClaimsPrincipal caller, string id, int skip, int take, CancellationToken ct)
    {
        await EnsureCanReadAsync(caller, id, ct);
        return await tickets.JournalAsync(id, Math.Max(skip, 0), Math.Clamp(take, 1, 500), ct);
    }

    /// <summary>
    /// A page of tickets, newest first. scope "monitored": tickets of workflow versions whose monitor_groups include one of
    /// the caller's groups. scope "all": every ticket (configurators only). attributes: only tickets whose attributes have
    /// every one of these values (exact JSON match).
    /// </summary>
    public async Task<TicketPage> ListAsync(ClaimsPrincipal caller, TicketListRequest request, CancellationToken ct)
    {
        var scope = request.Scope;
        var me = Caller.From(caller);
        var versions = await tickets.VersionsAsync(me.Tenant, ct);

        string[] versionIds;
        if (scope == "all")
        {
            if (!WorkflowAccess.CanListAll(me)) throw new DomainException(ErrorCode.Forbidden, "Only configurators can list every ticket.");
            versionIds = versions.Select(x => x.DefinitionVersionId).ToArray();
        }
        else if (scope == "monitored")
        {
            versionIds = versions.Where(x => WorkflowAccess.IsMonitor(me, x.Setup)).Select(x => x.DefinitionVersionId).ToArray();
        }
        else throw Errors.Validation("scope must be monitored or all.");

        if (request.Attributes is { ValueKind: not (JsonValueKind.Object or JsonValueKind.Null or JsonValueKind.Undefined) })
            throw Errors.Validation("attributes must be an object.");
        if (versionIds.Length == 0) return new([], 0);

        var wanted = request.Attributes is { ValueKind: JsonValueKind.Object } w ? w.EnumerateObject().ToList() : [];
        return await tickets.ListAsync(versionIds, wanted, Math.Max(request.Skip, 0), Math.Clamp(request.Take, 1, 100), ct);
    }

    /// <summary>The tasks of a ticket that the caller may read (the same rule as opening each task), oldest first.</summary>
    public async Task<IReadOnlyList<TicketTask>> GetTasksAsync(ClaimsPrincipal caller, string id, CancellationToken ct)
    {
        await EnsureCanReadAsync(caller, id, ct);
        return await tickets.ReadableTasksAsync(caller, Caller.From(caller).Tenant, id, ct);
    }

    private async Task EnsureCanReadAsync(ClaimsPrincipal caller, string id, CancellationToken ct)
    {
        if (!await access.CanReadInstanceAsync(id, caller, ct)) throw new DomainException(ErrorCode.NotFound, "Ticket not found.");
    }
}
