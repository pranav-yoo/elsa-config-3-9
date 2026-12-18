namespace ILWorkFlow.Infrastructure.Groups;

/// <summary>
/// The claim type holding one member group id of the signed-in user (added by ElsaUserPrincipal on every request).
/// Elsa User Tasks reads this claim type by default (UserTasksOptions.GroupClaimTypes) and uses it to decide who may
/// claim a task given to a group. We read it too, for observer and supervisor rights.
/// </summary>
public static class GroupClaims
{
    public const string Type = "groups";
}
