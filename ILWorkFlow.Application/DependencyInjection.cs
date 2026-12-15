using Microsoft.Extensions.DependencyInjection;

namespace ILWorkFlow.Application;

public static class DependencyInjection
{
    /// <summary>Registers the business services. AddInfrastructure registers what they call.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<WorkflowConfigurationValidator>();
        services.AddScoped<IWorkflowConfigurationService, WorkflowConfigurationService>();
        services.AddScoped<TicketService>();
        services.AddScoped<TaskService>();
        services.AddScoped<WorkflowInstanceService>();
        services.AddScoped<GroupService>();
        services.AddScoped<DashboardLayoutService>();
        services.AddScoped<UserService>();
        services.AddScoped<RoleService>();
        return services;
    }
}
