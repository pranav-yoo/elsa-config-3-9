using System.Security.Claims;
using System.Text.Json;
using Elsa.UserTasks.Models;
using FluentValidation;
using FluentValidation.Results;
using ILWorkFlow.Contracts.WorkflowInstances;
using ILWorkFlow.Infrastructure.Services;
using ILWorkFlow.Infrastructure.Workflows;
using ElsaUserTask = Elsa.UserTasks.Models.UserTask;

namespace ILWorkFlow.Application.Services;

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
public sealed class WorkflowInstanceService(IWorkflowInstanceInfra instances, IWorkflowConfigurationService configurations,
    IAttributeConfigurationLookup attributeConfigurations, WorkflowAccessService access, IUserInfra users, ITaskInfra tasks, IAuditInfra audits)
{
    private const string CorrectionStage = WorkflowInstanceInfra.CorrectionStage;
    private static readonly JsonSerializerOptions Json = AttributeConfigurationLookup.Json;

    /// <summary>Draft or Submit, as save_type says.</summary>
    public async Task<WorkflowInstanceResponse> SaveAsync(ClaimsPrincipal user, SaveInstanceRequest request, CancellationToken ct)
    {
        await new SaveInstanceRequestValidator().ValidateAndThrowAsync(request, ct);
        var submit = request.SaveType!.ToUpperInvariant() == "SUBMIT";
        var me = Me(user);
        WorkflowInstanceRecord row;
        WorkflowSetup setup;
        ElsaUserTask? task = null;
        await using var transaction = await instances.BeginTransactionAsync(ct);

        if (string.IsNullOrEmpty(request.InstanceNumber))
        {
            var (versionId, published) = await configurations.GetPublishedAsync(request.WorkflowDefinitionId!, ct);
            setup = published;
            if (!WorkflowAccess.CanRaise(me, setup))
                throw new DomainException(ErrorCode.Forbidden, "Only members of this workflow's requester groups can raise it.");
            row = await instances.CreateAsync(me, request.WorkflowDefinitionId!, versionId, ct);
        }
        else
        {
            row = await LoadAsync(me, request.InstanceNumber, request.RowVersion, ct);
            setup = await instances.SetupAsync(row, ct);
            task = await HolderTaskAsync(user, me, row, ct);
        }

        var configuration = await attributeConfigurations.GetPayloadAsync(row.WorkflowDefinitionId, row.AttributeConfigVersion, ct);
        await new InstanceDataValidator(configuration, submit).ValidateAndThrowAsync(request.Data ?? [], ct);
        var values = InstanceData.Values(request.Data);
        var data = JsonSerializer.Serialize(request.Data ?? [], Json);

        if (!submit)
        {
            row.DraftData = data;
            Touch(row);
            await instances.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return ToResponse(row);
        }

        // The requester's first submit starts the Elsa instance; a correction's submit resumes it. An approver's does neither.
        var callsElsa = row.Status == InstanceStatus.Draft || task?.TaskType == TicketReview.CorrectionTaskType;
        var routingAttributes = InstanceData.ForElsa(setup.Attributes, values);
        // Elsa checks the routing copy against the workflow's declared types; check before committing so it cannot fail after.
        if (callsElsa) await new TicketAttributesValidator(setup.Attributes).ValidateAndThrowAsync(JsonSerializer.SerializeToElement(routingAttributes), ct);

        row.CurrentData = data;
        row.DraftData = null;
        Touch(row);
        var submission = Audit(row, me, setup, task, WorkflowInstanceInfra.SubmitAction, null, callsElsa);
        // Kafka off: the audit and search rows commit with the data. Kafka on: they are published after the step (below).
        if (!audits.UsesKafka) await audits.AddAsync(submission, row.WorkflowDefinitionId, row.AttributeConfigVersion, replaceIndex: true, ct);
        await instances.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        if (callsElsa)
            await CallElsaAsync(row, submission, async () =>
            {
                if (task is null) await instances.StartAsync(row, routingAttributes, ct);
                else await instances.CompleteAsync(user, task, TaskActionKeys.Resubmit, new() { ["attributes"] = routingAttributes }, OperationId(row), ct);
            }, user, replaceIndex: true, ct);
        else await audits.PublishAsync(AuditMessage.From(submission, row, replaceIndex: true), ct);
        return ToResponse(row);
    }

    /// <summary>An approver presses one of their stage's buttons. Needs the claimed task and no unsubmitted draft.</summary>
    public async Task<WorkflowInstanceResponse> ActAsync(ClaimsPrincipal user, InstanceActionRequest request, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(request.InstanceNumber)) throw Errors.Validation("instance_number is required.");
        var me = Me(user);
        await using var transaction = await instances.BeginTransactionAsync(ct);
        var row = await LoadAsync(me, request.InstanceNumber, request.RowVersion, ct);
        var task = await HolderTaskAsync(user, me, row, ct);
        if (task is null || task.TaskType == TicketReview.CorrectionTaskType)
            throw new DomainException(ErrorCode.Forbidden, "Only the approver holding this stage's task can take an action; the requester submits.");
        if (row.DraftData is { } draft && !SameJson(draft, row.CurrentData))
            throw new DomainException(ErrorCode.Conflict, "There are unsubmitted draft changes. Submit them (or save the draft back to the submitted data) first.");

        var setup = await instances.SetupAsync(row, ct);
        var stage = setup.FindStage(WorkflowInstanceInfra.StageOf(task)!);
        await new InstanceActionRequestValidator(stage).ValidateAndThrowAsync(request, ct);
        var action = InstanceActionRequestValidator.Find(stage, request.ActionKey)!;

        // The submitted data must still be complete: the action routes on it.
        var current = JsonSerializer.Deserialize<IReadOnlyList<InstanceSection>>(row.CurrentData, Json) ?? [];
        await new InstanceDataValidator(await attributeConfigurations.GetPayloadAsync(row.WorkflowDefinitionId, row.AttributeConfigVersion, ct), submit: true)
            .ValidateAndThrowAsync(current, ct);
        var values = InstanceData.Values(current);
        var routingAttributes = InstanceData.ForElsa(setup.Attributes, values);
        await new TicketAttributesValidator(setup.Attributes).ValidateAndThrowAsync(JsonSerializer.SerializeToElement(routingAttributes), ct);

        Touch(row);
        var submission = Audit(row, me, setup, task, action.ActionKey, request.Remark, toElsa: true);
        if (!audits.UsesKafka) await audits.AddAsync(submission, row.WorkflowDefinitionId, row.AttributeConfigVersion, replaceIndex: false, ct);
        await instances.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        var completion = new Dictionary<string, object> { ["attributes"] = routingAttributes };
        if (!string.IsNullOrWhiteSpace(request.Remark)) completion["reason"] = request.Remark;
        await CallElsaAsync(row, submission, () => instances.CompleteAsync(user, task, action.ActionKey, completion, OperationId(row), ct), user,
            replaceIndex: false, ct);
        return ToResponse(row);
    }

    /// <summary>The instance's history (its audit), oldest first; for whoever may read the instance.</summary>
    public async Task<IReadOnlyList<InstanceHistoryEntry>> HistoryAsync(ClaimsPrincipal user, InstanceHistoryRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.InstanceNumber)) throw Errors.Validation("instance_number is required.");
        await GetAsync(user, request.InstanceNumber, ct); // the read rules: 404 when the caller may not read it
        var rows = await instances.HistoryAsync(request.InstanceNumber, ct);
        var names = await users.DetailsAsync(rows.Select(x => x.SubmittedBy).Distinct().ToArray(), ct);
        return rows.Select(x => new InstanceHistoryEntry(
            x.SubmissionStageKey, x.SubmissionAction, x.SubmissionRemark, x.SubmittedBy,
            names.GetValueOrDefault(x.SubmittedBy)?.Name ?? x.SubmittedBy, x.SubmittedByGroup, x.NextStageKeys,
            x.FieldDiffs is null ? null : JsonSerializer.Deserialize<JsonElement>(x.FieldDiffs), x.CreatedAt)).ToList();
    }

    /// <summary>Cancels the whole instance: a monitor whose role may cancel tasks, or a configurator. A draft has no Elsa run
    /// to stop. Unsubmitted drafts are discarded; the audit keeps the submitted data.</summary>
    public async Task<WorkflowInstanceResponse> CancelAsync(ClaimsPrincipal user, CancelInstanceRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.InstanceNumber)) throw Errors.Validation("instance_number is required.");
        if (string.IsNullOrWhiteSpace(request.Remark)) throw Errors.Validation("remark is required to cancel.");
        var me = Me(user);
        await using var transaction = await instances.BeginTransactionAsync(ct);
        var row = await LoadAsync(me, request.InstanceNumber, request.RowVersion, ct);
        var setup = await instances.SetupAsync(row, ct);
        if (!me.IsConfigurator && !(WorkflowAccess.IsMonitor(me, setup) && me.Can("user-tasks", "cancel")))
            throw new DomainException(ErrorCode.Forbidden, "Only a configurator, or a monitor of this workflow whose role may cancel, can cancel it.");

        var callsElsa = row.ElsaInstanceId is not null;
        row.DraftData = null;
        row.Status = InstanceStatus.Cancelled;
        Touch(row);
        var submission = Audit(row, me, setup, null, WorkflowInstanceInfra.CancelAction, request.Remark.Trim(), toElsa: false);
        submission.SubmissionStageKey = row.CurrentStageKey;

        // Elsa first, inside our transaction: if it does not stop the run nothing is committed and the cancel can simply be
        // retried. If our commit fails after Elsa stopped, the next read follows Elsa to CANCELLED (FollowElsaAsync).
        // Not CallElsaAsync: the outcome is known, and following Elsa now would read the run before it stopped.
        if (callsElsa)
        {
            if (!await instances.CancelElsaAsync(row, ct))
                throw new DomainException(ErrorCode.ServiceUnavailable, "The workflow engine did not stop the run; nothing was changed. Try again later.");
            submission.ElsaSyncStatus = SyncStatus.Done;
        }
        if (!audits.UsesKafka) await audits.AddAsync(submission, row.WorkflowDefinitionId, row.AttributeConfigVersion, replaceIndex: false, ct);
        await instances.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await audits.PublishAsync(AuditMessage.From(submission, row, replaceIndex: false), ct);
        return ToResponse(row);
    }

    /// <summary>Read an instance: its creator, configurators, and whoever may read its Elsa instance (monitors, task
    /// participants). Else 404. An open instance is brought up to date with Elsa first (a supervisor may have cancelled it).</summary>
    public async Task<WorkflowInstanceResponse> GetAsync(ClaimsPrincipal user, string instanceNumber, CancellationToken ct)
    {
        var me = Me(user);
        var row = await instances.FindAsync(me.Tenant, instanceNumber, ct);
        if (row is null || !(row.CreatedBy == me.Id || me.IsConfigurator
                || row.ElsaInstanceId is { } elsaId && await access.CanReadInstanceAsync(elsaId, user, ct)))
            throw new DomainException(ErrorCode.NotFound, "Workflow instance not found.");
        if (row.Status == InstanceStatus.Open && await instances.FollowElsaAsync(row, user, ct) is not null) await instances.SaveChangesAsync(ct);
        return ToResponse(row);
    }

    /// <summary>
    /// Instances whose searchable attributes match every filter, newest first. Configurators see every instance; others
    /// their own and those of workflows they monitor. mine: only the instances I take part in (the dashboard's rule).
    /// </summary>
    public async Task<Page<InstanceSummary>> SearchAsync(ClaimsPrincipal user, InstanceSearchRequest request, CancellationToken ct)
    {
        Paging.Check(request.PageNo, request.PageSize);
        await new InstanceSearchRequestValidator().ValidateAndThrowAsync(request, ct);
        var me = Me(user);
        InstanceInvolvement? mine = null;
        if (request.Mine)
        {
            var (workedOn, waiting) = await tasks.MyInstancesAsync(user, ct);
            mine = new(me, workedOn, waiting, []);
        }
        return await instances.SearchAsync(me, request, mine, ct);
    }

    // ---- loading and access

    private static Caller Me(ClaimsPrincipal user)
    {
        var me = Caller.From(user);
        return string.IsNullOrWhiteSpace(me.Id) ? throw new DomainException(ErrorCode.Forbidden, "A stable authenticated user ID is required.") : me;
    }

    private async Task<WorkflowInstanceRecord> LoadAsync(Caller me, string number, int? rowVersion, CancellationToken ct)
    {
        var row = await instances.FindAsync(me.Tenant, number, ct)
            ?? throw new DomainException(ErrorCode.NotFound, "Workflow instance not found.");
        if (row.Status is InstanceStatus.Completed or InstanceStatus.Cancelled) throw new DomainException(ErrorCode.Conflict, $"The instance is {row.Status}.");
        if (rowVersion != row.RowVersion) throw new DomainException(ErrorCode.Conflict, "The instance changed. Read it again and send its current row_version.");
        return row;
    }

    /// <summary>Who may save: a DRAFT's creator; on an OPEN instance, whoever holds (has claimed) one of its open tasks.
    /// Returns that task (null for a draft).</summary>
    private async Task<ElsaUserTask?> HolderTaskAsync(ClaimsPrincipal user, Caller me, WorkflowInstanceRecord row, CancellationToken ct)
    {
        if (row.Status == InstanceStatus.Draft)
            return row.CreatedBy == me.Id ? null : throw new DomainException(ErrorCode.Forbidden, "Only the requester can change a draft.");
        var actor = await instances.ActorAsync(user, ct);
        // shortcut: when one person holds two branches of a fork, the first one is used; add stage_key to the request if that happens.
        return (await instances.OpenTasksAsync(row, actor, ct)).FirstOrDefault(t => t.Status == UserTaskStatus.Assigned && t.Assignee?.Id == actor.Subject.Id)
            ?? throw new DomainException(ErrorCode.Forbidden, "Claim this instance's task before changing it.");
    }

    private static bool SameJson(string a, string b)
    {
        using var left = JsonDocument.Parse(a);
        using var right = JsonDocument.Parse(b);
        return JsonElement.DeepEquals(left.RootElement, right.RootElement);
    }

    // ---- writing

    private static void Touch(WorkflowInstanceRecord row)
    {
        row.RowVersion++;
        row.UpdatedAt = DateTimeOffset.UtcNow;
    }


    private StageSubmission Audit(WorkflowInstanceRecord row, Caller me, WorkflowSetup setup, ElsaUserTask? task, string action, string? remark, bool toElsa)
    {
        var stageKey = WorkflowInstanceInfra.StageOf(task);
        // The group the person acted for: a stage's assignment group, or a requester group, that they belong to.
        var groups = stageKey is null or CorrectionStage ? setup.RequesterGroups : setup.FindStage(stageKey)?.Assignment.Groups;
        var submission = new StageSubmission
        {
            InstanceNumber = row.InstanceNumber, RowVersion = row.RowVersion, SubmissionStageKey = stageKey, SubmissionAction = action, SubmissionRemark = remark,
            SubmittedBy = me.Id!, SubmittedByGroup = (groups ?? []).FirstOrDefault(me.Groups.Contains), SubmittedPayload = row.CurrentData,
            ElsaSyncStatus = toElsa ? SyncStatus.Pending : SyncStatus.NotNeeded, CreatedAt = row.UpdatedAt
        };
        return submission;
    }

    /// <summary>The Elsa operation id of this step: Elsa ignores a repeat of the same one.</summary>
    private static string OperationId(WorkflowInstanceRecord row) => $"workflow-instance-{row.InstanceNumber}-{row.RowVersion}";

    /// <summary>Runs the Elsa call after our data is committed, then records where the instance went. A failure marks the
    /// audit row FAILED and is rethrown; the saved data stays. With Kafka on, the step is published either way.</summary>
    private async Task CallElsaAsync(WorkflowInstanceRecord row, StageSubmission submission, Func<Task> call, ClaimsPrincipal user, bool replaceIndex,
        CancellationToken ct)
    {
        try
        {
            await call();
            // Save the Elsa instance id (and OPEN) at once, so a failure below can never lead to a second start.
            if (row.ElsaInstanceId is not null && row.Status == InstanceStatus.Draft) row.Status = InstanceStatus.Open;
            submission.ElsaSyncStatus = SyncStatus.Done;
            await instances.SaveChangesAsync(CancellationToken.None);
        }
        catch when (submission.ElsaSyncStatus == SyncStatus.Pending)
        {
            submission.ElsaSyncStatus = SyncStatus.Failed;
            await instances.SaveChangesAsync(CancellationToken.None);
            await audits.PublishAsync(AuditMessage.From(submission, row, replaceIndex), CancellationToken.None);
            throw;
        }
        // Elsa has moved on; only where it went is left to record (a later GET catches up if this fails).
        submission.NextStageKeys = await instances.FollowElsaAsync(row, user, ct) ?? [];
        await instances.SaveChangesAsync(ct);
        await audits.PublishAsync(AuditMessage.From(submission, row, replaceIndex), ct);
    }

    private static WorkflowInstanceResponse ToResponse(WorkflowInstanceRecord row) => new(
        row.InstanceNumber, row.WorkflowDefinitionId, row.WorkflowVersion, row.AttributeConfigVersion, row.ElsaInstanceId, row.Status,
        row.CurrentStageKey, JsonSerializer.Deserialize<IReadOnlyList<InstanceSection>>(row.CurrentData, Json) ?? [],
        row.DraftData is null ? null : JsonSerializer.Deserialize<IReadOnlyList<InstanceSection>>(row.DraftData, Json),
        row.RowVersion, row.CreatedBy, row.CreatedAt, row.UpdatedAt);
}
