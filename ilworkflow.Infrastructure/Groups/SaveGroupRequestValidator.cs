using Elsa.Identity.Contracts;
using Elsa.Identity.Models;
using FluentValidation;
using IlWorkflow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IlWorkflow.Infrastructure.Groups;

/// <summary>
/// Checks a group save before anything is written. Every problem is reported together (400 validation_failed).
/// Create with the caller's tenant: <c>new SaveGroupRequestValidator(db, users, tenant)</c>.
/// </summary>
public sealed class SaveGroupRequestValidator : AbstractValidator<SaveGroupRequest>
{
    private readonly ApplicationDbContext _db;
    private readonly IUserStore _users;
    private readonly string _tenant;

    public SaveGroupRequestValidator(ApplicationDbContext db, IUserStore users, string tenant)
    {
        (_db, _users, _tenant) = (db, users, tenant);

        RuleFor(x => x).CustomAsync(CheckGroupExistsAsync).When(x => !string.IsNullOrWhiteSpace(x.Id));

        When(x => x.Deleted, () =>
        {
            RuleFor(x => x.Id).NotEmpty().WithMessage("id is required to delete a group.");
            RuleFor(x => x).Must(x => x.AddUsers is not { Length: > 0 } && x.RemoveUsers is not { Length: > 0 })
                .WithMessage("A group that is being deleted takes no add_users or remove_users.");
        }).Otherwise(() =>
        {
            RuleFor(x => x.Name).NotEmpty().WithMessage("name is required.").MaximumLength(200).WithMessage("name can have at most 200 characters.");
            RuleFor(x => x.Description).MaximumLength(2000).WithMessage("description can have at most 2000 characters.");
            RuleFor(x => x).CustomAsync(CheckNameIsFreeAsync).When(x => !string.IsNullOrWhiteSpace(x.Name));
            RuleFor(x => x).Custom(CheckNoUserInBothLists);
            RuleFor(x => x).CustomAsync(CheckAddedUsersExistAsync);
            RuleFor(x => x).CustomAsync(CheckRemovedUsersAreMembersAsync);
        });
    }

    private async Task CheckGroupExistsAsync(SaveGroupRequest request, ValidationContext<SaveGroupRequest> context, CancellationToken ct)
    {
        if (!await _db.MemberGroups.AnyAsync(group => group.Id == request.Id && group.TenantId == _tenant && !group.IsDeleted, ct))
            context.AddFailure($"Group '{request.Id}' does not exist.");
    }

    private async Task CheckNameIsFreeAsync(SaveGroupRequest request, ValidationContext<SaveGroupRequest> context, CancellationToken ct)
    {
        var name = request.Name!.Trim();
        if (await _db.MemberGroups.AnyAsync(group => group.TenantId == _tenant && !group.IsDeleted && group.Name == name && group.Id != request.Id, ct))
            context.AddFailure($"A group named '{name}' already exists.");
    }

    private static void CheckNoUserInBothLists(SaveGroupRequest request, ValidationContext<SaveGroupRequest> context)
    {
        foreach (var user in (request.AddUsers ?? []).Intersect(request.RemoveUsers ?? []))
            context.AddFailure($"User '{user}' is in both add_users and remove_users.");
    }

    private async Task CheckAddedUsersExistAsync(SaveGroupRequest request, ValidationContext<SaveGroupRequest> context, CancellationToken ct)
    {
        foreach (var userId in (request.AddUsers ?? []).Distinct())
            if (string.IsNullOrWhiteSpace(userId) || await _users.FindAsync(new UserFilter { Id = userId }, ct) is null)
                context.AddFailure($"User '{userId}' does not exist.");
    }

    private async Task CheckRemovedUsersAreMembersAsync(SaveGroupRequest request, ValidationContext<SaveGroupRequest> context, CancellationToken ct)
    {
        var removed = (request.RemoveUsers ?? []).Distinct().ToArray();
        if (removed.Length == 0) return;
        var members = await _db.MemberGroupUsers.Where(member => member.GroupId == request.Id).Select(member => member.UserId).ToListAsync(ct);
        foreach (var userId in removed.Except(members))
            context.AddFailure($"User '{userId}' is not in this group.");
    }
}
