using Microsoft.Extensions.DependencyInjection;

namespace ILWorkFlow.Application;

public static class DependencyInjection
{
    /// <summary>Registers the business rules. Infrastructure supplies the interfaces they depend on (for example ITaskPermissions).</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<WorkflowConfigurationValidator>();
        services.AddScoped<AssignmentResolver>();
        return services;
    }
}
