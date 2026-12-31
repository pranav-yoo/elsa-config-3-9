using Elsa.Authorization;
using FluentValidation;
using ILWorkFlow.Contracts.Roles;

namespace ILWorkFlow.Application.Validator.Roles;

/// <summary>Checks a role save before anything is written: a unique name and valid permissions, or for a delete that no user has the role. Every problem is reported together (400).</summary>
public sealed class SaveRoleRequestValidator : AbstractValidator<SaveRoleRequest>
{
    private readonly IRoleInfra _roles;
    private readonly IUserInfra _users;

    public SaveRoleRequestValidator(IRoleInfra roles, IUserInfra users)
    {
        (_roles, _users) = (roles, users);

        RuleFor(x => x).CustomAsync(CheckRoleExistsAsync).When(x => !string.IsNullOrWhiteSpace(x.Id));
        When(x => x.Deleted, () =>
        {
            RuleFor(x => x.Id).NotEmpty().WithMessage("id is required to delete a role.");
            RuleFor(x => x).CustomAsync(CheckNobodyHasItAsync).When(x => !string.IsNullOrWhiteSpace(x.Id));
        }).Otherwise(() =>
        {
            RuleFor(x => x.Name).NotEmpty().WithMessage("name is required.").MaximumLength(200).WithMessage("name can have at most 200 characters.");
            RuleFor(x => x).CustomAsync(CheckNameIsFreeAsync).When(x => !string.IsNullOrWhiteSpace(x.Name));
            RuleFor(x => x).Custom(CheckPermissions);
        });
    }

    /// <summary>Users keep only the role's id and no foreign key guards it: without the role they would lose every permission.</summary>
    private async Task CheckNobodyHasItAsync(SaveRoleRequest request, ValidationContext<SaveRoleRequest> context, CancellationToken ct)
    {
        var count = (await _users.ListAsync(ct)).Count(user => user.Roles.Contains(request.Id!));
        if (count > 0) context.AddFailure($"{count} user(s) still have this role; give them another role first.");
    }

    private async Task CheckRoleExistsAsync(SaveRoleRequest request, ValidationContext<SaveRoleRequest> context, CancellationToken ct)
    {
        if (await _roles.FindAsync(request.Id!, ct) is null)
            context.AddFailure($"Role '{request.Id}' does not exist.");
    }

    private async Task CheckNameIsFreeAsync(SaveRoleRequest request, ValidationContext<SaveRoleRequest> context, CancellationToken ct)
    {
        var name = request.Name!.Trim();
        var existing = await _roles.FindByNameAsync(name, ct);
        if (existing is not null && existing.Id != request.Id)
            context.AddFailure($"A role named '{name}' already exists.");
    }

    private static void CheckPermissions(SaveRoleRequest request, ValidationContext<SaveRoleRequest> context)
    {
        foreach (var permission in (request.Permissions ?? []).Distinct())
            if (!Permission.TryParse(permission, out _))
                context.AddFailure($"Permission '{permission}' is not valid; write it as resource:verb, for example user-tasks:view.");
    }
}
