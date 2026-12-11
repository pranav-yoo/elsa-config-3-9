using Elsa.Identity.Entities;
using ILWorkFlow.Contracts.Users;

namespace ILWorkFlow.Infrastructure.Interface;

/// <summary>Elsa Identity users and their member group memberships (our tables).</summary>
public interface IUserInfra
{
    string NewId();
    Task<User?> FindAsync(string id, CancellationToken ct);
    Task<User?> FindByNameAsync(string name, CancellationToken ct);
    Task<IEnumerable<User>> ListAsync(CancellationToken ct);
    /// <summary>Stores the user; a non-empty <paramref name="password"/> is hashed first.</summary>
    Task SaveAsync(User user, string? password, CancellationToken ct);
    /// <summary>Removes the user and their group memberships (Elsa users have no "deleted" flag).</summary>
    Task DeleteAsync(string id, CancellationToken ct);
    Task<string[]> UnknownGroupsAsync(IEnumerable<string> groupIds, CancellationToken ct);
    Task AddToGroupsAsync(string userId, IEnumerable<string> groupIds, CancellationToken ct);
    Task<Dictionary<string, UserGroup[]>> GroupsOfAsync(string[] userIds, CancellationToken ct);
}
