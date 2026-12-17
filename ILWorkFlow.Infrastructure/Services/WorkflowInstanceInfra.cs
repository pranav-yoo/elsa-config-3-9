using System.Linq.Expressions;
using System.Security.Claims;
using ILWorkFlow.Contracts.WorkFlow.Attributes;
using System.Text.Json;
using Elsa.Workflows.Management;
using Elsa.Workflows.Management.Filters;
using Elsa.Workflows.Models;
using Elsa.Workflows.Runtime;
using Elsa.UserTasks.Contracts;
using Elsa.UserTasks.Models;
using ILWorkFlow.Contracts.WorkflowInstances;
using ILWorkFlow.Infrastructure.Persistence;
using ILWorkFlow.Infrastructure.Workflows;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore;
using ElsaStatus = Elsa.Workflows.WorkflowStatus;
using ElsaSubStatus = Elsa.Workflows.WorkflowSubStatus;
using ElsaUserTask = Elsa.UserTasks.Models.UserTask;

namespace ILWorkFlow.Infrastructure.Services;

/// <summary>Workflow instance rows, their audit and search index, and the Elsa side of an instance (start, task completion,
/// open tasks, following Elsa's status). The rules for who may do what live in the Application's WorkflowInstanceService.</summary>
public sealed class WorkflowInstanceInfra(WorkFlowDbContext db, IWorkflowStarter starter, IWorkflowInstanceStore elsaInstances,
    IUserTaskRepository tasks, IUserTaskManager taskManager, IUserTaskIdentityResolver identities, IWorkflowCancellationService cancellation, SiblingTaskFinalizer finalizer) : IWorkflowInstanceInfra
{
    /// <summary>The stage key recorded for the requester's correction task.</summary>
    public const string CorrectionStage = "CORRECTION";

    /// <summary>Audit actions written by the system, not pressed as a stage button. The '#' keeps them apart from configured
    /// action keys, which are UPPER_CASE letters, digits and '_' only.</summary>
    public const string SubmitAction = "#SUBMIT", CancelAction = "#CANCEL";

    public Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken ct) => db.Database.BeginTransactionAsync(ct);

    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);

    public Task<WorkflowInstanceRecord?> FindAsync(string tenantId, string instanceNumber, CancellationToken ct) =>
        db.WorkflowInstances.SingleOrDefaultAsync(x => x.InstanceNumber == instanceNumber && x.TenantId == tenantId, ct);

    public void AddSubmission(StageSubmission submission) => db.StageSubmissions.Add(submission);

    /// <summary>A new DRAFT row pinned to <paramref name="definitionVersionId"/> and its attribute configuration version,
    /// numbered from the month's counter (locked until the caller's transaction ends).</summary>
    public async Task<WorkflowInstanceRecord> CreateAsync(Caller me, string workflowDefinitionId, string definitionVersionId, CancellationToken ct)
    {
        var pinned = await db.WorkflowConfigurations.AsNoTracking().Where(x => x.DefinitionVersionId == definitionVersionId)
            .Select(x => new { x.DefinitionVersion, x.AttrConfigVersionId }).SingleAsync(ct);
        var now = DateTimeOffset.UtcNow;
        var row = new WorkflowInstanceRecord
        {
            InstanceNumber = await NextNumberAsync(now, ct), TenantId = me.Tenant, WorkflowDefinitionId = workflowDefinitionId,
            WorkflowVersion = pinned.DefinitionVersion, DefinitionVersionId = definitionVersionId,
            AttributeConfigVersion = pinned.AttrConfigVersionId ?? throw new DomainException(ErrorCode.Conflict, "This workflow has no attribute configuration version (attr_config_version_id)."),
            Status = InstanceStatus.Draft, CreatedBy = me.Id!, CreatedAt = now
        };
        db.WorkflowInstances.Add(row);
        return row;
    }

    /// <summary>Instances matching the (already validated) request that <paramref name="me"/> may list, newest first.</summary>
    public async Task<Page<InstanceSummary>> SearchAsync(Caller me, InstanceSearchRequest request, CancellationToken ct)
    {
        var query = db.WorkflowInstances.AsNoTracking().Where(x => x.TenantId == me.Tenant);
        if (!WorkflowAccess.CanListAll(me))
        {
            var monitored = await MonitoredDefinitionsAsync(me, ct);
            query = query.Where(x => x.CreatedBy == me.Id || monitored.Contains(x.WorkflowDefinitionId));
        }
        if (!string.IsNullOrWhiteSpace(request.WorkflowDefinitionId)) query = query.Where(x => x.WorkflowDefinitionId == request.WorkflowDefinitionId);
        if (request.Status?.ToUpperInvariant() is { Length: > 0 } status) query = query.Where(x => x.Status == status);
        foreach (var filter in request.Filters ?? [])
        {
            var matches = Matching(filter);
            query = query.Where(x => matches.Any(v => v.InstanceNumber == x.InstanceNumber));
        }

        var total = await query.LongCountAsync(ct);
        var items = await query.OrderByDescending(x => x.InstanceNumber).Skip(Paging.Skip(request.PageNo, request.PageSize)).Take(request.PageSize)
            .Select(x => new InstanceSummary(x.InstanceNumber, x.WorkflowDefinitionId, x.Status, x.CurrentStageKey, x.CreatedBy, x.CreatedAt, x.UpdatedAt))
            .ToListAsync(ct);
        return new(items, request.PageNo, request.PageSize, total);
    }

    // shortcut: reads every configuration row of the tenant; index monitor groups if that grows.
    public async Task<IReadOnlyList<string>> MonitoredDefinitionsAsync(Caller me, CancellationToken ct) =>
        (await db.WorkflowConfigurations.AsNoTracking().Where(x => x.TenantId == me.Tenant)
            .Select(x => new { x.DefinitionId, x.ConfigurationJson }).ToListAsync(ct))
        .Where(x => WorkflowAccess.IsMonitor(me, ConfigurationJson.Read<WorkflowSetup>(x.ConfigurationJson)))
        .Select(x => x.DefinitionId).Distinct().ToList();

    // shortcut: reads every published configuration row of the tenant, as MonitoredDefinitionsAsync does.
    public async Task<IReadOnlyList<string>> RaisableDefinitionsAsync(Caller me, CancellationToken ct) =>
        (await db.WorkflowConfigurations.AsNoTracking().Where(x => x.TenantId == me.Tenant && x.Ready && x.Frozen)
            .Select(x => new { x.DefinitionId, x.DefinitionVersion, x.ConfigurationJson }).ToListAsync(ct))
        .GroupBy(x => x.DefinitionId)
        .Select(g => g.MaxBy(x => x.DefinitionVersion)!) // the newest published version is the one tickets start on
        .Where(x => WorkflowAccess.CanRaise(me, ConfigurationJson.Read<WorkflowSetup>(x.ConfigurationJson)))
        .Select(x => x.DefinitionId).ToList();

    public async Task<IReadOnlyList<(string Definition, int Open, int Completed)>> MyTicketCountsAsync(Caller me, string? workflowDefinitionId, CancellationToken ct)
    {
        var query = db.WorkflowInstances.AsNoTracking().Where(x => x.TenantId == me.Tenant && x.CreatedBy == me.Id
            && (x.Status == InstanceStatus.Open || x.Status == InstanceStatus.Completed));
        if (!string.IsNullOrWhiteSpace(workflowDefinitionId)) query = query.Where(x => x.WorkflowDefinitionId == workflowDefinitionId);
        var rows = await query.GroupBy(x => x.WorkflowDefinitionId)
            .Select(g => new { g.Key, Open = g.Count(x => x.Status == InstanceStatus.Open), Completed = g.Count(x => x.Status == InstanceStatus.Completed) })
            .ToListAsync(ct);
        return rows.Select(r => (r.Key, r.Open, r.Completed)).ToList();
    }

    public async Task<IReadOnlyList<string>> ElsaInstanceIdsAsync(string tenantId, string? workflowDefinitionId, string? instanceNumber,
        IReadOnlyList<InstanceSearchFilter>? filters, CancellationToken ct)
    {
        var query = db.WorkflowInstances.AsNoTracking().Where(x => x.TenantId == tenantId && x.ElsaInstanceId != null);
        if (!string.IsNullOrWhiteSpace(workflowDefinitionId)) query = query.Where(x => x.WorkflowDefinitionId == workflowDefinitionId);
        if (!string.IsNullOrWhiteSpace(instanceNumber)) query = query.Where(x => x.InstanceNumber == instanceNumber);
        foreach (var filter in filters ?? [])
        {
            var matches = Matching(filter);
            query = query.Where(x => matches.Any(v => v.InstanceNumber == x.InstanceNumber));
        }
        // shortcut: the ids are loaded into memory and sent back as one array parameter; fine for thousands, use a subquery beyond.
        return await query.Select(x => x.ElsaInstanceId!).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<WorkflowInstanceRecord>> ByElsaInstanceIdsAsync(string tenantId, IReadOnlyCollection<string> elsaInstanceIds, CancellationToken ct) =>
        await db.WorkflowInstances.AsNoTracking().Where(x => x.TenantId == tenantId && elsaInstanceIds.Contains(x.ElsaInstanceId!)).ToListAsync(ct);

    public async Task<IReadOnlyList<StageSubmission>> HistoryAsync(string instanceNumber, CancellationToken ct) =>
        await db.StageSubmissions.AsNoTracking().Where(x => x.InstanceNumber == instanceNumber).OrderBy(x => x.Id).ToListAsync(ct);

    public async Task<bool> CancelElsaAsync(WorkflowInstanceRecord row, CancellationToken ct)
    {
        if (!await cancellation.CancelWorkflowAsync(row.ElsaInstanceId!, ct)) return false;
        await finalizer.CloseTasksNoLongerAwaitedAsync(row.TenantId, row.ElsaInstanceId!, ct, runEnded: true); // Elsa leaves them open
        return true;
    }

    public async Task<UserTaskActor> ActorAsync(ClaimsPrincipal user, CancellationToken ct) =>
        await identities.ResolveAsync(user, ct) ?? throw new DomainException(ErrorCode.Forbidden, "Unknown task user.");

    public async Task<IReadOnlyList<ElsaUserTask>> OpenTasksAsync(WorkflowInstanceRecord row, UserTaskActor actor, CancellationToken ct)
    {
        var scope = new UserTaskQueryScope(row.TenantId, actor.Subject, [], IsManager: true, UserTaskQueryScopeKind.All, ExcludeBlocking: false);
        var result = await tasks.QueryAsync(new UserTaskQuery
        {
            TenantId = row.TenantId, Scope = scope, WorkflowInstanceId = row.ElsaInstanceId, Limit = 100,
            Statuses = [UserTaskStatus.Unassigned, UserTaskStatus.Available, UserTaskStatus.Assigned]
        }, ct);
        return result.Items.ToList();
    }

    public async Task<WorkflowSetup> SetupAsync(WorkflowInstanceRecord row, CancellationToken ct) =>
        ConfigurationJson.Read<WorkflowSetup>(await db.WorkflowConfigurations.AsNoTracking()
            .Where(x => x.DefinitionVersionId == row.DefinitionVersionId).Select(x => x.ConfigurationJson).SingleAsync(ct));

    public static string? StageOf(ElsaUserTask? task) => task?.TaskType switch
    {
        null => null,
        TicketReview.CorrectionTaskType => CorrectionStage,
        var type when type.StartsWith(TicketReview.StageTaskType("")) => type[TicketReview.StageTaskType("").Length..],
        _ => null
    };

    /// <summary>yyMM + the month's next counter, from il_workflow.instance_number_counters. The row lock is held until the
    /// caller's transaction ends, so two new instances never get the same number.</summary>
    private async Task<string> NextNumberAsync(DateTimeOffset now, CancellationToken ct)
    {
        var month = InstanceNumber.Month(now);
        var counter = await db.Database.SqlQuery<int>($"""
            INSERT INTO il_workflow.instance_number_counters (month, last_value) VALUES ({month}, 1)
            ON CONFLICT (month) DO UPDATE SET last_value = il_workflow.instance_number_counters.last_value + 1
            RETURNING last_value AS "Value"
            """).ToListAsync(ct);
        return InstanceNumber.Compose(month, counter.Single());
    }

    public async Task ReplaceSearchRowsAsync(WorkflowInstanceRecord row,
        IEnumerable<AttributeConfigurationAttribute> attributes,
        IReadOnlyDictionary<string, JsonElement> values, CancellationToken ct)
    {
        await db.InstanceSearchIndex.Where(x => x.InstanceNumber == row.InstanceNumber).ExecuteDeleteAsync(ct);
        db.InstanceSearchIndex.AddRange(InstanceData.SearchValues(attributes, values).Select(v => new InstanceSearchRow
        {
            InstanceNumber = row.InstanceNumber, WorkflowDefinitionId = row.WorkflowDefinitionId, AttrKey = v.Key,
            ValText = v.Text, ValNum = v.Number, ValDateTime = v.DateTime, ValDate = v.Date, ValTime = v.Time
        }));
    }

    public async Task StartAsync(WorkflowInstanceRecord row, Dictionary<string, JsonElement> attributes, CancellationToken ct)
    {
        var started = await starter.StartWorkflowAsync(new StartWorkflowRequest
        {
            // The version pinned when the instance was created, even if a newer one was published meanwhile.
            WorkflowDefinitionHandle = WorkflowDefinitionHandle.ByDefinitionVersionId(row.DefinitionVersionId),
            CorrelationId = row.InstanceNumber,
            Input = TicketState.StartInput(row.CreatedBy, attributes)
        }, ct);
        if (started.CannotStart) throw new DomainException(ErrorCode.Conflict, "The workflow could not be started.");
        row.ElsaInstanceId = started.WorkflowInstanceId;
    }

    public async Task CompleteAsync(ClaimsPrincipal user, ElsaUserTask task, string actionKey, Dictionary<string, object> data,
        long submissionId, CancellationToken ct)
    {
        var actor = await ActorAsync(user, ct);
        // The audit row's id makes the operation id: Elsa ignores a repeat of the same operation.
        var result = await taskManager.CompleteAsync("", task.Id, new(task.Revision, $"workflow-instance-submission-{submissionId}", actionKey,
            JsonSerializer.SerializeToElement(data)), actor, ct);
        if (!result.Accepted)
            throw new DomainException(result.ConflictCode switch { "not-found" => ErrorCode.NotFound, "forbidden" => ErrorCode.Forbidden, _ => ErrorCode.Conflict },
                $"The task refused this step ({result.ConflictCode ?? "conflict"}). Read the instance again and retry.");
    }

    /// <summary>
    /// Copies the Elsa instance's state onto the row: OPEN while it runs, COMPLETED when it finished, CANCELLED when cancelled;
    /// the open stages from its open tasks. Elsa resumes inside the request, so this is current right after a start or completion.
    /// Returns the open stage keys, or null when nothing changed.
    /// </summary>
    public async Task<string[]?> FollowElsaAsync(WorkflowInstanceRecord row, ClaimsPrincipal user, CancellationToken ct)
    {
        var instance = await elsaInstances.FindAsync(new WorkflowInstanceFilter { Id = row.ElsaInstanceId }, ct);
        if (instance is null) return null;
        var actor = await ActorAsync(user, ct);
        var open = (await OpenTasksAsync(row, actor, ct)).Select(StageOf).OfType<string>().Distinct().ToArray();

        var status = instance.SubStatus == ElsaSubStatus.Cancelled ? InstanceStatus.Cancelled
            : instance.Status == ElsaStatus.Finished ? InstanceStatus.Completed : InstanceStatus.Open;
        var stage = open.Length > 0 ? string.Join(",", open) : TicketState.ToResponse(instance).CurrentStage;
        if (status == row.Status && stage == row.CurrentStageKey) return open;

        // Not a change of the data, so row_version stays: a reader must not invalidate the holder's next save.
        row.Status = status;
        row.CurrentStageKey = stage;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        return open;
    }

    private IQueryable<InstanceSearchRow> Matching(InstanceSearchFilter filter)
    {
        var rows = db.InstanceSearchIndex.Where(x => x.AttrKey == filter.AttributeKey);
        // InstanceSearchRequestValidator has checked the operator and that the value fits it.
        var op = filter.Operator!.Value;
        if (filter.Value.ValueKind == JsonValueKind.Number) return Compare(rows, x => x.ValNum, op, (decimal?)filter.Value.GetDecimal());

        var text = filter.Value.GetString()!;
        if (op == SearchOperator.Contains) return rows.Where(x => EF.Functions.ILike(x.ValText, "%" + text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%"));
        if (op == SearchOperator.Eq) return rows.Where(x => x.ValText == text);
        return InstanceData.ParseMoment(text) switch
        {
            ({ } date, _, _) => Compare(rows, x => x.ValDate, op, (DateOnly?)date),
            (_, { } at, _) => Compare(rows, x => x.ValDateTime, op, (DateTimeOffset?)at),
            (_, _, var time) => Compare(rows, x => x.ValTime, op, time)
        };
    }

    private static IQueryable<InstanceSearchRow> Compare<T>(IQueryable<InstanceSearchRow> rows, Expression<Func<InstanceSearchRow, T>> column, SearchOperator op, T value)
    {
        Expression<Func<T>> parameter = () => value; // a closure, so EF sends the value as a query parameter
        var left = column.Body;
        var right = parameter.Body;
        Expression body = op switch
        {
            SearchOperator.Eq => Expression.Equal(left, right),
            SearchOperator.Gt => Expression.GreaterThan(left, right),
            SearchOperator.Gte => Expression.GreaterThanOrEqual(left, right),
            SearchOperator.Lt => Expression.LessThan(left, right),
            SearchOperator.Lte => Expression.LessThanOrEqual(left, right),
            _ => throw new ArgumentOutOfRangeException(nameof(op), op, "Checked by InstanceSearchRequestValidator.")
        };
        return rows.Where(Expression.Lambda<Func<InstanceSearchRow, bool>>(body, column.Parameters));
    }
}
