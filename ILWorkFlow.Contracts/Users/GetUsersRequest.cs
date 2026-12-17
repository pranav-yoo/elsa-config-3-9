namespace ILWorkFlow.Contracts.Users;

/// <summary>Body of POST /api/v1/users/get. id: one user; role: a role id from POST /api/v1/roles/get; search: name, email
/// or emp_id containing this text (any case); include_groups: also each user's groups. Empty: the first page of every user, by name.</summary>
public sealed record GetUsersRequest(string? Id = null, string? Role = null, string? Search = null, bool IncludeGroups = false, int PageNo = 1,
    int PageSize = ILWorkFlow.Contracts.SharedContracts.Paging.DefaultSize);
