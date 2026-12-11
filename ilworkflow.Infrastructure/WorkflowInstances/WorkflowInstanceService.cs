using System.Linq.Expressions;
using System.Security.Claims;
using System.Text.Json;
using Elsa.Workflows.Management;
using Elsa.Workflows.Management.Filters;
using Elsa.Workflows.Models;
using Elsa.Workflows.Runtime;
using Elsa.UserTasks.Contracts;
using Elsa.UserTasks.Models;
using FluentValidation;
using FluentValidation.Results;
using IlWorkflow.Contracts.WorkflowInstances;
using IlWorkflow.Core.WorkflowInstances;
using IlWorkflow.Infrastructure.AttributeConfigurations;
using IlWorkflow.Infrastructure.Persistence;
using IlWorkflow.Infrastructure.Workflows;
using Microsoft.EntityFrameworkCore;
using ElsaStatus = Elsa.Workflows.WorkflowStatus;
using ElsaSubStatus = Elsa.Workflows.WorkflowSubStatus;
using ElsaUserTask = Elsa.UserTasks.Models.UserTask;

namespace IlWorkflow.Infrastructure.WorkflowInstances;

/// <summary>
/// Saves workflow instance data in our own tables; Elsa only routes. Buttons:
/// <list type="bullet">
/// <item>Draft: keeps unsubmitted changes in draft_data. No checks, no audit row.</item>
/// <item>Submit: checks mandatory attributes, commits the data to current_data and the search index, writes a SUBMIT audit row.
/// The requester's first Submit starts the Elsa instance; a requester's Submit on a correction completes the correction task.
/// An approver's Submit only saves: the instance stays at its stage.</item>
/// <item>Action (<see cref="ActAsync"/>): an approver presses one of the stage's buttons. Uses current_data; completes the task.</item>
/// </list>
/// Write order: our transaction commits first (data + audit row with elsa_sync_status PENDING), then Elsa is called. If the
/// call fails the audit row says FAILED and the data stays saved; the caller sees the error and presses the button again.
/// </summary>
public sealed class WorkflowInstanceService(ApplicationDbContext db, IWorkflowConfigurationService configurations,
    AttributeConfigurationService attributeConfigurations, IWorkflowStarter starter, IWorkflowInstanceStore elsaInstances,
    IUserTaskRepository tasks, IUserTaskManager taskManager, IUserTaskIdentityResolver identities, WorkflowAccessService access)
{
    private const string CorrectionStage = "CORRECTION";
    private static readonly JsonSerializerOptions Json = AttributeConfigurationService.Json;

    /// <summary>Draft or Submit, as save_type says.</summary>
    public async Task<WorkflowInstanceResponse> SaveAsync(ClaimsPrincipal user, SaveInstanceRequest request, CancellationToken ct)
    {
        var submit = request.SaveType?.ToUpperInvariant() switch
        {
            "DRAFT" => false,
            "SUBMIT" => true,
            _ => throw new ApiException(400, "save_type must be DRAFT or SUBMIT.")
        };
        var me = Me(user);
        WorkflowInstanceRecord row;
        WorkflowSetup setup;
        ElsaUserTask? task = null;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        if (request.InstanceNumber is not { } number)
        {
            if (string.IsNullOrWhiteSpace(request.WorkflowDefinitionId))
                throw new ApiException(400, "A new instance needs workflow_definition_id; later saves send instance_number.");
            var (versionId, published) = await configurations.GetPublishedAsync(request.WorkflowDefinitionId, ct);
            setup = published;
            if (!WorkflowAccess.CanRaise(me, setup))
                throw new ApiException(403, "Only members of this workflow's requester groups can raise it.");
            var pinned = await db.WorkflowConfigurations.AsNoTracking().Where(x => x.DefinitionVersionId == versionId)
                .Select(x => new { x.DefinitionVersion, x.AttrConfigVersionId }).SingleAsync(ct);
            var now = DateTimeOffset.UtcNow;
            row = new WorkflowInstanceRecord
            {
                InstanceNumber = await NextNumberAsync(now, ct), TenantId = me.Tenant, WorkflowDefinitionId = request.WorkflowDefinitionId,
                WorkflowVersion = pinned.DefinitionVersion, DefinitionVersionId = versionId,
                AttributeConfigVersion = pinned.AttrConfigVersionId ?? throw new ApiException(409, "This workflow has no attribute configuration version (attr_config_version_id)."),
                Status = InstanceStatus.Draft, CreatedBy = me.Id!, CreatedAt = now
            };
            db.WorkflowInstances.Add(row);
        }
        else
        {
            row = await LoadAsync(me, number, request.RowVersion, ct);
            setup = await SetupAsync(row, ct);
            task = await HolderTaskAsync(user, me, row, ct);
        }

        var configuration = await attributeConfigurations.GetPayloadAsync(row.WorkflowDefinitionId, row.AttributeConfigVersion, ct);
        var attributes = InstanceData.Attributes(configuration);
        // Draft and Submit alike: the data must follow the configuration's sections, sub-sections and attribute keys.
        var layoutErrors = InstanceData.LayoutErrors(configuration, request.Data);
        if (layoutErrors.Count > 0) throw new ValidationException(layoutErrors.Select(error => new ValidationFailure("data", error)));
        var values = InstanceData.Values(request.Data);
        var data = JsonSerializer.Serialize(request.Data ?? [], Json);

        if (!submit)
        {
            row.DraftData = data;
            Touch(row);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return ToResponse(row);
        }

        CheckMandatory(attributes, values);
        // The requester's first submit starts the Elsa instance; a correction's submit resumes it. An approver's does neither.
        var callsElsa = row.Status == InstanceStatus.Draft || task?.TaskType == TicketReview.CorrectionTaskType;
        var routingAttributes = InstanceData.ForElsa(setup.Attributes, values);
        // Elsa checks the routing copy against the workflow's declared types; check before committing so it cannot fail after.
        if (callsElsa) await new TicketAttributesValidator(setup.Attributes).ValidateAndThrowAsync(JsonSerializer.SerializeToElement(routingAttributes), ct);

        row.CurrentData = data;
        row.DraftData = null;
        Touch(row);
        await ReplaceSearchRowsAsync(row, attributes, values, ct);
        var submission = Audit(row, me, setup, task, "SUBMIT", null, callsElsa);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        if (callsElsa)
            await CallElsaAsync(row, submission, async () =>
            {
                if (task is null) await StartAsync(row, routingAttributes, ct);
                else await CompleteAsync(user, task, TaskActionKeys.Resubmit, new() { ["attributes"] = routingAttributes }, submission, ct);
            }, user, ct);
        return ToResponse(row);
    }

    /// <summary>An approver presses one of their stage's buttons. Needs the claimed task and no unsubmitted draft.</summary>
    public async Task<WorkflowInstanceResponse> ActAsync(ClaimsPrincipal user, long instanceNumber, InstanceActionRequest request, CancellationToken ct)
    {
        var me = Me(user);
        if (string.IsNullOrWhiteSpace(request.ActionKey)) throw new ApiException(400, "action_key is required.");
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var row = await LoadAsync(me, instanceNumber, request.RowVersion, ct);
        var task = await HolderTaskAsync(user, me, row, ct);
        if (task is null || task.TaskType == TicketReview.CorrectionTaskType)
            throw new ApiException(403, "Only the approver holding this stage's task can take an action; the requester submits.");
        if (row.DraftData is { } draft && !SameJson(draft, row.CurrentData))
            throw new ApiException(409, "There are unsubmitted draft changes. Submit them (or save the draft back to the submitted data) first.");

        var setup = await SetupAsync(row, ct);
        var stage = setup.FindStage(StageOf(task)!);
        var action = stage?.Actions?.FirstOrDefault(a => string.Equals(a.ActionKey, request.ActionKey, StringComparison.OrdinalIgnoreCase))
            ?? throw new ApiException(400, $"Unknown action '{request.ActionKey}' for this stage.");
        if (action.RequireReason && string.IsNullOrWhiteSpace(request.Remark))
            throw new ValidationException([new ValidationFailure("remark", $"{action.DisplayLabel} requires a remark.")]);

        var attributes = InstanceData.Attributes(await attributeConfigurations.GetPayloadAsync(row.WorkflowDefinitionId, row.AttributeConfigVersion, ct));
        var values = InstanceData.Values(JsonSerializer.Deserialize<IReadOnlyList<InstanceSection>>(row.CurrentData, Json));
        CheckMandatory(attributes, values);
        var routingAttributes = InstanceData.ForElsa(setup.Attributes, values);
        await new TicketAttributesValidator(setup.Attributes).ValidateAndThrowAsync(JsonSerializer.SerializeToElement(routingAttributes), ct);

        Touch(row);
        var submission = Audit(row, me, setup, task, action.ActionKey, request.Remark, toElsa: true);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        var completion = new Dictionary<string, object> { ["attributes"] = routingAttributes };
        if (!string.IsNullOrWhiteSpace(request.Remark)) completion["reason"] = request.Remark;
        await CallElsaAsync(row, submission, () => CompleteAsync(user, task, action.ActionKey, completion, submission, ct), user, ct);
        return ToResponse(row);
    }

    /// <summary>Read an instance: its creator, configurators, and whoever may read its Elsa instance (monitors, task
    /// participants). Else 404. An open instance is brought up to date with Elsa first (a supervisor may have cancelled it).</summary>
    public async Task<WorkflowInstanceResponse> GetAsync(ClaimsPrincipal user, long instanceNumber, CancellationToken ct)
    {
        var me = Me(user);
        var row = await db.WorkflowInstances.SingleOrDefaultAsync(x => x.InstanceNumber == instanceNumber && x.TenantId == me.Tenant, ct);
        if (row is null || !(row.CreatedBy == me.Id || me.IsConfigurator
                || row.ElsaInstanceId is { } elsaId && await access.CanReadInstanceAsync(elsaId, user, ct)))
            throw new ApiException(404, "Workflow instance not found.");
        if (row.Status == InstanceStatus.Open && await FollowElsaAsync(row, user, ct) is not null) await db.SaveChangesAsync(ct);
        return ToResponse(row);
    }

    /// <summary>
    /// Instances whose searchable attributes match every filter, newest first. Configurators see every instance; others
    /// their own and those of workflows they monitor.
    /// </summary>
    public async Task<InstanceSearchPage> SearchAsync(ClaimsPrincipal user, InstanceSearchRequest request, CancellationToken ct)
    {
        var me = Me(user);
        var query = db.WorkflowInstances.AsNoTracking().Where(x => x.TenantId == me.Tenant);
        if (!WorkflowAccess.CanListAll(me))
        {
            // shortcut: reads every configuration row of the tenant, as TicketService.ListAsync does; index monitor groups if that grows.
            var monitored = (await db.WorkflowConfigurations.AsNoTracking().Where(x => x.TenantId == me.Tenant)
                    .Select(x => new { x.DefinitionId, x.ConfigurationJson }).ToListAsync(ct))
                .Where(x => WorkflowAccess.IsMonitor(me, ConfigurationJson.Read<WorkflowSetup>(x.ConfigurationJson)))
                .Select(x => x.DefinitionId).Distinct().ToList();
            query = query.Where(x => x.CreatedBy == me.Id || monitored.Contains(x.WorkflowDefinitionId));
        }
        if (!string.IsNullOrWhiteSpace(request.WorkflowDefinitionId)) query = query.Where(x => x.WorkflowDefinitionId == request.WorkflowDefinitionId);
        if (request.Status?.ToUpperInvariant() is { Length: > 0 } status)
            query = status is InstanceStatus.Draft or InstanceStatus.Open or InstanceStatus.Completed or InstanceStatus.Cancelled
                ? query.Where(x => x.Status == status)
                : throw new ApiException(400, "status must be DRAFT, OPEN, COMPLETED or CANCELLED.");
        foreach (var filter in request.Filters ?? [])
        {
            var matches = Matching(filter);
            query = query.Where(x => matches.Any(v => v.InstanceNumber == x.InstanceNumber));
        }

        var total = await query.LongCountAsync(ct);
        var items = await query.OrderByDescending(x => x.InstanceNumber).Skip(Math.Max(request.Skip, 0)).Take(Math.Clamp(request.Take, 1, 100))
            .Select(x => new InstanceSummary(x.InstanceNumber, x.WorkflowDefinitionId, x.Status, x.CurrentStageKey, x.CreatedBy, x.CreatedAt, x.UpdatedAt))
            .ToListAsync(ct);
        return new(items, total);
    }

    // ---- loading and access

    private static Caller Me(ClaimsPrincipal user)
    {
        var me = Caller.From(user);
        return string.IsNullOrWhiteSpace(me.Id) ? throw new ApiException(403, "A stable authenticated user ID is required.") : me;
    }

    private async Task<WorkflowInstanceRecord> LoadAsync(Caller me, long number, int? rowVersion, CancellationToken ct)
    {
        var row = await db.WorkflowInstances.SingleOrDefaultAsync(x => x.InstanceNumber == number && x.TenantId == me.Tenant, ct)
            ?? throw new ApiException(404, "Workflow instance not found.");
        if (row.Status is InstanceStatus.Completed or InstanceStatus.Cancelled) throw new ApiException(409, $"The instance is {row.Status}.");
        if (rowVersion != row.RowVersion) throw new ApiException(409, "The instance changed. Read it again and send its current row_version.");
        return row;
    }

    /// <summary>Who may save: a DRAFT's creator; on an OPEN instance, whoever holds (has claimed) one of its open tasks.
    /// Returns that task (null for a draft).</summary>
    private async Task<ElsaUserTask?> HolderTaskAsync(ClaimsPrincipal user, Caller me, WorkflowInstanceRecord row, CancellationToken ct)
    {
        if (row.Status == InstanceStatus.Draft)
            return row.CreatedBy == me.Id ? null : throw new ApiException(403, "Only the requester can change a draft.");
        var actor = await ActorAsync(user, ct);
        // shortcut: when one person holds two branches of a fork, the first one is used; add stage_key to the request if that happens.
        return (await OpenTasksAsync(row, actor, ct)).FirstOrDefault(t => t.Status == UserTaskStatus.Assigned && t.Assignee?.Id == actor.Subject.Id)
            ?? throw new ApiException(403, "Claim this instance's task before changing it.");
    }

    private async Task<UserTaskActor> ActorAsync(ClaimsPrincipal user, CancellationToken ct) =>
        await identities.ResolveAsync(user, ct) ?? throw new ApiException(403, "Unknown task user.");

    private static bool SameJson(string a, string b)
    {
        using var left = JsonDocument.Parse(a);
        using var right = JsonDocument.Parse(b);
        return JsonElement.DeepEquals(left.RootElement, right.RootElement);
    }

    private async Task<IReadOnlyList<ElsaUserTask>> OpenTasksAsync(WorkflowInstanceRecord row, UserTaskActor actor, CancellationToken ct)
    {
        var scope = new UserTaskQueryScope(row.TenantId, actor.Subject, [], IsManager: true, UserTaskQueryScopeKind.All, ExcludeBlocking: false);
        var result = await tasks.QueryAsync(new UserTaskQuery
        {
            TenantId = row.TenantId, Scope = scope, WorkflowInstanceId = row.ElsaInstanceId, Limit = 100,
            Statuses = [UserTaskStatus.Unassigned, UserTaskStatus.Available, UserTaskStatus.Assigned]
        }, ct);
        return result.Items.ToList();
    }

    private async Task<WorkflowSetup> SetupAsync(WorkflowInstanceRecord row, CancellationToken ct) =>
        ConfigurationJson.Read<WorkflowSetup>(await db.WorkflowConfigurations.AsNoTracking()
            .Where(x => x.DefinitionVersionId == row.DefinitionVersionId).Select(x => x.ConfigurationJson).SingleAsync(ct));

    private static string? StageOf(ElsaUserTask? task) => task?.TaskType switch
    {
        null => null,
        TicketReview.CorrectionTaskType => CorrectionStage,
        var type when type.StartsWith(TicketReview.StageTaskType("")) => type[TicketReview.StageTaskType("").Length..],
        _ => null
    };

    // ---- writing

    /// <summary>yyMM + the month's next counter, from il_workflow.instance_number_counters. The row lock is held until the
    /// caller's transaction ends, so two new instances never get the same number.</summary>
    private async Task<long> NextNumberAsync(DateTimeOffset now, CancellationToken ct)
    {
        var month = InstanceNumber.Month(now);
        var counter = await db.Database.SqlQuery<int>($"""
            INSERT INTO il_workflow.instance_number_counters (month, last_value) VALUES ({month}, 1)
            ON CONFLICT (month) DO UPDATE SET last_value = il_workflow.instance_number_counters.last_value + 1
            RETURNING last_value AS "Value"
            """).ToListAsync(ct);
        return InstanceNumber.Compose(month, counter.Single());
    }

    private static void Touch(WorkflowInstanceRecord row)
    {
        row.RowVersion++;
        row.UpdatedAt = DateTimeOffset.UtcNow;
    }

    private static void CheckMandatory(IEnumerable<IlWorkflow.Contracts.AttributeConfigurations.AttributeConfigurationAttribute> attributes,
        IReadOnlyDictionary<string, JsonElement> values)
    {
        var missing = InstanceData.MissingMandatory(attributes, values);
        if (missing.Count > 0) throw new ValidationException(missing.Select(key => new ValidationFailure(key, $"'{key}' is mandatory.")));
    }

    private async Task ReplaceSearchRowsAsync(WorkflowInstanceRecord row,
        IEnumerable<IlWorkflow.Contracts.AttributeConfigurations.AttributeConfigurationAttribute> attributes,
        IReadOnlyDictionary<string, JsonElement> values, CancellationToken ct)
    {
        await db.InstanceSearchIndex.Where(x => x.InstanceNumber == row.InstanceNumber).ExecuteDeleteAsync(ct);
        db.InstanceSearchIndex.AddRange(InstanceData.SearchValues(attributes, values).Select(v => new InstanceSearchRow
        {
            InstanceNumber = row.InstanceNumber, WorkflowDefinitionId = row.WorkflowDefinitionId, AttrKey = v.Key,
            ValText = v.Text, ValNum = v.Number, ValDateTime = v.DateTime, ValDate = v.Date, ValTime = v.Time
        }));
    }

    private StageSubmission Audit(WorkflowInstanceRecord row, Caller me, WorkflowSetup setup, ElsaUserTask? task, string action, string? remark, bool toElsa)
    {
        var stageKey = StageOf(task);
        // The group the person acted for: a stage's assignment group, or a requester group, that they belong to.
        var groups = stageKey is null or CorrectionStage ? setup.RequesterGroups : setup.FindStage(stageKey)?.Assignment.Groups;
        var submission = new StageSubmission
        {
            InstanceNumber = row.InstanceNumber, SubmissionStageKey = stageKey, SubmissionAction = action, SubmissionRemark = remark,
            SubmittedBy = me.Id!, SubmittedByGroup = (groups ?? []).FirstOrDefault(me.Groups.Contains), SubmittedPayload = row.CurrentData,
            ElsaSyncStatus = toElsa ? SyncStatus.Pending : SyncStatus.NotNeeded, CreatedAt = row.UpdatedAt
        };
        db.StageSubmissions.Add(submission);
        return submission;
    }

    // ---- Elsa

    private async Task StartAsync(WorkflowInstanceRecord row, Dictionary<string, JsonElement> attributes, CancellationToken ct)
    {
        var started = await starter.StartWorkflowAsync(new StartWorkflowRequest
        {
            // The version pinned when the instance was created, even if a newer one was published meanwhile.
            WorkflowDefinitionHandle = WorkflowDefinitionHandle.ByDefinitionVersionId(row.DefinitionVersionId),
            CorrelationId = row.InstanceNumber.ToString(),
            Input = TicketState.StartInput(row.CreatedBy, attributes)
        }, ct);
        if (started.CannotStart) throw new ApiException(409, "The workflow could not be started.");
        row.ElsaInstanceId = started.WorkflowInstanceId;
    }

    private async Task CompleteAsync(ClaimsPrincipal user, ElsaUserTask task, string actionKey, Dictionary<string, object> data,
        StageSubmission submission, CancellationToken ct)
    {
        var actor = await ActorAsync(user, ct);
        // The audit row's id makes the operation id: Elsa ignores a repeat of the same operation.
        var result = await taskManager.CompleteAsync("", task.Id, new(task.Revision, $"workflow-instance-submission-{submission.Id}", actionKey,
            JsonSerializer.SerializeToElement(data)), actor, ct);
        if (!result.Accepted)
            throw new ApiException(result.ConflictCode switch { "not-found" => 404, "forbidden" => 403, _ => 409 },
                $"The task refused this step ({result.ConflictCode ?? "conflict"}). Read the instance again and retry.");
    }

    /// <summary>Runs the Elsa call after our data is committed, then records where the instance went. A failure marks the
    /// audit row FAILED and is rethrown; the saved data stays.</summary>
    private async Task CallElsaAsync(WorkflowInstanceRecord row, StageSubmission submission, Func<Task> call, ClaimsPrincipal user, CancellationToken ct)
    {
        try
        {
            await call();
            // Save the Elsa instance id (and OPEN) at once, so a failure below can never lead to a second start.
            if (row.ElsaInstanceId is not null && row.Status == InstanceStatus.Draft) row.Status = InstanceStatus.Open;
            submission.ElsaSyncStatus = SyncStatus.Done;
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch when (submission.ElsaSyncStatus == SyncStatus.Pending)
        {
            submission.ElsaSyncStatus = SyncStatus.Failed;
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
        // Elsa has moved on; only where it went is left to record (a later GET catches up if this fails).
        submission.NextStageKeys = await FollowElsaAsync(row, user, ct) ?? [];
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Copies the Elsa instance's state onto the row: OPEN while it runs, COMPLETED when it finished, CANCELLED when cancelled;
    /// the open stages from its open tasks. Elsa resumes inside the request, so this is current right after a start or completion.
    /// Returns the open stage keys, or null when nothing changed.
    /// </summary>
    private async Task<string[]?> FollowElsaAsync(WorkflowInstanceRecord row, ClaimsPrincipal user, CancellationToken ct)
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

    // ---- search

    private IQueryable<InstanceSearchRow> Matching(InstanceSearchFilter filter)
    {
        var rows = db.InstanceSearchIndex.Where(x => x.AttrKey == filter.AttributeKey);
        var op = filter.Operator?.ToLowerInvariant() ?? "";
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        if (filter.Value.ValueKind == JsonValueKind.Number) return Compare(rows, x => x.ValNum, op, (decimal?)filter.Value.GetDecimal());
        if (filter.Value.ValueKind != JsonValueKind.String) throw new ApiException(400, $"Filter on '{filter.AttributeKey}': value must be a number or a string.");

        var text = filter.Value.GetString()!;
        if (op == "contains") return rows.Where(x => EF.Functions.ILike(x.ValText, "%" + text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%"));
        if (op == "eq") return rows.Where(x => x.ValText == text);
        if (DateOnly.TryParseExact(text, "yyyy-MM-dd", invariant, System.Globalization.DateTimeStyles.None, out var date))
            return Compare(rows, x => x.ValDate, op, (DateOnly?)date);
        if (DateTimeOffset.TryParse(text, invariant, System.Globalization.DateTimeStyles.AssumeUniversal, out var at))
            return Compare(rows, x => x.ValDateTime, op, (DateTimeOffset?)at.ToUniversalTime());
        if (TimeOnly.TryParse(text, invariant, out var time)) return Compare(rows, x => x.ValTime, op, (TimeOnly?)time);
        throw new ApiException(400, $"Filter on '{filter.AttributeKey}': {op} needs a number, date (yyyy-MM-dd), date-time or time.");
    }

    private static IQueryable<InstanceSearchRow> Compare<T>(IQueryable<InstanceSearchRow> rows, Expression<Func<InstanceSearchRow, T>> column, string op, T value)
    {
        Expression<Func<T>> parameter = () => value; // a closure, so EF sends the value as a query parameter
        var left = column.Body;
        var right = parameter.Body;
        Expression body = op switch
        {
            "eq" => Expression.Equal(left, right),
            "gt" => Expression.GreaterThan(left, right),
            "gte" => Expression.GreaterThanOrEqual(left, right),
            "lt" => Expression.LessThan(left, right),
            "lte" => Expression.LessThanOrEqual(left, right),
            _ => throw new ApiException(400, $"Unknown operator '{op}'. Use eq, gt, gte, lt, lte or contains.")
        };
        return rows.Where(Expression.Lambda<Func<InstanceSearchRow, bool>>(body, column.Parameters));
    }

    private static WorkflowInstanceResponse ToResponse(WorkflowInstanceRecord row) => new(
        row.InstanceNumber, row.WorkflowDefinitionId, row.WorkflowVersion, row.AttributeConfigVersion, row.ElsaInstanceId, row.Status,
        row.CurrentStageKey, JsonSerializer.Deserialize<IReadOnlyList<InstanceSection>>(row.CurrentData, Json) ?? [],
        row.DraftData is null ? null : JsonSerializer.Deserialize<IReadOnlyList<InstanceSection>>(row.DraftData, Json),
        row.RowVersion, row.CreatedBy, row.CreatedAt, row.UpdatedAt);
}
