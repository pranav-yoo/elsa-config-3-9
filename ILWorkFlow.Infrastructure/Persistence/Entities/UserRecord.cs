namespace ILWorkFlow.Infrastructure.Persistence.Entities;

/// <summary>Database row (il_workflow.users): our details for one Elsa user. Elsa keeps the login (name = email, password, role).</summary>
public sealed class UserRecord
{
    /// <summary>The Elsa user id.</summary>
    public string UserId { get; set; } = "";
    public string TenantId { get; set; } = "";
    /// <summary>Set on create, never changed.</summary>
    public string EmpId { get; set; } = "";
    /// <summary>Display name; not unique.</summary>
    public string Name { get; set; } = "";
    /// <summary>Lowercase; also the Elsa user name (the login).</summary>
    public string Email { get; set; } = "";
    /// <summary>Optional: an optional leading + and 7 to 15 digits; not unique.</summary>
    public string? MobileNo { get; set; }
    /// <summary>A copy of the Elsa role for lists and reports; Elsa's role decides permissions.</summary>
    public string? RoleId { get; set; }
    /// <summary>The Elsa user is gone; the row stays so history keeps the name.</summary>
    public bool IsDeleted { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}
