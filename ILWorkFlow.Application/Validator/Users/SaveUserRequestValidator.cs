using ILWorkFlow.Contracts.Users;
using FluentValidation;

namespace ILWorkFlow.Application.Validator.Users;

/// <summary>
/// Checks a user save before anything is written. Every problem is reported together (400 validation_failed).
/// A user has exactly one role. The email is the login, so it is unique (any case); so is the employee id.
/// </summary>
public sealed class SaveUserRequestValidator : AbstractValidator<SaveUserRequest>
{
    private readonly IUserInfra _users;
    private readonly IRoleInfra _roles;
    private readonly string _tenant;

    public SaveUserRequestValidator(IUserInfra users, IRoleInfra roles, Caller caller)
    {
        (_users, _roles, _tenant) = (users, roles, caller.Tenant);
        var isNew = (SaveUserRequest x) => string.IsNullOrWhiteSpace(x.Id);

        RuleFor(x => x).CustomAsync(CheckUserExistsAsync).When(x => !isNew(x));
        RuleFor(x => x.Groups).Null().When(x => !isNew(x))
            .WithMessage("groups can only be given when creating a user; change membership with POST /api/v1/groups.");
        RuleFor(x => x).CustomAsync(CheckGroupsExistAsync).When(isNew);

        When(x => x.Deleted, () =>
        {
            RuleFor(x => x.Id).NotEmpty().WithMessage("id is required to delete a user.");
            RuleFor(x => x.Id).NotEqual(caller.Id).WithMessage("You cannot delete yourself.");
        }).Otherwise(() =>
        {
            RuleFor(x => x.Name).NotEmpty().WithMessage("name is required.").MaximumLength(200).WithMessage("name can have at most 200 characters.");
            RuleFor(x => x.EmpId).NotEmpty().When(isNew).WithMessage("emp_id is required for a new user.");
            RuleFor(x => x.EmpId).MaximumLength(50).WithMessage("emp_id can have at most 50 characters.");
            RuleFor(x => x.Email).NotEmpty().When(isNew).WithMessage("email is required for a new user.");
            RuleFor(x => x.Email).MaximumLength(200).WithMessage("email can have at most 200 characters.")
                .EmailAddress().WithMessage("email is not a valid email address.");
            RuleFor(x => x.MobileNo).Matches(@"^\+?[0-9]{7,15}$").When(x => !string.IsNullOrWhiteSpace(x.MobileNo))
                .WithMessage("mobile_no must be digits only (7 to 15), optionally starting with +.");
            RuleFor(x => x).CustomAsync(CheckEmployeeDetailsAsync).When(x => !isNew(x));
            RuleFor(x => x).CustomAsync(CheckEmailIsFreeAsync).When(x => !string.IsNullOrWhiteSpace(x.Email));
            RuleFor(x => x).CustomAsync(CheckEmpIdIsFreeAsync).When(x => !string.IsNullOrWhiteSpace(x.EmpId));
            RuleFor(x => x.Password).NotEmpty().When(isNew).WithMessage("password is required for a new user.");
            RuleFor(x => x.Role).NotEmpty().When(isNew).WithMessage("role is required for a new user (a user has exactly one role).");
            RuleFor(x => x).CustomAsync(CheckRoleExistsAsync).When(x => !string.IsNullOrWhiteSpace(x.Role));
        });
    }

    /// <summary>The email as stored: trimmed and lowercase (it is also the Elsa user name, which Elsa matches exactly).</summary>
    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private async Task CheckUserExistsAsync(SaveUserRequest request, ValidationContext<SaveUserRequest> context, CancellationToken ct)
    {
        if (await _users.FindAsync(request.Id!, ct) is null)
            context.AddFailure($"User '{request.Id}' does not exist.");
    }

    private async Task CheckGroupsExistAsync(SaveUserRequest request, ValidationContext<SaveUserRequest> context, CancellationToken ct)
    {
        foreach (var id in await _users.UnknownGroupsAsync(request.Groups ?? [], ct))
            context.AddFailure($"Group '{id}' does not exist.");
    }

    /// <summary>The employee id never changes; a user saved before employee details existed must get them on this update.</summary>
    private async Task CheckEmployeeDetailsAsync(SaveUserRequest request, ValidationContext<SaveUserRequest> context, CancellationToken ct)
    {
        var details = (await _users.DetailsAsync([request.Id!], ct)).GetValueOrDefault(request.Id!);
        if (details is null)
        {
            if (string.IsNullOrWhiteSpace(request.EmpId) || string.IsNullOrWhiteSpace(request.Email))
                context.AddFailure("This user has no employee details yet: emp_id and email are required.");
        }
        else if (!string.IsNullOrWhiteSpace(request.EmpId) && request.EmpId.Trim() != details.EmpId)
            context.AddFailure("emp_id cannot be changed.");
    }

    private async Task CheckEmailIsFreeAsync(SaveUserRequest request, ValidationContext<SaveUserRequest> context, CancellationToken ct)
    {
        var email = NormalizeEmail(request.Email!);
        var existing = await _users.FindByNameAsync(email, ct);
        if (existing is not null && existing.Id != request.Id)
            context.AddFailure($"A user with email '{email}' already exists.");
    }

    private async Task CheckEmpIdIsFreeAsync(SaveUserRequest request, ValidationContext<SaveUserRequest> context, CancellationToken ct)
    {
        if (await _users.EmpIdTakenAsync(_tenant, request.EmpId!.Trim(), request.Id, ct))
            context.AddFailure($"A user with emp_id '{request.EmpId!.Trim()}' already exists.");
    }

    private async Task CheckRoleExistsAsync(SaveUserRequest request, ValidationContext<SaveUserRequest> context, CancellationToken ct)
    {
        if (await _roles.FindAsync(request.Role!, ct) is null)
            context.AddFailure($"Role '{request.Role}' does not exist.");
    }
}
