using ILWorkFlow.Application.Validator;
using Microsoft.Extensions.DependencyInjection;

namespace ILWorkFlow.Application;

public static class DependencyInjection
{
    /// <summary>Registers the business services. AddInfrastructure registers what they call.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        // Validation errors name fields as the API spells them (mobile_no, not MobileNo). Only names taken from C# members
        // change; a failure raised with an explicit key (an attribute key such as claimAmount) keeps it.
        FluentValidation.ValidatorOptions.Global.PropertyNameResolver = (_, member, _) =>
            member is null ? null : System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(member.Name);
        services.AddValidatorDependencyInjection();
        services.AddScoped<IWorkflowConfigurationService, WorkflowConfigurationService>();
        services.AddScoped<TaskService>();
        services.AddScoped<WorkflowInstanceService>();
        services.AddScoped<GroupService>();
        services.AddScoped<DashboardLayoutService>();
        services.AddScoped<UserService>();
        services.AddScoped<RoleService>();
        return services;
    }
}
