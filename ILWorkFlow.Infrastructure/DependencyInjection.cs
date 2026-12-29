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
using Medallion.Threading.Postgres;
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
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var connectionString = configuration.GetConnectionString("Elsa")!;
        services.AddElsaEngine(configuration, connectionString);
        services.AddApplicationDatabase(connectionString);
        services.AddTaskServices();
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
        // The audit: written in the save, or through Kafka when Kafka:Enabled (then the consumer below stores it).
        services.Configure<Services.KafkaOptions>(configuration.GetSection("Kafka"));
        services.AddSingleton<Services.AuditProducer>();
        services.AddScoped<IAuditInfra, Services.AuditInfra>();
        if (configuration.GetValue<bool>("Kafka:Enabled")) services.AddHostedService<Services.AuditConsumer>();
        services.AddScoped<WorkflowAccessService>();
        return services;
    }

    /// <summary>The Elsa modules we use. Each Use* call switches on one Elsa feature; storage goes to PostgreSQL.</summary>
    private static void AddElsaEngine(this IServiceCollection services, IConfiguration configuration, string connectionString)
    {
        services.AddElsa(elsa =>
        {
            elsa.UseIdentity(identity =>
                {
                    // Elsa Identity only stores users (password hashes) and roles; it does not authenticate requests:
                    // UserTokenAuthentication (the company token's email) does. User Tasks has its own storage below.
                    identity.UseEntityFrameworkCore(ef => ef.UsePostgreSql(connectionString));
                    // ---- BOOTSTRAP ADMIN (every environment) -------------------------------------------------------------
                    // Creates the user Identity:Admin:UserName (your email, lowercase) with the "admin" role ("*", a
                    // configurator) when Identity:Admin:Password is set and the user does not exist yet. Once a real
                    // Configurator user exists, comment out the 4 lines below (or remove the password setting).
                    if (!string.IsNullOrWhiteSpace(configuration["Identity:Admin:Password"])) identity.UseDefaultAdmin(admin => admin
                        .WithAdminUserName(configuration["Identity:Admin:UserName"] ?? "admin")
                        .WithAdminRoleName("admin")
                        .WithAdminPassword(configuration["Identity:Admin:Password"]!));
                    // ---- END BOOTSTRAP ADMIN --------------------------------------------------------------------------
                })
                .UseWorkflowManagement(management => management.UseEntityFrameworkCore(ef => ef.UsePostgreSql(connectionString)))
                .UseWorkflowRuntime(runtime =>
                {
                    runtime.UseEntityFrameworkCore(ef => ef.UsePostgreSql(connectionString));
                    // Locks as PostgreSQL advisory locks instead of Elsa's default files under App_Data/locks: a container's
                    // /app is not writable, and file locks would not reach the other pods anyway.
                    runtime.DistributedLockProvider = _ => new PostgresDistributedSynchronizationProvider(connectionString);
                })
                // Tasks, candidate lists, revisions and audit events survive a restart.
                .UseUserTasks(tasks => tasks.UseEntityFrameworkCore(ef => ef.UsePostgreSql(connectionString)))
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
    private static void AddTaskServices(this IServiceCollection services)
    {
        // Elsa 3.10's defaults are singletons that capture the root provider, but these services need scoped runtime services.
        services.AddScoped<IUserTaskNotificationSink, DefaultUserTaskNotificationSink>();
        services.AddScoped<DefaultUserTaskWorkflowResumer>();
        services.AddScoped<SiblingTaskFinalizer>();
        services.AddScoped<IUserTaskWorkflowResumer>(sp => sp.GetRequiredService<SiblingTaskFinalizer>());
        services.AddSingleton<IUserTaskFormProvider, TicketFormProvider>();
        // Elsa's repair pass, without the finished tasks it would otherwise load again every time.
        services.AddScoped<IUserTaskReconciler>(sp => ActivatorUtilities.CreateInstance<DefaultUserTaskReconciler>(sp,
            new UnfinishedTasks(sp.GetRequiredService<IUserTaskRepository>(), sp.GetRequiredService<Persistence.UserTasks.ElsaTaskQuery>())));
        // Elsa's task access rules plus our observer and supervisor groups (Elsa's class is sealed, so we wrap it).
        services.AddSingleton<DefaultUserTaskAccessPolicy>();
        services.AddScoped<IUserTaskAccessPolicy, TaskAccessPolicy>();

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
