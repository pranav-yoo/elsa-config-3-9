using Elsa.Identity.Contracts;
using Elsa.Identity.Models;
using Elsa.Workflows;
using ILWorkFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ILWorkFlow.Infrastructure.Services;

public sealed class GroupInfra(WorkFlowDbContext db, IUserStore users, IIdentityGenerator ids) : IGroupInfra
{
    public string NewId() => ids.GenerateId();

    public Task<bool> ExistsAsync(string tenantId, string id, CancellationToken ct) =>
        db.MemberGroups.AnyAsync(group => group.Id == id && group.TenantId == tenantId, ct);

    public Task<bool> NameTakenAsync(string tenantId, string name, string? exceptId, CancellationToken ct) =>
        db.MemberGroups.AnyAsync(group => group.TenantId == tenantId && group.Name == name && group.Id != exceptId, ct);

    public Task<List<string>> MemberIdsAsync(string groupId, CancellationToken ct) =>
        db.MemberGroupUsers.Where(member => member.GroupId == groupId).Select(member => member.UserId).ToListAsync(ct);

    public async Task<bool> UserExistsAsync(string userId, CancellationToken ct) =>
        await users.FindAsync(new UserFilter { Id = userId }, ct) is not null;

    public Task<MemberGroup> GetWithUsersAsync(string id, CancellationToken ct) =>
        db.MemberGroups.Include(x => x.Users).SingleAsync(x => x.Id == id, ct);

    public void Add(MemberGroup group) => db.MemberGroups.Add(group);

    // One query: "$.**" finds the id anywhere in the setup (stage groups, monitorGroups, requesterGroups); the id is a
    // parameter ($g), never spliced into the JSONPath. Measured ~10 ms on 1,200 versions; a delete is rare.
    public Task<List<string>> UsedByAsync(string tenantId, string groupId, CancellationToken ct) =>
        db.Database.SqlQuery<string>($"""
            WITH latest AS (
                SELECT definition_id, max(definition_version) AS version
                FROM il_workflow.workflow_configurations WHERE tenant_id = {tenantId} AND ready GROUP BY definition_id),
            running AS (
                SELECT DISTINCT definition_version_id FROM il_workflow.workflow_instances
                WHERE tenant_id = {tenantId} AND status IN ('OPEN', 'DRAFT'))
            SELECT c.definition_id || ' v' || c.definition_version AS "Value"
            FROM il_workflow.workflow_configurations c
            LEFT JOIN latest l ON l.definition_id = c.definition_id
            WHERE c.tenant_id = {tenantId} AND c.frozen
              AND (c.definition_version = l.version OR c.definition_version_id IN (SELECT definition_version_id FROM running))
              AND jsonb_path_exists(c.configuration_json, '$.** ? (@ == $g)', jsonb_build_object('g', {groupId}))
            ORDER BY 1
            """).ToListAsync(ct);

    public Task<List<MemberGroup>> ListAsync(string tenantId, string? id, string? search, CancellationToken ct)
    {
        var text = string.IsNullOrWhiteSpace(search) ? null : search.Trim().ToLower();
        return db.MemberGroups.Include(x => x.Users)
            .Where(x => x.TenantId == tenantId && (id == null || x.Id == id))
            .Where(x => text == null || x.Name.ToLower().Contains(text)) // EF escapes % and _ in the LIKE parameter, so they match as plain text
            .OrderBy(x => x.Name)
            .ToListAsync(ct);
    }

    public async Task<string?> UserNameAsync(string userId, CancellationToken ct) =>
        await db.Users.Where(x => x.UserId == userId && !x.IsDeleted).Select(x => x.Name).FirstOrDefaultAsync(ct)
        ?? (await users.FindAsync(new UserFilter { Id = userId }, ct))?.Name; // a user without employee details: the Elsa name

    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
