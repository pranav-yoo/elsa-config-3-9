using System.Reflection;
using Elsa.Persistence.EFCore;
using Elsa.UserTasks.Models;
using Elsa.UserTasks.Persistence.EFCore;
using Elsa.UserTasks.Persistence.EFCore.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ILWorkFlow.Infrastructure.Persistence.UserTasks;

/// <summary>What it takes to choose which of an instance's tasks to show. At: when it was completed, or created while open.</summary>
public sealed record TaskKey(string Id, string InstanceId, UserTaskStatus Status, string? AssigneeId, DateTimeOffset At);

/// <summary>The few columns of an open task our own steps need; loading Elsa's whole task takes seven queries.</summary>
public sealed record OpenTask(string Id, string TaskType, UserTaskStatus Status, string? AssigneeId, int Revision, string BookmarkId);

/// <summary>Our extra task conditions, added to Elsa's own task query.</summary>
public sealed record TaskFilter(
    IReadOnlyCollection<string>? ElsaInstanceIds = null,
    ParticipantReference? CompletedBy = null)
{
    public IQueryable<UserTaskRecord> Apply(IQueryable<UserTaskRecord> tasks, UserTasksElsaDbContext db)
    {
        if (ElsaInstanceIds is { } ids) tasks = tasks.Where(x => ids.Contains(x.WorkflowInstanceId));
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
/// Elsa's own task query with our <see cref="TaskFilter"/> added. Elsa (3.10.3) builds the query and loads the tasks
/// with its repository's private methods, bound here once by reflection; nothing of ours writes SQL against its tables.
/// Elsa's public query filters only one instance or one stage, which is why this exists. After an Elsa upgrade the
/// startup check (<see cref="EnsureBound"/>) fails loudly if those methods moved.
/// </summary>
public sealed class ElsaTaskQuery(IServiceProvider services)
{
    private static readonly Func<UserTasksElsaDbContext, UserTaskQuery, IQueryable<UserTaskRecord>> BuildQuery = Bind<Func<UserTasksElsaDbContext, UserTaskQuery, IQueryable<UserTaskRecord>>>("BuildQuery");
    private static readonly Func<UserTasksElsaDbContext, IReadOnlyCollection<UserTaskRecord>, CancellationToken, Task<List<UserTask>>> LoadAggregates =
        Bind<Func<UserTasksElsaDbContext, IReadOnlyCollection<UserTaskRecord>, CancellationToken, Task<List<UserTask>>>>("LoadAggregatesAsync");

    /// <summary>Call at startup: throws if any of Elsa's private methods is missing or changed.</summary>
    public static void EnsureBound() => _ = BuildQuery;

    /// <summary>The tasks <paramref name="choose"/> picks (by id) from those Elsa's query (with <paramref name="filter"/>) finds; only the
    /// picked ones are loaded in full.</summary>
    public async Task<List<UserTask>> PickAsync(UserTaskQuery query, TaskFilter filter, Func<IReadOnlyList<TaskKey>, IEnumerable<string>> choose, CancellationToken ct)
    {
        await using var db = await CreateDbContextAsync(ct);
        var keys = await Tasks(db, query, filter)
            .Select(x => new TaskKey(x.Id, x.WorkflowInstanceId!, x.Status, x.AssigneeId, x.CompletedAt ?? x.CreatedAt)).ToListAsync(ct);
        var ids = choose(keys).ToList();
        return await LoadAggregates(db, await db.UserTasks.AsNoTracking().Where(x => ids.Contains(x.Id)).ToListAsync(ct), ct);
    }

    /// <summary>The workflow instance ids of the tasks Elsa's query (with <paramref name="filter"/>) finds.</summary>
    public async Task<IReadOnlyList<string>> InstanceIdsAsync(UserTaskQuery query, TaskFilter filter, CancellationToken ct)
    {
        await using var db = await CreateDbContextAsync(ct);
        return await Tasks(db, query, filter).Select(x => x.WorkflowInstanceId!).Distinct().ToListAsync(ct);
    }

    /// <summary>The tasks Elsa's query finds, oldest first, without their history and candidates.</summary>
    public async Task<IReadOnlyList<OpenTask>> OpenTasksAsync(UserTaskQuery query, CancellationToken ct)
    {
        await using var db = await CreateDbContextAsync(ct);
        return await BuildQuery(db, query).OrderBy(x => x.CreatedAt).ThenBy(x => x.Id)
            .Select(x => new OpenTask(x.Id, x.TaskType ?? "", x.Status, x.AssigneeId, x.Revision, x.BookmarkId ?? "")).ToListAsync(ct);
    }

    public async Task<bool> AnyAsync(UserTaskQuery query, CancellationToken ct)
    {
        await using var db = await CreateDbContextAsync(ct);
        return await BuildQuery(db, query).AnyAsync(ct);
    }

    public async Task<int> CountAsync(UserTaskQuery query, CancellationToken ct)
    {
        await using var db = await CreateDbContextAsync(ct);
        return await BuildQuery(db, query).CountAsync(ct);
    }

    /// <summary>How many of the tasks Elsa's query finds each of these users holds; a user with none is left out.</summary>
    public async Task<IReadOnlyDictionary<string, int>> CountByAssigneeAsync(UserTaskQuery query, IReadOnlyCollection<string> userIds, CancellationToken ct)
    {
        await using var db = await CreateDbContextAsync(ct);
        return await BuildQuery(db, query).Where(x => x.AssigneeType == nameof(UserTaskParticipantType.User) && userIds.Contains(x.AssigneeId))
            .GroupBy(x => x.AssigneeId!).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
    }

    /// <summary>The materialization keys (tenant/instance/activity) of the tasks Elsa's query finds.</summary>
    public async Task<IReadOnlySet<string>> MaterializationKeysAsync(UserTaskQuery query, CancellationToken ct)
    {
        await using var db = await CreateDbContextAsync(ct);
        return await BuildQuery(db, query).Select(x => x.MaterializationKey).ToHashSetAsync(ct);
    }

    /// <summary>The same with each instance's workflow definition id.</summary>
    public async Task<IReadOnlyList<(string Definition, string InstanceId)>> InstancesAsync(UserTaskQuery query, CancellationToken ct)
    {
        await using var db = await CreateDbContextAsync(ct);
        var rows = await Tasks(db, query, new TaskFilter()).Select(x => new { x.WorkflowDefinitionId, x.WorkflowInstanceId }).Distinct().ToListAsync(ct);
        return rows.Select(x => (x.WorkflowDefinitionId ?? "", x.WorkflowInstanceId!)).ToList();
    }

    private static IQueryable<UserTaskRecord> Tasks(UserTasksElsaDbContext db, UserTaskQuery query, TaskFilter filter) =>
        filter.Apply(BuildQuery(db, query), db).Where(x => x.WorkflowInstanceId != null);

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
