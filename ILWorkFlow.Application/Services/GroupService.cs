using System.Security.Claims;
using FluentValidation;

namespace ILWorkFlow.Application.Services;

/// <summary>Create, edit, soft-delete and read member groups (POST /api/v1/groups and /groups/get). Configurators only (GroupsController's policy).</summary>
public sealed class GroupService(IGroupInfra groups)
{
    /// <summary>Creates (no id) or updates (with id) a group. Returns the saved group, or null when it was deleted.</summary>
    public async Task<GroupResponse?> SaveAsync(ClaimsPrincipal caller, SaveGroupRequest request, CancellationToken ct)
    {
        var tenant = Caller.From(caller).Tenant;
        await new SaveGroupRequestValidator(groups, tenant).ValidateAndThrowAsync(request, ct);

        var group = request.Id is { Length: > 0 } ? await groups.GetWithUsersAsync(request.Id, ct) : new MemberGroup { Id = groups.NewId(), TenantId = tenant };
        if (request.Id is not { Length: > 0 }) groups.Add(group);

        if (request.Deleted)
        {
            group.IsDeleted = true;
            await groups.SaveChangesAsync(ct);
            return null;
        }

        group.Name = request.Name!.Trim();
        group.Description = request.Description;
        foreach (var userId in (request.AddUsers ?? []).Distinct())
            if (group.Users.All(member => member.UserId != userId)) // adding a member twice changes nothing
                group.Users.Add(new MemberGroupUser { GroupId = group.Id, UserId = userId });
        group.Users.RemoveAll(member => request.RemoveUsers?.Contains(member.UserId) == true);

        await groups.SaveChangesAsync(ct); // one transaction: the group and all its member changes, or nothing
        return await ToResponseAsync(group, ct);
    }

    /// <summary>One group (with <paramref name="id"/>) or every group of the caller's tenant whose name contains
    /// <paramref name="search"/> (any case), each with its users.</summary>
    public async Task<Page<GroupResponse>> GetAsync(ClaimsPrincipal caller, string? id, string? search, int pageNo, int pageSize, CancellationToken ct)
    {
        Paging.Check(pageNo, pageSize);
        var tenant = Caller.From(caller).Tenant;
        var found = await groups.ListAsync(tenant, id, search, ct);
        if (id is not null && found.Count == 0) throw new DomainException(ErrorCode.NotFound, $"Group '{id}' does not exist.");

        // shortcut: the groups are loaded whole and paged in memory; only this page's member names are looked up.
        var page = Paging.Of(found.ToList(), pageNo, pageSize);
        var result = new List<GroupResponse>();
        foreach (var group in page.Items) result.Add(await ToResponseAsync(group, ct));
        return new(result, page.PageNo, page.PageSize, page.TotalCount);
    }

    private async Task<GroupResponse> ToResponseAsync(MemberGroup group, CancellationToken ct)
    {
        var members = new List<GroupUser>();
        foreach (var member in group.Users.OrderBy(x => x.UserId, StringComparer.Ordinal))
            members.Add(new(member.UserId, await groups.UserNameAsync(member.UserId, ct) ?? member.UserId));
        return new(group.Id, group.Name, group.Description, [.. members]);
    }
}
