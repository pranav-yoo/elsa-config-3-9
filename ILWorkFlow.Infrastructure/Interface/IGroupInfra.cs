namespace ILWorkFlow.Infrastructure.Interface;

/// <summary>Member group rows (our tables) and the user names shown with their members.</summary>
public interface IGroupInfra
{
    string NewId();
    Task<bool> ExistsAsync(string tenantId, string id, CancellationToken ct);
    Task<bool> NameTakenAsync(string tenantId, string name, string? exceptId, CancellationToken ct);
    Task<List<string>> MemberIdsAsync(string groupId, CancellationToken ct);
    Task<bool> UserExistsAsync(string userId, CancellationToken ct);
    /// <summary>A group with its members, tracked so changes are saved by <see cref="SaveChangesAsync"/>.</summary>
    Task<MemberGroup> GetWithUsersAsync(string id, CancellationToken ct);
    void Add(MemberGroup group);
    Task<List<MemberGroup>> ListAsync(string tenantId, string? id, string? search, CancellationToken ct);
    /// <summary>The user's display name, or null when the user no longer exists.</summary>
    Task<string?> UserNameAsync(string userId, CancellationToken ct);
    /// <summary>The workflow versions that still use the group ("definition_id v3"): each workflow's latest published
    /// version, and any older one with an open or draft ticket. Empty when the group may be deleted.</summary>
    Task<List<string>> UsedByAsync(string tenantId, string groupId, CancellationToken ct);
    Task SaveChangesAsync(CancellationToken ct);
}
