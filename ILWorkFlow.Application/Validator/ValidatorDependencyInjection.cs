namespace ILWorkFlow.Application.Validator;

public static class ValidatorDependencyInjection
{
    /// <summary>
    /// Registers the validators that are resolved from DI. Called by AddApplication, so Program.cs needs nothing extra.
    /// </summary>
    public static IServiceCollection AddValidatorDependencyInjection(this IServiceCollection services)
    {
        // Add your validators here, one line each, registered as IValidator<TheRequest>, e.g.
        //   services.AddScoped<IValidator<CreateUpdateWorkFlowRequest>, CreateUpdateWorkFlowValidator>();
        // Do not scan this assembly (AddValidatorsFromAssemblyContaining): the request validators below are built with
        // `new` inside the services because they need request data (tenant, stage, attribute configuration), so DI and
        // MVC auto validation cannot create them.

        // Workflow engine validators that DI can build.
        services.AddScoped<WorkflowConfigurationValidator>();
        return services;
    }
}
