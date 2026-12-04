using Elsa.Authorization;
using Elsa.Identity.Contracts;
using Elsa.Identity.Models;
using FluentValidation;
using IlWorkflow.Contracts.Roles;

namespace IlWorkflow.Infrastructure.Roles;

/// <summary>
/// Checks a role save before anything is written. Every problem is reported together (400 validation_failed).
/// Safety rules, so nobody raises their own rights through a role: permissions that grant user-tasks:supervise cannot be
/// given, a role that already grants it cannot be edited here, and nobody can edit a role they hold themselves.
/// </summary>
public sealed class SaveRoleRequestValidator : AbstractValidator<SaveRoleRequest>
{
    private readonly IRoleStore _roles;
    private readonly IReadOnlyCollection<string> _callerRoles;

    public SaveRoleRequestValidator(IRoleStore roles, IReadOnlyCollection<string> callerRoles)
    {
        (_roles, _callerRoles) = (roles, callerRoles);

        RuleFor(x => x).CustomAsync(CheckRoleCanBeEditedAsync).When(x => !string.IsNullOrWhiteSpace(x.Id));
        RuleFor(x => x.Name).NotEmpty().WithMessage("name is required.").MaximumLength(200).WithMessage("name can have at most 200 characters.");
        RuleFor(x => x).CustomAsync(CheckNameIsFreeAsync).When(x => !string.IsNullOrWhiteSpace(x.Name));
        RuleFor(x => x).Custom(CheckPermissions);
    }

    private async Task CheckRoleCanBeEditedAsync(SaveRoleRequest request, ValidationContext<SaveRoleRequest> context, CancellationToken ct)
    {
        var role = await _roles.FindAsync(new RoleFilter { Id = request.Id }, ct);
        if (role is null)
            context.AddFailure($"Role '{request.Id}' does not exist.");
        else if (PermissionChecks.IsSupervisorRole(role.Id, role.Permissions))
            context.AddFailure($"Role '{request.Id}' makes its users overall supervisors and cannot be changed here.");
        else if (_callerRoles.Contains(role.Id))
            context.AddFailure($"You hold role '{request.Id}' and cannot change it yourself.");
    }

    private async Task CheckNameIsFreeAsync(SaveRoleRequest request, ValidationContext<SaveRoleRequest> context, CancellationToken ct)
    {
        var name = request.Name!.Trim();
        var existing = await _roles.FindAsync(new RoleFilter { Name = name }, ct);
        if (existing is not null && existing.Id != request.Id)
            context.AddFailure($"A role named '{name}' already exists.");
    }

    private static void CheckPermissions(SaveRoleRequest request, ValidationContext<SaveRoleRequest> context)
    {
        foreach (var permission in (request.Permissions ?? []).Distinct())
            if (!Permission.TryParse(permission, out _))
                context.AddFailure($"Permission '{permission}' is not valid; write it as resource:verb, for example user-tasks:view.");
            else if (PermissionChecks.GrantsSupervision(permission))
                context.AddFailure($"Permission '{permission}' makes users overall supervisors and cannot be given here.");
    }
}
