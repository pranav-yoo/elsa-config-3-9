namespace ILWorkFlow.Contracts.Users;

/// <summary>
/// One request to create, edit or delete a user. Without <paramref name="Id"/> a new user is created; with it, that user is updated.
/// </summary>
/// <param name="EmpId">Required for a new user and never changed afterwards; on an update omit it (or send the same value).
/// A user saved before employee details existed has none yet: their first update must give it.</param>
/// <param name="Name">The display name (not unique).</param>
/// <param name="Email">The login: stored lowercase as the Elsa user name. Required for a new user; on an update omit it to keep it.</param>
/// <param name="MobileNo">Optional: a leading + (optional) and 7 to 15 digits. On an update omit it to keep it, or send "" to clear it.</param>
/// <param name="Password">Required for a new user; on an update it changes the password only when given.</param>
/// <param name="Role">The user's one Elsa role id (a user has exactly one role). Required for a new user; on an update omit it to keep the role.</param>
/// <param name="Deleted">True deletes the user and removes them from every group (only <paramref name="Id"/> is needed then).</param>
/// <param name="Groups">New users only: the member group ids to add them to. Omit (or empty) for a user in no group.</param>
public sealed record SaveUserRequest(
    string? Id,
    string? EmpId,
    string? Name,
    string? Email = null,
    string? Password = null,
    string? Role = null,
    bool Deleted = false,
    string[]? Groups = null,
    string? MobileNo = null);
