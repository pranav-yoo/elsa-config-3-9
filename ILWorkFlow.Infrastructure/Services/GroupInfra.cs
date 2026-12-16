using Elsa.Identity.Contracts;
using Elsa.Identity.Models;
using Elsa.Workflows;
using ILWorkFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ILWorkFlow.Infrastructure.Services;

public sealed class GroupInfra(WorkFlowDbContext db, IUserStore users, IIdentityGenerator ids) : IGroupInfra
{
    public string NewId() => ids.GenerateId();

    public Task<bool> ExistsAsync(string tenantId, string id, CancellationToken ct) =>
        db.MemberGroups.AnyAsync(group => group.Id == id && group.TenantId == tenantId, ct);

    public Task<bool> NameTakenAsync(string tenantId, string name, string? exceptId, CancellationToken ct) =>
        db.MemberGroups.AnyAsync(group => group.TenantId == tenantId && group.Name == name && group.Id != exceptId, ct);

    public Task<List<string>> MemberIdsAsync(string groupId, CancellationToken ct) =>
        db.MemberGroupUsers.Where(member => member.GroupId == groupId).Select(member => member.UserId).ToListAsync(ct);

    public async Task<bool> UserExistsAsync(string userId, CancellationToken ct) =>
        await users.FindAsync(new UserFilter { Id = userId }, ct) is not null;

    public Task<MemberGroup> GetWithUsersAsync(string id, CancellationToken ct) =>
        db.MemberGroups.Include(x => x.Users).SingleAsync(x => x.Id == id, ct);

    public void Add(MemberGroup group) => db.MemberGroups.Add(group);

    public Task<List<MemberGroup>> ListAsync(string tenantId, string? id, string? search, CancellationToken ct)
    {
        var text = string.IsNullOrWhiteSpace(search) ? null : search.Trim().ToLower();
        return db.MemberGroups.Include(x => x.Users)
            .Where(x => x.TenantId == tenantId && (id == null || x.Id == id))
            .Where(x => text == null || x.Name.ToLower().Contains(text)) // EF escapes % and _ in the LIKE parameter, so they match as plain text
            .OrderBy(x => x.Name)
            .ToListAsync(ct);
    }

    public async Task<string?> UserNameAsync(string userId, CancellationToken ct) =>
        await db.Users.Where(x => x.UserId == userId && !x.IsDeleted).Select(x => x.Name).FirstOrDefaultAsync(ct)
        ?? (await users.FindAsync(new UserFilter { Id = userId }, ct))?.Name; // a user without employee details: the Elsa name

    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
