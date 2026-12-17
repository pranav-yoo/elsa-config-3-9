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
    DateTimeOffset? CreatedFrom = null,
    DateTimeOffset? CreatedTo = null,
    bool Unowned = false,
    string? ExceptTaskType = null,
    ParticipantReference? CompletedBy = null)
{
    public IQueryable<UserTaskRecord> Apply(IQueryable<UserTaskRecord> tasks, UserTasksElsaDbContext db)
    {
        if (ElsaInstanceIds is { } ids) tasks = tasks.Where(x => ids.Contains(x.WorkflowInstanceId));
        if (DefinitionIds is { } definitions) tasks = tasks.Where(x => definitions.Contains(x.WorkflowDefinitionId));
        if (CreatedFrom is { } from) tasks = tasks.Where(x => x.CreatedAt >= from);
        if (CreatedTo is { } to) tasks = tasks.Where(x => x.CreatedAt <= to);
        if (Unowned) tasks = tasks.Where(x => x.AssigneeId == null);
        if (ExceptTaskType is { } type) tasks = tasks.Where(x => x.TaskType != type);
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

    /// <summary>Page <paramref name="pageNo"/> of Elsa's query (its own order) with <paramref name="filter"/> applied first, and
    /// the total. Null when tasks are not stored with EF Core (Swagger preview): the caller then uses Elsa's plain query.</summary>
    public async Task<(List<UserTask> Items, int Total)?> PageAsync(UserTaskQuery query, TaskFilter filter, int pageNo, int pageSize, CancellationToken ct)
    {
        if (services.GetService<Store<UserTasksElsaDbContext, UserTaskRecord>>() is not { } store) return null;
        await using var db = await store.CreateDbContextAsync(ct);
        var records = filter.Apply(BuildQuery(db, query), db);
        var total = await records.CountAsync(ct);
        var page = await ApplyOrdering(records, query).Skip(Paging.Skip(pageNo, pageSize)).Take(pageSize).ToListAsync(ct);
        return (await LoadAggregates(db, page, ct), total);
    }

    /// <summary>How many tasks Elsa's query (with <paramref name="filter"/>) finds per workflow definition. Empty in Swagger preview.</summary>
    public async Task<IReadOnlyDictionary<string, int>> CountByDefinitionAsync(UserTaskQuery query, TaskFilter filter, CancellationToken ct)
    {
        if (services.GetService<Store<UserTasksElsaDbContext, UserTaskRecord>>() is not { } store) return new Dictionary<string, int>();
        await using var db = await store.CreateDbContextAsync(ct);
        var records = filter.Apply(BuildQuery(db, query), db);
        return await records.GroupBy(x => x.WorkflowDefinitionId ?? "").Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
    }

    private static T Bind<T>(string name) where T : Delegate
    {
        var parameters = typeof(T).GetMethod("Invoke")!.GetParameters().Select(p => p.ParameterType).ToArray();
        var method = typeof(EFCoreUserTaskRepository).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static, null, parameters, null)
            ?? throw new InvalidOperationException(
                $"Elsa's EFCoreUserTaskRepository.{name} is missing or changed (written against Elsa 3.10.3). The task list filters and dashboard counts call it: update ElsaTaskQuery for this Elsa version.");
        return (T)method.CreateDelegate(typeof(T));
    }
}
