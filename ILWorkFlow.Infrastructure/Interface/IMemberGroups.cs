namespace ILWorkFlow.Infrastructure.Interface;

/// <summary>Our member groups (Infrastructure reads the group tables). Deleted groups count as unknown and empty.</summary>
public interface IMemberGroups
{
    /// <summary>The users in these groups together: no duplicates, sorted by user id.</summary>
    Task<string[]> MembersAsync(IEnumerable<string> groupIds, CancellationToken ct);

    /// <summary>The ids that are not an existing (non-deleted) group.</summary>
    Task<string[]> UnknownAsync(IEnumerable<string> groupIds, CancellationToken ct);
}
