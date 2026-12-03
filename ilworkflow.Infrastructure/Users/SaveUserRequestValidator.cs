using IlWorkflow.Contracts.Users;
using Elsa.Authorization;
using Elsa.Identity.Contracts;
using Elsa.Identity.Models;
using FluentValidation;

namespace IlWorkflow.Infrastructure.Users;

/// <summary>
/// Checks a user save before anything is written. Every problem is reported together (400 validation_failed).
/// Safety rules, so a configurator can never become an overall supervisor: nobody can change their own roles, no role
/// that makes someone an overall supervisor can be given here, and an existing overall supervisor (admin) cannot be
/// edited or deleted here (otherwise a new password would let anyone sign in as them).
/// Create with the caller's id: <c>new SaveUserRequestValidator(users, roles, groups, callerId)</c>.
/// </summary>
public sealed class SaveUserRequestValidator : AbstractValidator<SaveUserRequest>
{
    private readonly IUserStore _users;
    private readonly IRoleStore _roles;
    private readonly IMemberGroups _groups;

    public SaveUserRequestValidator(IUserStore users, IRoleStore roles, IMemberGroups groups, string? callerId)
    {
        (_users, _roles, _groups) = (users, roles, groups);
        var isNew = (SaveUserRequest x) => string.IsNullOrWhiteSpace(x.Id);

        RuleFor(x => x).CustomAsync(CheckUserExistsAsync).When(x => !isNew(x));
        RuleFor(x => x.Groups).Null().When(x => !isNew(x))
            .WithMessage("groups can only be given when creating a user; change membership with POST /api/v1/groups.");
        RuleFor(x => x).CustomAsync(CheckGroupsExistAsync).When(isNew);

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
        var user = await _users.FindAsync(new UserFilter { Id = request.Id }, ct);
        if (user is null)
            context.AddFailure($"User '{request.Id}' does not exist.");
        else
            foreach (var roleId in user.Roles)
                if (await IsOverallSupervisorRoleAsync(roleId, ct))
                {
                    context.AddFailure($"User '{request.Id}' is an overall supervisor and cannot be changed through this API.");
                    break;
                }
    }

    private async Task CheckGroupsExistAsync(SaveUserRequest request, ValidationContext<SaveUserRequest> context, CancellationToken ct)
    {
        foreach (var id in await _groups.UnknownAsync((request.Groups ?? []).Distinct(), ct))
            context.AddFailure($"Group '{id}' does not exist.");
    }

    private async Task CheckNameIsFreeAsync(SaveUserRequest request, ValidationContext<SaveUserRequest> context, CancellationToken ct)
    {
        var existing = await _users.FindAsync(new UserFilter { Name = request.Name!.Trim() }, ct);
        if (existing is not null && existing.Id != request.Id)
            context.AddFailure($"A user named '{request.Name!.Trim()}' already exists.");
    }

    // Each role must exist, and none may grant overall supervision.
    private async Task CheckRolesAsync(SaveUserRequest request, ValidationContext<SaveUserRequest> context, CancellationToken ct)
    {
        foreach (var roleId in (request.Roles ?? []).Distinct())
        {
            if (await _roles.FindAsync(new RoleFilter { Id = roleId }, ct) is null)
                context.AddFailure($"Role '{roleId}' does not exist.");
            else if (await IsOverallSupervisorRoleAsync(roleId, ct))
                context.AddFailure($"Role '{roleId}' makes a user an overall supervisor and cannot be given here.");
        }
    }

    // The admin roles, or any role whose permissions include user-tasks:supervise (wildcards such as "*" count).
    private async Task<bool> IsOverallSupervisorRoleAsync(string roleId, CancellationToken ct)
    {
        if (roleId is "admin" or "Administrator") return true;
        var role = await _roles.FindAsync(new RoleFilter { Id = roleId }, ct);
        var supervise = new Permission("user-tasks", "supervise");
        return role?.Permissions.Any(p => Permission.TryParse(p, out var grant) && PermissionMatcher.Satisfies(grant, supervise)) == true;
    }
}
