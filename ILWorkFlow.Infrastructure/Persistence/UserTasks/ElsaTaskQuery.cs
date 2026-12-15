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
    DateTimeOffset? CreatedTo = null)
{
    public IQueryable<UserTaskRecord> Apply(IQueryable<UserTaskRecord> tasks)
    {
        if (ElsaInstanceIds is { } ids) tasks = tasks.Where(x => ids.Contains(x.WorkflowInstanceId));
        if (DefinitionIds is { } definitions) tasks = tasks.Where(x => definitions.Contains(x.WorkflowDefinitionId));
        if (CreatedFrom is { } from) tasks = tasks.Where(x => x.CreatedAt >= from);
        if (CreatedTo is { } to) tasks = tasks.Where(x => x.CreatedAt <= to);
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
    private static readonly Func<IQueryable<UserTaskRecord>, UserTaskQuery, IQueryable<UserTaskRecord>> ApplyCursor = Bind<Func<IQueryable<UserTaskRecord>, UserTaskQuery, IQueryable<UserTaskRecord>>>("ApplyCursor");
    private static readonly Func<UserTaskRecord, string, string> CreateCursor = Bind<Func<UserTaskRecord, string, string>>("CreateCursor");
    private static readonly Func<UserTasksElsaDbContext, IReadOnlyCollection<UserTaskRecord>, CancellationToken, Task<List<UserTask>>> LoadAggregates =
        Bind<Func<UserTasksElsaDbContext, IReadOnlyCollection<UserTaskRecord>, CancellationToken, Task<List<UserTask>>>>("LoadAggregatesAsync");

    /// <summary>Call at startup: throws if any of Elsa's private methods is missing or changed.</summary>
    public static void EnsureBound() => _ = BuildQuery;

    /// <summary>A page exactly as Elsa's repository returns it, with <paramref name="filter"/> applied first. Null when tasks are
    /// not stored with EF Core (Swagger preview): the caller then uses Elsa's plain query.</summary>
    public async Task<UserTaskQueryResult?> PageAsync(UserTaskQuery query, TaskFilter filter, CancellationToken ct)
    {
        if (services.GetService<Store<UserTasksElsaDbContext, UserTaskRecord>>() is not { } store) return null;
        await using var db = await store.CreateDbContextAsync(ct);
        var records = filter.Apply(BuildQuery(db, query));
        int? total = query.IncludeTotalCount ? await records.CountAsync(ct) : null;
        var limit = Math.Clamp(query.Limit <= 0 ? 50 : query.Limit, 1, 200); // as Elsa's repository
        var rows = await ApplyCursor(ApplyOrdering(records, query), query).Take(limit + 1).ToListAsync(ct);
        var page = rows.Take(limit).ToList();
        return new(await LoadAggregates(db, page, ct), rows.Count > limit ? CreateCursor(page[^1], query.Sort) : null, total);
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
