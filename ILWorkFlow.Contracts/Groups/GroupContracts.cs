namespace ILWorkFlow.Contracts.Groups;

/// <summary>
/// One request to create, edit or delete a member group. Without <paramref name="Id"/> a new group is created;
/// with it, that group is updated. <paramref name="AddUsers"/> and <paramref name="RemoveUsers"/> change its members.
/// </summary>
/// <param name="Deleted">True soft-deletes the group (only <paramref name="Id"/> is needed then).</param>
public sealed record SaveGroupRequest(
    string? Id,
    string? Name,
    string? Description = null,
    string[]? AddUsers = null,
    string[]? RemoveUsers = null,
    bool Deleted = false);

/// <summary>A member group with its users, as POST /api/v1/groups/get returns it.</summary>
public sealed record GroupResponse(string Id, string Name, string? Description, GroupUser[] Users);

/// <summary>An Elsa user in a group.</summary>
public sealed record GroupUser(string Id, string Name);

/// <summary>Body of POST /api/v1/groups/get. id: one group; search: names containing this text (any case). Empty: the first page of every group.</summary>
public sealed record GetGroupsRequest(string? Id = null, string? Search = null, int PageNo = 1,
    int PageSize = ILWorkFlow.Contracts.SharedContracts.Paging.DefaultSize);
