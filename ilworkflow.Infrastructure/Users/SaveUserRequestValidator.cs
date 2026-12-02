using IlWorkflow.Contracts.Users;
using Elsa.Authorization;
using Elsa.Identity.Contracts;
using Elsa.Identity.Models;
using FluentValidation;

namespace IlWorkflow.Infrastructure.Users;

/// <summary>
/// Checks a user save before anything is written. Every problem is reported together (400 validation_failed).
/// Two safety rules: nobody can change their own roles, and no role that makes someone an overall supervisor can be given here.
/// Create with the caller's id: <c>new SaveUserRequestValidator(users, roles, callerId)</c>.
/// </summary>
public sealed class SaveUserRequestValidator : AbstractValidator<SaveUserRequest>
{
    private readonly IUserStore _users;
    private readonly IRoleStore _roles;

    public SaveUserRequestValidator(IUserStore users, IRoleStore roles, string? callerId)
    {
        (_users, _roles) = (users, roles);
        var isNew = (SaveUserRequest x) => string.IsNullOrWhiteSpace(x.Id);

        RuleFor(x => x).CustomAsync(CheckUserExistsAsync).When(x => !isNew(x));

        When(x => x.Deleted, () =>
        {
            RuleFor(x => x.Id).NotEmpty().WithMessage("id is required to delete a user.");
            RuleFor(x => x.Id).NotEqual(callerId).WithMessage("You cannot delete yourself.");
        }).Otherwise(() =>
        {
            RuleFor(x => x.Name).NotEmpty().WithMessage("name is required.").MaximumLength(200).WithMessage("name can have at most 200 characters.");
            RuleFor(x => x).CustomAsync(CheckNameIsFreeAsync).When(x => !string.IsNullOrWhiteSpace(x.Name));
            RuleFor(x => x.Password).NotEmpty().When(isNew).WithMessage("password is required for a new user.");
            RuleFor(x => x.Roles).Null().When(x => x.Id == callerId).WithMessage("You cannot change your own roles.");
            RuleFor(x => x).CustomAsync(CheckRolesAsync);
        });
    }

    private async Task CheckUserExistsAsync(SaveUserRequest request, ValidationContext<SaveUserRequest> context, CancellationToken ct)
    {
        if (await _users.FindAsync(new UserFilter { Id = request.Id }, ct) is null)
            context.AddFailure($"User '{request.Id}' does not exist.");
    }

    private async Task CheckNameIsFreeAsync(SaveUserRequest request, ValidationContext<SaveUserRequest> context, CancellationToken ct)
    {
        var existing = await _users.FindAsync(new UserFilter { Name = request.Name!.Trim() }, ct);
        if (existing is not null && existing.Id != request.Id)
            context.AddFailure($"A user named '{request.Name!.Trim()}' already exists.");
    }

    // Each role must exist, and none may grant overall supervision (user-tasks:supervise, or the admin roles).
    private async Task CheckRolesAsync(SaveUserRequest request, ValidationContext<SaveUserRequest> context, CancellationToken ct)
    {
        var supervise = new Permission("user-tasks", "supervise");
        foreach (var roleId in (request.Roles ?? []).Distinct())
        {
            var role = await _roles.FindAsync(new RoleFilter { Id = roleId }, ct);
            if (role is null)
                context.AddFailure($"Role '{roleId}' does not exist.");
            else if (roleId is "admin" or "Administrator" || role.Permissions.Any(p => Permission.TryParse(p, out var grant) && PermissionMatcher.Satisfies(grant, supervise)))
                context.AddFailure($"Role '{roleId}' makes a user an overall supervisor and cannot be given here.");
        }
    }
}
