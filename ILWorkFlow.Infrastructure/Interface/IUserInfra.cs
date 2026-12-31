using Elsa.Identity.Entities;
using ILWorkFlow.Contracts.Users;

namespace ILWorkFlow.Infrastructure.Interface;

/// <summary>Users: Elsa Identity keeps the login (name = email, password, role); our il_workflow.users row keeps the employee details.</summary>
public interface IUserInfra
{
    string NewId();
    Task<User?> FindAsync(string id, CancellationToken ct);
    Task<User?> FindByNameAsync(string name, CancellationToken ct);
    Task<IEnumerable<User>> ListAsync(CancellationToken ct);
    /// <summary>Our rows for these users, deleted ones included (history still names them). Users without a row are missing.</summary>
    Task<Dictionary<string, UserRecord>> DetailsAsync(IReadOnlyCollection<string> userIds, CancellationToken ct);
    /// <summary>True when a live user other than <paramref name="exceptUserId"/> has this employee id.</summary>
    Task<bool> EmpIdTakenAsync(string tenantId, string empId, string? exceptUserId, CancellationToken ct);
    /// <summary>
    /// Stores our row and then the Elsa user in one transaction on our side: if Elsa refuses, our row is rolled back.
    /// A non-empty <paramref name="password"/> is hashed first. <paramref name="details"/> is a new or tracked row.
    /// </summary>
    Task SaveAsync(User user, string? password, UserRecord details, CancellationToken ct);
    /// <summary>Removes the Elsa user and their group memberships; our row is kept, marked deleted.</summary>
    Task DeleteAsync(string id, string? deletedBy, CancellationToken ct);
    Task<string[]> UnknownGroupsAsync(IEnumerable<string> groupIds, CancellationToken ct);
    Task AddToGroupsAsync(string userId, IEnumerable<string> groupIds, CancellationToken ct);
    Task<Dictionary<string, UserGroup[]>> GroupsOfAsync(string[] userIds, CancellationToken ct);
}
