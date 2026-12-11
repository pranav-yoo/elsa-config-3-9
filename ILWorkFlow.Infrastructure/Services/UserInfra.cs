using Elsa.Identity.Contracts;
using Elsa.Identity.Entities;
using Elsa.Identity.Models;
using Elsa.Workflows;
using ILWorkFlow.Contracts.Users;
using ILWorkFlow.Infrastructure.Groups;

namespace ILWorkFlow.Infrastructure.Services;

public sealed class UserInfra(IUserStore users, ISecretHasher hasher, IIdentityGenerator ids, MemberGroups groups) : IUserInfra
{
    public string NewId() => ids.GenerateId();
    public Task<User?> FindAsync(string id, CancellationToken ct) => users.FindAsync(new UserFilter { Id = id }, ct);
    public Task<User?> FindByNameAsync(string name, CancellationToken ct) => users.FindAsync(new UserFilter { Name = name }, ct);
    public Task<IEnumerable<User>> ListAsync(CancellationToken ct) => users.FindManyAsync(new UserFilter(), ct);

    public Task SaveAsync(User user, string? password, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(password))
        {
            var hashed = hasher.HashSecret(password);
            (user.HashedPassword, user.HashedPasswordSalt) = (hashed.EncodeSecret(), hashed.EncodeSalt());
        }
        return users.SaveAsync(user, ct);
    }

    public async Task DeleteAsync(string id, CancellationToken ct)
    {
        await users.DeleteAsync(new UserFilter { Id = id }, ct);
        await groups.RemoveUserAsync(id, ct);
    }

    public Task<string[]> UnknownGroupsAsync(IEnumerable<string> groupIds, CancellationToken ct) => groups.UnknownAsync(groupIds, ct);
    public Task AddToGroupsAsync(string userId, IEnumerable<string> groupIds, CancellationToken ct) => groups.AddUserAsync(userId, groupIds, ct);
    public Task<Dictionary<string, UserGroup[]>> GroupsOfAsync(string[] userIds, CancellationToken ct) => groups.GroupsOfAsync(userIds, ct);
}
