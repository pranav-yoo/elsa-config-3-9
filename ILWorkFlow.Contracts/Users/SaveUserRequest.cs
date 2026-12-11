namespace ILWorkFlow.Contracts.Users;

/// <summary>
/// One request to create, edit or delete an Elsa user. Without <paramref name="Id"/> a new user is created;
/// with it, that user is updated.
/// </summary>
/// <param name="Password">Required for a new user; on an update it changes the password only when given.</param>
/// <param name="Role">The user's one Elsa role id (a user has exactly one role). Required for a new user; on an update omit it to keep the role.</param>
/// <param name="Deleted">True deletes the user and removes them from every group (only <paramref name="Id"/> is needed then).</param>
/// <param name="Groups">New users only: the member group ids to add them to. Omit (or empty) for a user in no group.</param>
public sealed record SaveUserRequest(
    string? Id,
    string? Name,
    string? Password = null,
    string? Role = null,
    bool Deleted = false,
    string[]? Groups = null);
