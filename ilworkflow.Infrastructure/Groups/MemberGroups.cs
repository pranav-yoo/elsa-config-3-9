using IlWorkflow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IlWorkflow.Infrastructure.Groups;

/// <summary>Reads the group tables for the assignment rules and the configuration validator.</summary>
// shortcut: looks groups up by id in every tenant (ids are random, so they cannot clash); filter by tenant once tenants share a database.
public sealed class MemberGroups(ApplicationDbContext db) : IMemberGroups
{
    public async Task<string[]> MembersAsync(IEnumerable<string> groupIds, CancellationToken ct)
    {
        var ids = groupIds.ToArray();
        var users = await db.MemberGroupUsers
            .Where(member => ids.Contains(member.GroupId) && db.MemberGroups.Any(group => group.Id == member.GroupId && !group.IsDeleted))
            .Select(member => member.UserId)
            .ToListAsync(ct);
        // Sorted here, not in SQL, so the order is the same as in C# (the database may sort text differently).
        return users.Distinct().Order(StringComparer.Ordinal).ToArray();
    }

    public async Task<string[]> UnknownAsync(IEnumerable<string> groupIds, CancellationToken ct)
    {
        var ids = groupIds.ToArray();
        var existing = await db.MemberGroups.Where(group => ids.Contains(group.Id) && !group.IsDeleted).Select(group => group.Id).ToListAsync(ct);
        return ids.Except(existing).ToArray();
    }
}
