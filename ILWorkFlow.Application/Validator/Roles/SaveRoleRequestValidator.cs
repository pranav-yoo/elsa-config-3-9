using Elsa.Authorization;
using FluentValidation;
using ILWorkFlow.Contracts.Roles;

namespace ILWorkFlow.Application.Validator.Roles;

/// <summary>Checks a role save before anything is written: a unique name and valid permissions. Every problem is reported together (400).</summary>
public sealed class SaveRoleRequestValidator : AbstractValidator<SaveRoleRequest>
{
    private readonly IRoleInfra _roles;

    public SaveRoleRequestValidator(IRoleInfra roles)
    {
        _roles = roles;

        RuleFor(x => x).CustomAsync(CheckRoleExistsAsync).When(x => !string.IsNullOrWhiteSpace(x.Id));
        RuleFor(x => x.Name).NotEmpty().WithMessage("name is required.").MaximumLength(200).WithMessage("name can have at most 200 characters.");
        RuleFor(x => x).CustomAsync(CheckNameIsFreeAsync).When(x => !string.IsNullOrWhiteSpace(x.Name));
        RuleFor(x => x).Custom(CheckPermissions);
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
