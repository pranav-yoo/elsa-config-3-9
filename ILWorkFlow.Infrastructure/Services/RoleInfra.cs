using Elsa.Identity.Contracts;
using Elsa.Identity.Entities;
using Elsa.Identity.Models;
using Elsa.Workflows;

namespace ILWorkFlow.Infrastructure.Services;

public sealed class RoleInfra(IRoleStore roles, IIdentityGenerator ids) : IRoleInfra
{
    public string NewId() => ids.GenerateId();
    public Task<Role?> FindAsync(string id, CancellationToken ct) => roles.FindAsync(new RoleFilter { Id = id }, ct);
    public Task<Role?> FindByNameAsync(string name, CancellationToken ct) => roles.FindAsync(new RoleFilter { Name = name }, ct);
    public Task<IEnumerable<Role>> ListAsync(CancellationToken ct) => roles.FindManyAsync(new RoleFilter(), ct);
    public Task SaveAsync(Role role, CancellationToken ct) => roles.SaveAsync(role, ct);
    public Task DeleteAsync(string id, CancellationToken ct) => roles.DeleteAsync(new RoleFilter { Id = id }, ct);
}
