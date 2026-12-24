using System.Reflection;
using Elsa.Persistence.EFCore;
using Elsa.UserTasks.Models;
using Elsa.UserTasks.Persistence.EFCore;
using Elsa.UserTasks.Persistence.EFCore.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ILWorkFlow.Infrastructure.Persistence.UserTasks;

/// <summary>Our extra task conditions, added to Elsa's own task query before it counts and pages.</summary>
public sealed record TaskFilter(
    IReadOnlyCollection<string>? ElsaInstanceIds = null,
    IReadOnlyCollection<string>? DefinitionIds = null,
    bool Unowned = false,
    string? ExceptTaskType = null,
    ParticipantReference? CompletedBy = null,
    IReadOnlyCollection<UserTaskStatus>? OnePerInstance = null,
    IReadOnlyCollection<string>? OrDefinitionIds = null)
{
    public IQueryable<UserTaskRecord> Apply(IQueryable<UserTaskRecord> tasks, UserTasksElsaDbContext db)
    {
        if (ElsaInstanceIds is { } ids) tasks = tasks.Where(x => ids.Contains(x.WorkflowInstanceId));
        if (DefinitionIds is { } definitions) tasks = tasks.Where(x => definitions.Contains(x.WorkflowDefinitionId));
        if (Unowned) tasks = tasks.Where(x => x.AssigneeId == null);
        if (ExceptTaskType is { } type) tasks = tasks.Where(x => x.TaskType != type);
        if (OnePerInstance is { } statuses) // of an instance's tasks in these statuses, only the last (completed, or created while open)
            tasks = tasks.Where(x => !db.UserTasks.Any(later => later.TenantId == x.TenantId
                && later.WorkflowInstanceId == x.WorkflowInstanceId && statuses.Contains(later.Status)
                && ((later.CompletedAt ?? later.CreatedAt) > (x.CompletedAt ?? x.CreatedAt)
                    || ((later.CompletedAt ?? later.CreatedAt) == (x.CompletedAt ?? x.CreatedAt) && later.Id.CompareTo(x.Id) > 0))));
        if (CompletedBy is { } actor)
        {
            // Tasks this participant asked to complete (Elsa records CompletionRequested before the task finishes).
            var actorType = actor.Type.ToString();
            tasks = tasks.Where(task => db.UserTaskEvents.Any(e => e.TenantId == task.TenantId && e.TaskId == task.Id
                && e.EventType == "CompletionRequested" && e.ActorProvider == actor.Provider && e.ActorType == actorType && e.ActorId == actor.Id));
        }
        return tasks;
    }
}

/// <summary>
/// Elsa's own task query with our <see cref="TaskFilter"/> added. Elsa (3.10.3) builds, orders, pages and loads the tasks
/// with its repository's private methods, bound here once by reflection; nothing of ours writes SQL against its tables.
/// Elsa's public query filters only one instance or one stage, which is why this exists. After an Elsa upgrade the
/// startup check (<see cref="EnsureBound"/>) fails loudly if those methods moved.
/// </summary>
public sealed class ElsaTaskQuery(IServiceProvider services)
{
    private static readonly Func<UserTasksElsaDbContext, UserTaskQuery, IQueryable<UserTaskRecord>> BuildQuery = Bind<Func<UserTasksElsaDbContext, UserTaskQuery, IQueryable<UserTaskRecord>>>("BuildQuery");
    private static readonly Func<IQueryable<UserTaskRecord>, UserTaskQuery, IQueryable<UserTaskRecord>> ApplyOrdering = Bind<Func<IQueryable<UserTaskRecord>, UserTaskQuery, IQueryable<UserTaskRecord>>>("ApplyOrdering");
    private static readonly Func<UserTasksElsaDbContext, IReadOnlyCollection<UserTaskRecord>, CancellationToken, Task<List<UserTask>>> LoadAggregates =
        Bind<Func<UserTasksElsaDbContext, IReadOnlyCollection<UserTaskRecord>, CancellationToken, Task<List<UserTask>>>>("LoadAggregatesAsync");

    /// <summary>Call at startup: throws if any of Elsa's private methods is missing or changed.</summary>
    public static void EnsureBound() => _ = BuildQuery;

    /// <summary>Page <paramref name="pageNo"/> of Elsa's query with <paramref name="filter"/> applied first, and the total, in
    /// Elsa's order, or in the order <paramref name="reorder"/> gives the matching tasks (id, workflow instance id; Elsa's order
    /// in, task ids out).</summary>
    public async Task<(List<UserTask> Items, int Total)> PageAsync(UserTaskQuery query, TaskFilter filter, int pageNo, int pageSize,
        Func<IReadOnlyList<(string Id, string? InstanceId)>, CancellationToken, Task<IReadOnlyList<string>>>? reorder, CancellationToken ct)
    {
        await using var db = await CreateDbContextAsync(ct);
        var tasks = BuildQuery(db, query);
        if (filter.OrDefinitionIds is { } definitions)
        {
            // A monitor: every task of these workflows, plus what the scope finds (their own tasks) in the others.
            var scoped = tasks;
            tasks = BuildQuery(db, query with { Scope = null }).Where(x => definitions.Contains(x.WorkflowDefinitionId) || scoped.Any(own => own.Id == x.Id));
        }
        var records = ApplyOrdering(filter.Apply(tasks, db), query);
        if (reorder is null)
        {
            var total = await records.CountAsync(ct);
            var page = await records.Skip(Paging.Skip(pageNo, pageSize)).Take(pageSize).ToListAsync(ct);
            return (await LoadAggregates(db, page, ct), total);
        }
        // shortcut: the order comes from our database (attribute values), so every matching task's ids are read and ordered in
        // memory; fine for thousands of tasks per list, beyond that keep a copy of the values next to Elsa's tasks.
        var keys = (await records.Select(x => new { x.Id, x.WorkflowInstanceId }).ToListAsync(ct)).Select(x => (x.Id, (string?)x.WorkflowInstanceId)).ToList();
        var ids = (await reorder(keys, ct)).Skip(Paging.Skip(pageNo, pageSize)).Take(pageSize).ToList();
        var rows = await db.UserTasks.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        return (await LoadAggregates(db, ids.Select(id => rows[id]).ToList(), ct), keys.Count); // LoadAggregates keeps this order
    }

    /// <summary>The workflow instance ids of the tasks Elsa's query (with <paramref name="filter"/>) finds.</summary>
    public async Task<IReadOnlyList<string>> InstanceIdsAsync(UserTaskQuery query, TaskFilter filter, CancellationToken ct)
    {
        await using var db = await CreateDbContextAsync(ct);
        return await filter.Apply(BuildQuery(db, query), db).Where(x => x.WorkflowInstanceId != null)
            .Select(x => x.WorkflowInstanceId!).Distinct().ToListAsync(ct);
    }

    /// <summary>How many tasks Elsa's query (with <paramref name="filter"/>) finds per workflow definition.</summary>
    public async Task<IReadOnlyDictionary<string, int>> CountByDefinitionAsync(UserTaskQuery query, TaskFilter filter, CancellationToken ct)
    {
        await using var db = await CreateDbContextAsync(ct);
        var records = filter.Apply(BuildQuery(db, query), db);
        return await records.GroupBy(x => x.WorkflowDefinitionId ?? "").Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
    }

    // Elsa's own task database (the same one its repository uses).
    private Task<UserTasksElsaDbContext> CreateDbContextAsync(CancellationToken ct) =>
        services.GetRequiredService<Store<UserTasksElsaDbContext, UserTaskRecord>>().CreateDbContextAsync(ct);

    private static T Bind<T>(string name) where T : Delegate
    {
        var parameters = typeof(T).GetMethod("Invoke")!.GetParameters().Select(p => p.ParameterType).ToArray();
        var method = typeof(EFCoreUserTaskRepository).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static, null, parameters, null)
            ?? throw new InvalidOperationException(
                $"Elsa's EFCoreUserTaskRepository.{name} is missing or changed (written against Elsa 3.10.3). The task list filters and dashboard counts call it: update ElsaTaskQuery for this Elsa version.");
        return (T)method.CreateDelegate(typeof(T));
    }
}
