using Elsa.Identity.Contracts;
using Elsa.Identity.Entities;
using Elsa.Identity.Models;
using Elsa.Workflows;
using ILWorkFlow.Contracts.Users;
using ILWorkFlow.Infrastructure.Groups;
using ILWorkFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ILWorkFlow.Infrastructure.Services;

public sealed class UserInfra(IUserStore users, ISecretHasher hasher, IIdentityGenerator ids, MemberGroups groups, WorkFlowDbContext db) : IUserInfra
{
    public string NewId() => ids.GenerateId();
    public Task<User?> FindAsync(string id, CancellationToken ct) => users.FindAsync(new UserFilter { Id = id }, ct);
    public Task<User?> FindByNameAsync(string name, CancellationToken ct) => users.FindAsync(new UserFilter { Name = name }, ct);
    public Task<IEnumerable<User>> ListAsync(CancellationToken ct) => users.FindManyAsync(new UserFilter(), ct);

    public Task<Dictionary<string, UserRecord>> DetailsAsync(IReadOnlyCollection<string> userIds, CancellationToken ct) =>
        db.Users.Where(x => userIds.Contains(x.UserId)).ToDictionaryAsync(x => x.UserId, ct);

    public Task<bool> EmpIdTakenAsync(string tenantId, string empId, string? exceptUserId, CancellationToken ct) =>
        db.Users.AnyAsync(x => x.TenantId == tenantId && x.EmpId == empId && !x.IsDeleted && x.UserId != exceptUserId, ct);

    public async Task SaveAsync(User user, string? password, UserRecord details, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(password))
        {
            var hashed = hasher.HashSecret(password);
            (user.HashedPassword, user.HashedPasswordSalt) = (hashed.EncodeSecret(), hashed.EncodeSalt());
        }
        if (db.Entry(details).State == EntityState.Detached) db.Users.Add(details);

        // Elsa has its own DbContext and connection, so the two cannot share a transaction. Our row goes first (its unique
        // indexes fire here) and commits only after Elsa saved; a crash in between leaves an Elsa user without a row,
        // which reads like a user saved before employee details existed (or, on an email change, a row that still shows the
        // old email while Elsa has the new login); the next save of that user puts them back in step.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.SaveChangesAsync(ct);
        await users.SaveAsync(user, ct);
        await transaction.CommitAsync(ct);
    }

    public async Task DeleteAsync(string id, string? deletedBy, CancellationToken ct)
    {
        // Our side commits first: if Elsa's delete then fails, the login still exists, so the same delete can simply be retried.
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await db.Users.Where(x => x.UserId == id).ExecuteUpdateAsync(set => set
                .SetProperty(x => x.IsDeleted, true).SetProperty(x => x.UpdatedAt, DateTimeOffset.UtcNow).SetProperty(x => x.UpdatedBy, deletedBy), ct);
            await groups.RemoveUserAsync(id, ct);
            await transaction.CommitAsync(ct);
        }
        await users.DeleteAsync(new UserFilter { Id = id }, ct);
    }

    public Task<string[]> UnknownGroupsAsync(IEnumerable<string> groupIds, CancellationToken ct) => groups.UnknownAsync(groupIds, ct);
    public Task AddToGroupsAsync(string userId, IEnumerable<string> groupIds, CancellationToken ct) => groups.AddUserAsync(userId, groupIds, ct);
    public Task<Dictionary<string, UserGroup[]>> GroupsOfAsync(string[] userIds, CancellationToken ct) => groups.GroupsOfAsync(userIds, ct);
}
