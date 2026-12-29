using System.Collections.Concurrent;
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
    public async Task<Page<InstanceSummary>> SearchAsync(Caller me, InstanceSearchRequest request,
        (IReadOnlyCollection<string> WorkedOn, IReadOnlyCollection<string> Holding)? mine, CancellationToken ct)
    {
        var query = db.WorkflowInstances.AsNoTracking().Where(x => x.TenantId == me.Tenant);
        if (mine is var (workedOn, holding))
        {
            // The dashboard's rule: instances I take part in, without running ones where I hold an open task (those are pending tasks).
            // Started only (like the counts): drafts and cancelled instances are left out.
            query = Involving(query, me, workedOn).Where(x => (x.Status == InstanceStatus.Open && !holding.Contains(x.ElsaInstanceId!))
                || x.Status == InstanceStatus.Completed);
        }
        else if (!WorkflowAccess.CanListAll(me))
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

    public async Task<IReadOnlyList<string>> MonitoredDefinitionsAsync(Caller me, CancellationToken ct) =>
        (await GroupsAsync(db.WorkflowConfigurations.Where(x => x.TenantId == me.Tenant), ct))
        .Where(x => WorkflowAccess.IsMonitor(me, x.Groups))
        .Select(x => x.DefinitionId).Distinct().ToList();

    public async Task<IReadOnlyList<string>> RaisableDefinitionsAsync(Caller me, CancellationToken ct) =>
        (await GroupsAsync(db.WorkflowConfigurations.Where(x => x.TenantId == me.Tenant && x.Ready && x.Frozen), ct))
        .GroupBy(x => x.DefinitionId)
        .Select(g => g.MaxBy(x => x.DefinitionVersion)) // the newest published version is the one tickets start on
        .Where(x => WorkflowAccess.CanRaise(me, x.Groups))
        .Select(x => x.DefinitionId).ToList();

    /// <summary>Setups holding only their monitor and requester groups, by workflow version. Every save raises the revision, so an
    /// entry of an older one is never used (on any pod) and is replaced: at most one small entry per workflow version.</summary>
    private static readonly ConcurrentDictionary<string, (long Revision, WorkflowSetup Groups)> CachedGroups = new();

    /// <summary>These configurations with their groups. Runs on every task list and count, so it reads the (large) configuration JSON
    /// only of a revision it has not seen, one row at a time.</summary>
    private async Task<IReadOnlyList<(string DefinitionId, int DefinitionVersion, WorkflowSetup Groups)>> GroupsAsync(
        IQueryable<WorkflowConfiguration> configurations, CancellationToken ct)
    {
        var versions = await configurations.Select(x => new { x.DefinitionVersionId, x.Revision, x.DefinitionId, x.DefinitionVersion }).ToListAsync(ct);
        var groups = versions.Where(x => CachedGroups.TryGetValue(x.DefinitionVersionId, out var cached) && cached.Revision == x.Revision)
            .ToDictionary(x => x.DefinitionVersionId, x => CachedGroups[x.DefinitionVersionId].Groups);
        var missing = versions.Select(x => x.DefinitionVersionId).Where(id => !groups.ContainsKey(id)).ToList();
        if (missing.Count > 0)
            // The revision is read again with the JSON: a save may have come in between.
            await foreach (var row in db.WorkflowConfigurations.Where(x => missing.Contains(x.DefinitionVersionId))
                .Select(x => new { x.DefinitionVersionId, x.Revision, x.ConfigurationJson }).AsAsyncEnumerable().WithCancellation(ct))
            {
                var setup = ConfigurationJson.Read<WorkflowSetup>(row.ConfigurationJson);
                groups[row.DefinitionVersionId] = new WorkflowSetup("", [], setup.MonitorGroups, setup.RequesterGroups);
                CachedGroups[row.DefinitionVersionId] = (row.Revision, groups[row.DefinitionVersionId]);
            }
        return versions.Where(x => groups.ContainsKey(x.DefinitionVersionId))
            .Select(x => (x.DefinitionId, x.DefinitionVersion, groups[x.DefinitionVersionId])).ToList();
    }

    public async Task<IReadOnlyList<(string Definition, int Running, int Completed)>> MyInstanceCountsAsync(Caller me, string? workflowDefinitionId,
        IReadOnlyCollection<string> workedOn, IReadOnlyCollection<string> holding, CancellationToken ct) =>
        await CountByStatusAsync(Involving(Started(me.Tenant, workflowDefinitionId), me, workedOn), holding, ct);

    public async Task<IReadOnlyList<(string Definition, int Running, int Completed)>> AllInstanceCountsAsync(string tenantId, string? workflowDefinitionId,
        IReadOnlyCollection<string>? definitions, CancellationToken ct)
    {
        var query = Started(tenantId, workflowDefinitionId);
        if (definitions is not null) query = query.Where(x => definitions.Contains(x.WorkflowDefinitionId));
        return await CountByStatusAsync(query, [], ct);
    }

    /// <summary>The instances <paramref name="me"/> takes part in: raised by me, or with a task I completed (Elsa instance ids).</summary>
    // shortcut: workedOn travels as one array parameter; fine for thousands of instances per user, join in the database beyond.
    private static IQueryable<WorkflowInstanceRecord> Involving(IQueryable<WorkflowInstanceRecord> query, Caller me, IReadOnlyCollection<string> workedOn) =>
        query.Where(x => x.CreatedBy == me.Id || workedOn.Contains(x.ElsaInstanceId!));

    // Started instances only: running (OPEN) or completed; drafts and cancelled instances count nowhere.
    private IQueryable<WorkflowInstanceRecord> Started(string tenantId, string? workflowDefinitionId)
    {
        var query = db.WorkflowInstances.AsNoTracking().Where(x => x.TenantId == tenantId
            && (x.Status == InstanceStatus.Open || x.Status == InstanceStatus.Completed));
        return string.IsNullOrWhiteSpace(workflowDefinitionId) ? query : query.Where(x => x.WorkflowDefinitionId == workflowDefinitionId);
    }

    // Running excludes the instances in notRunning (where the user holds an open task: those are pending).
    private static async Task<IReadOnlyList<(string Definition, int Running, int Completed)>> CountByStatusAsync(IQueryable<WorkflowInstanceRecord> query,
        IReadOnlyCollection<string> notRunning, CancellationToken ct)
    {
        var rows = await query.GroupBy(x => x.WorkflowDefinitionId).Select(g => new
        {
            g.Key,
            Running = g.Count(x => x.Status == InstanceStatus.Open && !notRunning.Contains(x.ElsaInstanceId!)),
            Completed = g.Count(x => x.Status == InstanceStatus.Completed),
        }).ToListAsync(ct);
        return rows.Select(r => (r.Key, r.Running, r.Completed)).ToList();
    }

    public async Task<(IReadOnlyList<WorkflowInstanceRecord> Rows, int Total)> ListAsync(string tenantId, InstanceListFilter wanted, int pageNo, int pageSize, CancellationToken ct)
    {
        var (workflowDefinitionId, instanceNumber, filters, createdFrom, createdTo, statuses, definitions, elsaInstanceIds, involving, sortBy, descending) = wanted;
        var query = db.WorkflowInstances.AsNoTracking().Where(x => x.TenantId == tenantId && x.ElsaInstanceId != null);
        foreach (var status in statuses) query = query.Where(x => x.Status == status);
        if (definitions is not null) query = query.Where(x => definitions.Contains(x.WorkflowDefinitionId));
        // shortcut: the ids come from Elsa's tables as one array parameter; fine for thousands of open instances, join in the database beyond.
        if (elsaInstanceIds is not null) query = query.Where(x => elsaInstanceIds.Contains(x.ElsaInstanceId!));
        if (involving is var (me, workedOn, holding, everyones))
            query = query.Where(x => everyones.Contains(x.WorkflowDefinitionId)
                || ((x.CreatedBy == me.Id || workedOn.Contains(x.ElsaInstanceId!)) && !holding.Contains(x.ElsaInstanceId!)));
        // Whole days in UTC: from the start of created_from to the end of created_to.
        if (createdFrom is { } from)
        {
            var start = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            query = query.Where(x => x.CreatedAt >= start);
        }
        if (createdTo is { } to && to < DateOnly.MaxValue) // the last representable day has no end to bound
        {
            var end = new DateTimeOffset(to.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            query = query.Where(x => x.CreatedAt < end);
        }
        if (!string.IsNullOrWhiteSpace(workflowDefinitionId)) query = query.Where(x => x.WorkflowDefinitionId == workflowDefinitionId);
        if (!string.IsNullOrWhiteSpace(instanceNumber)) query = query.Where(x => x.InstanceNumber == instanceNumber);
        foreach (var filter in filters ?? [])
        {
            var matches = Matching(filter);
            query = query.Where(x => matches.Any(v => v.InstanceNumber == x.InstanceNumber));
        }
        var total = await query.CountAsync(ct);
        var rows = await Sorted(query, sortBy, descending).Skip(Paging.Skip(pageNo, pageSize)).Take(pageSize).ToListAsync(ct);
        return (rows, total);
    }

    /// <summary>By an instance date, or a searchable attribute's typed value (number, then moment, then text in any case); instances
    /// without a value come last. Ties, and no or an unknown key: newest first.</summary>
    private IQueryable<WorkflowInstanceRecord> Sorted(IQueryable<WorkflowInstanceRecord> query, string? sortBy, bool descending)
    {
        var date = sortBy?.ToLowerInvariant() switch
        {
            null => query.OrderByDescending(x => x.CreatedAt),
            "created_at" => descending ? query.OrderByDescending(x => x.CreatedAt) : query.OrderBy(x => x.CreatedAt),
            "updated_at" => descending ? query.OrderByDescending(x => x.UpdatedAt) : query.OrderBy(x => x.UpdatedAt),
            _ => null,
        };
        if (date is not null) return date.ThenByDescending(x => x.CreatedAt).ThenByDescending(x => x.InstanceNumber);
        var values = db.InstanceSearchIndex.Where(v => v.AttrKey == sortBy); // one row per instance: (instance_number, attr_key) is the key
        var joined = from instance in query
                     join v in values on instance.InstanceNumber equals v.InstanceNumber into found
                     from value in found.DefaultIfEmpty()
                     select new { instance, value };
        var ordered = joined.OrderBy(x => x.value == null);
        ordered = descending
            ? ordered.ThenByDescending(x => x.value!.ValNum).ThenByDescending(x => x.value!.ValDate).ThenByDescending(x => x.value!.ValDateTime)
                .ThenByDescending(x => x.value!.ValTime).ThenByDescending(x => x.value!.ValText.ToLower())
            : ordered.ThenBy(x => x.value!.ValNum).ThenBy(x => x.value!.ValDate).ThenBy(x => x.value!.ValDateTime)
                .ThenBy(x => x.value!.ValTime).ThenBy(x => x.value!.ValText.ToLower());
        return ordered.ThenByDescending(x => x.instance.CreatedAt).ThenByDescending(x => x.instance.InstanceNumber).Select(x => x.instance);
    }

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

    public async Task ReplaceSearchRowsAsync(string instanceNumber, string workflowDefinitionId,
        IEnumerable<AttributeConfigurationAttribute> attributes,
        IReadOnlyDictionary<string, JsonElement> values, CancellationToken ct)
    {
        await db.InstanceSearchIndex.Where(x => x.InstanceNumber == instanceNumber).ExecuteDeleteAsync(ct);
        db.InstanceSearchIndex.AddRange(InstanceData.SearchValues(attributes, values).Select(v => new InstanceSearchRow
        {
            InstanceNumber = instanceNumber, WorkflowDefinitionId = workflowDefinitionId, AttrKey = v.Key,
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
        string operationId, CancellationToken ct)
    {
        var actor = await ActorAsync(user, ct);
        // Elsa ignores a repeat of the same operation id (one per instance step: instance number and row version).
        var result = await taskManager.CompleteAsync("", task.Id, new(task.Revision, operationId, actionKey,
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

    /// <summary>The index rows a filter matches: a number matches that exact number, text any part of a text value (any case).
    /// A Dropdown's code, and a number or date given as text, still match whole: code 1 must not find 10.
    /// InstanceSearchRequestValidator has checked that the value is a number or text.</summary>
    private IQueryable<InstanceSearchRow> Matching(InstanceSearchFilter filter)
    {
        var rows = db.InstanceSearchIndex.Where(x => x.AttrKey == filter.AttributeKey);
        if (filter.Value.ValueKind == JsonValueKind.Number)
        {
            var number = filter.Value.GetDecimal();
            return rows.Where(x => x.ValNum == number);
        }
        var text = filter.Value.GetString()!.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_"); // LIKE wildcards match literally
        var key = filter.AttributeKey;
        // The index does not hold the data_type, so the configurations say where this key is a Dropdown (at any depth, any case).
        var dropdowns = db.AttributeConfigurations.FromSql($"""
            SELECT * FROM il_workflow.attribute_configuration WHERE jsonb_path_exists(configuration_json,
                '$.** ? (@.attribute_key == $key && @.data_type like_regex "^dropdown$" flag "i")', jsonb_build_object('key', {key}::text))
            """);
        return rows.Where(x => EF.Functions.ILike(x.ValText, text)
            || (EF.Functions.ILike(x.ValText, "%" + text + "%") && x.ValNum == null && x.ValDate == null && x.ValDateTime == null && x.ValTime == null
                && !dropdowns.Any(c => c.WorkflowDefinitionId == x.WorkflowDefinitionId)));
    }
}
