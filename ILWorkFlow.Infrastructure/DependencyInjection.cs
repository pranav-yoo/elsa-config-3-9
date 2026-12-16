using Elsa.Extensions;
using Elsa.Persistence.EFCore.Extensions;
using Elsa.Persistence.EFCore.Modules.Identity;
using Elsa.Persistence.EFCore.Modules.Management;
using Elsa.Persistence.EFCore.Modules.Runtime;
using Elsa.UserTasks.Activities;
using Elsa.UserTasks.Contracts;
using Elsa.UserTasks.Persistence.EFCore.Extensions;
using Elsa.UserTasks.Persistence.EFCore.PostgreSql.Extensions;
using Elsa.UserTasks.Services;
using Elsa.Workflows.Activities.Flowchart.Extensions;
using ILWorkFlow.Infrastructure.Authentication;
using ILWorkFlow.Infrastructure.Groups;
using ILWorkFlow.Infrastructure.Identity;
using ILWorkFlow.Infrastructure.Persistence;
using ILWorkFlow.Infrastructure.Persistence.UserTasks;
using ILWorkFlow.Infrastructure.Workflows;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;

namespace ILWorkFlow.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers everything that talks to Elsa or PostgreSQL. Read it top to bottom:
    /// the Elsa engine, our own database, the task API, then identity.
    /// </summary>
    /// <param name="swaggerPreview">Documentation-only mode: Elsa keeps everything in memory and PostgreSQL is not used.</param>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services,
        IConfiguration configuration, IHostEnvironment environment, bool swaggerPreview)
    {
        var connectionString = configuration.GetConnectionString("Elsa")!;
        services.AddElsaEngine(configuration, environment, connectionString, swaggerPreview);
        services.AddApplicationDatabase(connectionString);
        services.AddTaskServices(swaggerPreview);
        services.AddIdentityAdapters(configuration);

        services.AddSingleton<WorkflowDefinitionBuilder>();
        services.AddScoped<IWorkflowConfigurationVersionInfra, Services.WorkflowConfigurationVersionInfra>();
        services.AddScoped<IWorkflowInstanceInfra, Services.WorkflowInstanceInfra>();
        services.AddScoped<ITaskInfra, Services.TaskInfra>();
        services.AddScoped<Persistence.UserTasks.ElsaTaskQuery>();
        Persistence.UserTasks.ElsaTaskQuery.EnsureBound(); // fail at startup, not on the first task list, if Elsa changed
        services.AddScoped<IUserInfra, Services.UserInfra>();
        services.AddScoped<IRoleInfra, Services.RoleInfra>();
        services.AddScoped<IGroupInfra, Services.GroupInfra>();
        services.AddScoped<IDashboardLayoutInfra, Services.DashboardLayoutInfra>();
        services.AddScoped<WorkflowAccessService>();
        return services;
    }

    /// <summary>The Elsa modules we use. Each Use* call switches on one Elsa feature; storage goes to PostgreSQL unless in preview.</summary>
    private static void AddElsaEngine(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment,
        string connectionString, bool swaggerPreview)
    {
        services.AddElsa(elsa =>
        {
            elsa.UseIdentity(identity =>
                {
                    identity.TokenOptions += options => configuration.GetSection("Identity:Tokens").Bind(options);
                    // Identity storage holds user accounts, password hashes and roles. User Tasks has its own storage below.
                    if (!swaggerPreview) identity.UseEntityFrameworkCore(ef => ef.UsePostgreSql(connectionString));
                    // A local admin account exists in Development only; production callers use uid tokens.
                    if (environment.IsDevelopment()) identity.UseDefaultAdmin(admin => admin
                        .WithAdminUserName(configuration["Identity:Admin:UserName"] ?? "admin")
                        .WithAdminRoleName("admin")
                        .WithAdminPassword(configuration["Identity:Admin:Password"]!));
                })
                .UseDefaultAuthentication()
                .UseWorkflowManagement(management => { if (!swaggerPreview) management.UseEntityFrameworkCore(ef => ef.UsePostgreSql(connectionString)); })
                .UseWorkflowRuntime(runtime => { if (!swaggerPreview) runtime.UseEntityFrameworkCore(ef => ef.UsePostgreSql(connectionString)); })
                // Tasks, candidate lists, revisions and audit events survive a restart.
                .UseUserTasks(tasks => { if (!swaggerPreview) tasks.UseEntityFrameworkCore(ef => ef.UsePostgreSql(connectionString)); })
                .UseFlowchart(flowchart => flowchart.UseTokenBasedExecution())
                .AddActivitiesFrom<TicketReview>()
                .UseHttp(http => http.ConfigureHttpOptions = options => configuration.GetSection("Http").Bind(options));
            // No UseWorkflowsApi(): Elsa's own REST API (/elsa/api) is not offered; everything goes through /api/v1.
        });
    }

    /// <summary>Our own tables in the "il_workflow" schema. Liquibase creates them (changelog-files/), not EF.</summary>
    private static void AddApplicationDatabase(this IServiceCollection services, string connectionString) =>
        services.AddDbContext<WorkFlowDbContext>(options => options.UseNpgsql(connectionString));

    /// <summary>User-task services: our form validation, scoped runtime services, and closing cancelled sibling tasks.</summary>
    private static void AddTaskServices(this IServiceCollection services, bool swaggerPreview)
    {
        // Elsa 3.10's defaults are singletons that capture the root provider, but these services need scoped runtime services.
        services.AddScoped<IUserTaskNotificationSink, DefaultUserTaskNotificationSink>();
        services.AddScoped<DefaultUserTaskWorkflowResumer>();
        services.AddScoped<SiblingTaskFinalizer>();
        services.AddScoped<IUserTaskWorkflowResumer>(sp => swaggerPreview
            ? sp.GetRequiredService<DefaultUserTaskWorkflowResumer>()
            : sp.GetRequiredService<SiblingTaskFinalizer>());
        services.AddSingleton<IUserTaskFormProvider, TicketFormProvider>();
        // Elsa's task access rules plus our observer and supervisor groups (Elsa's class is sealed, so we wrap it).
        services.AddSingleton<DefaultUserTaskAccessPolicy>();
        services.AddScoped<IUserTaskAccessPolicy, TaskAccessPolicy>();
        if (swaggerPreview) return;

        // Elsa 3.10 still reads TagsJson (a text column) as a PostgreSQL array, which fails on every task insert and query.
        services.AddScoped<Elsa.Persistence.EFCore.IEntityModelCreatingHandler, UserTaskPostgreSqlModel>();
    }

    private static void AddIdentityAdapters(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpContextAccessor();
        services.AddUserTokenAuthentication(configuration);
        services.AddScoped<IUserTokenIssuer, UserTokenIssuer>();
        services.AddScoped<ITaskPermissions, TaskPermissions>();
        // Member groups: the tables, the "groups" claim Elsa matches tasks against, and the group and user APIs.
        services.AddScoped<MemberGroups>();
        services.AddScoped<IMemberGroups>(sp => sp.GetRequiredService<MemberGroups>());
        services.AddScoped<IClaimsTransformation, GroupClaims>();
        services.AddScoped<IAttributeConfigurationLookup, Services.AttributeConfigurationLookup>();
        services.AddScoped<IDevAttributeConfigurationSeed, Services.DevAttributeConfigurationSeed>();
        services.AddScoped<IUserTaskParticipantDirectory, IdentityParticipantDirectory>();
        services.AddScoped<IAssignmentLoad, AssignmentLoad>();
        services.AddScoped<AssignmentResolver>();
    }
}
