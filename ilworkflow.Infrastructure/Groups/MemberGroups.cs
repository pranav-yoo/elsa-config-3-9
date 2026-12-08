using IlWorkflow.Contracts.Users;
using IlWorkflow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IlWorkflow.Infrastructure.Groups;

/// <summary>
/// Who is in which member group: read by the assignment rules, the configuration validator, the groups claim and the user API,
/// and written when a user is created into groups or deleted. Deleted groups never appear (the query filter in
/// ApplicationDbContext). Creating, renaming and editing a group's own member list is GroupService.
/// </summary>
// shortcut: looks groups up by id in every tenant (ids are random, so they cannot clash); filter by tenant once tenants share a database.
public sealed class MemberGroups(ApplicationDbContext db) : IMemberGroups
{
    public async Task<string[]> MembersAsync(IEnumerable<string> groupIds, CancellationToken ct)
    {
        var ids = groupIds.ToArray();
        var users = await db.MemberGroupUsers.Where(member => ids.Contains(member.GroupId)).Select(member => member.UserId).ToListAsync(ct);
        // Sorted here, not in SQL, so the order is the same as in C# (the database may sort text differently).
        return users.Distinct().Order(StringComparer.Ordinal).ToArray();
    }

    public async Task<string[]> UnknownAsync(IEnumerable<string> groupIds, CancellationToken ct)
    {
        var ids = groupIds.Distinct().ToArray();
        var existing = await db.MemberGroups.Where(group => ids.Contains(group.Id)).Select(group => group.Id).ToListAsync(ct);
        return ids.Except(existing).ToArray();
    }

    /// <summary>The groups of each of these users, by name, in ONE query (the user_id index), never one per user.</summary>
    public async Task<Dictionary<string, UserGroup[]>> GroupsOfAsync(string[] userIds, CancellationToken ct)
    {
        var rows = await db.MemberGroupUsers.AsNoTracking()
            .Where(member => userIds.Contains(member.UserId))
            .Select(member => new { member.UserId, member.Group.Id, member.Group.Name })
            .ToListAsync(ct);
        return rows.GroupBy(row => row.UserId)
            .ToDictionary(user => user.Key, user => user.OrderBy(row => row.Name).Select(row => new UserGroup(row.Id, row.Name)).ToArray());
    }

    /// <summary>Puts a user in these groups (the caller has checked they exist). Adding a membership twice is not allowed here.</summary>
    public async Task AddUserAsync(string userId, IEnumerable<string> groupIds, CancellationToken ct)
    {
        foreach (var groupId in groupIds.Distinct())
            db.MemberGroupUsers.Add(new MemberGroupUser { GroupId = groupId, UserId = userId });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Removes a deleted user from every group, deleted groups included, so no stale membership is left.</summary>
    public Task RemoveUserAsync(string userId, CancellationToken ct) =>
        db.MemberGroupUsers.IgnoreQueryFilters().Where(member => member.UserId == userId).ExecuteDeleteAsync(ct);
}
