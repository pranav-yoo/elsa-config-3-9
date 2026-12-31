using Elsa.Identity.Entities;

namespace ILWorkFlow.Infrastructure.Interface;

/// <summary>Elsa Identity roles.</summary>
public interface IRoleInfra
{
    string NewId();
    Task<Role?> FindAsync(string id, CancellationToken ct);
    Task<Role?> FindByNameAsync(string name, CancellationToken ct);
    Task<IEnumerable<Role>> ListAsync(CancellationToken ct);
    Task SaveAsync(Role role, CancellationToken ct);
    Task DeleteAsync(string id, CancellationToken ct);
}
