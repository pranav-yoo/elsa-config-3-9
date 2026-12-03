using System.Security.Claims;
using Elsa.Identity.Contracts;
using Elsa.Identity.Models;
using Elsa.Workflows;
using FluentValidation;
using IlWorkflow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IlWorkflow.Infrastructure.Groups;

/// <summary>Create, edit, soft-delete and read member groups (POST and GET /api/v1/groups). Configurators only.</summary>
public sealed class GroupService(ApplicationDbContext db, IUserStore users, IIdentityGenerator ids)
{
    /// <summary>Creates (no id) or updates (with id) a group. Returns the saved group, or null when it was deleted.</summary>
    public async Task<GroupResponse?> SaveAsync(ClaimsPrincipal caller, SaveGroupRequest request, CancellationToken ct)
    {
        RequireConfigurator(caller);
        var tenant = Tenant(caller);
        await new SaveGroupRequestValidator(db, users, tenant).ValidateAndThrowAsync(request, ct);

        var group = request.Id is { Length: > 0 }
            ? await db.MemberGroups.Include(x => x.Users).SingleAsync(x => x.Id == request.Id, ct)
            : db.MemberGroups.Add(new MemberGroup { Id = ids.GenerateId(), TenantId = tenant }).Entity;

        if (request.Deleted)
        {
            group.IsDeleted = true;
            await db.SaveChangesAsync(ct);
            return null;
        }

        group.Name = request.Name!.Trim();
        group.Description = request.Description;
        foreach (var userId in (request.AddUsers ?? []).Distinct())
            if (group.Users.All(member => member.UserId != userId)) // adding a member twice changes nothing
                group.Users.Add(new MemberGroupUser { GroupId = group.Id, UserId = userId });
        group.Users.RemoveAll(member => request.RemoveUsers?.Contains(member.UserId) == true);

        await db.SaveChangesAsync(ct); // one transaction: the group and all its member changes, or nothing
        return await ToResponseAsync(group, ct);
    }

    /// <summary>One group (with <paramref name="id"/>) or every group of the caller's tenant, each with its users.</summary>
    public async Task<GroupResponse[]> GetAsync(ClaimsPrincipal caller, string? id, CancellationToken ct)
    {
        RequireConfigurator(caller);
        var tenant = Tenant(caller);
        var groups = await db.MemberGroups.Include(x => x.Users)
            .Where(x => x.TenantId == tenant && !x.IsDeleted && (id == null || x.Id == id))
            .OrderBy(x => x.Name)
            .ToListAsync(ct);
        if (id is not null && groups.Count == 0) throw new ApiException(404, $"Group '{id}' does not exist.");

        var result = new List<GroupResponse>();
        foreach (var group in groups) result.Add(await ToResponseAsync(group, ct));
        return [.. result];
    }

    private async Task<GroupResponse> ToResponseAsync(MemberGroup group, CancellationToken ct)
    {
        var members = new List<GroupUser>();
        foreach (var member in group.Users.OrderBy(x => x.UserId, StringComparer.Ordinal))
            members.Add(new(member.UserId, (await users.FindAsync(new UserFilter { Id = member.UserId }, ct))?.Name ?? member.UserId));
        return new(group.Id, group.Name, group.Description, [.. members]);
    }

    private static void RequireConfigurator(ClaimsPrincipal caller)
    {
        if (!PermissionChecks.IsConfigurator(caller)) throw new ApiException(403, "Only configurators can manage groups.");
    }

    private static string Tenant(ClaimsPrincipal caller) => caller.FindFirstValue("tenant") ?? "";
}
