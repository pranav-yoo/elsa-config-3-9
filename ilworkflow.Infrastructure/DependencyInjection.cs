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
using IlWorkflow.Infrastructure.Authentication;
using IlWorkflow.Infrastructure.Configuration;
using IlWorkflow.Infrastructure.Groups;
using IlWorkflow.Infrastructure.Identity;
using IlWorkflow.Infrastructure.Persistence;
using IlWorkflow.Infrastructure.Persistence.UserTasks;
using IlWorkflow.Infrastructure.Roles;
using IlWorkflow.Infrastructure.Users;
using IlWorkflow.Infrastructure.Workflows;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;

namespace IlWorkflow.Infrastructure;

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

        services.AddScoped<IWorkflowConfigurationService, WorkflowConfigurationService>();
        services.AddSingleton<WorkflowDefinitionBuilder>();
        services.AddScoped<WorkflowAccessService>();
        services.AddScoped<IlWorkflow.Infrastructure.Tickets.TicketService>();
        return services;
    }

    /// <summary>The Elsa modules we use. Each Use* call switches on one Elsa feature; storage goes to PostgreSQL unless in preview.
    /// RunMigrations = false everywhere: Liquibase creates Elsa's tables too (changelogs/elsa), the app never runs DDL.</summary>
    private static void AddElsaEngine(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment,
        string connectionString, bool swaggerPreview)
    {
        services.AddElsa(elsa =>
        {
            elsa.UseIdentity(identity =>
                {
                    identity.TokenOptions += options => configuration.GetSection("Identity:Tokens").Bind(options);
                    // Identity storage holds user accounts, password hashes and roles. User Tasks has its own storage below.
                    if (!swaggerPreview) identity.UseEntityFrameworkCore(ef => { ef.UsePostgreSql(connectionString); ef.RunMigrations = false; });
                    // A local admin account exists in Development only; production callers use uid tokens.
                    if (environment.IsDevelopment()) identity.UseDefaultAdmin(admin => admin
                        .WithAdminUserName(configuration["Identity:Admin:UserName"] ?? "admin")
                        .WithAdminRoleName("admin")
                        .WithAdminPassword(configuration["Identity:Admin:Password"]!));
                })
                .UseDefaultAuthentication()
                .UseWorkflowManagement(management => { if (!swaggerPreview) management.UseEntityFrameworkCore(ef => { ef.UsePostgreSql(connectionString); ef.RunMigrations = false; }); })
                .UseWorkflowRuntime(runtime => { if (!swaggerPreview) runtime.UseEntityFrameworkCore(ef => { ef.UsePostgreSql(connectionString); ef.RunMigrations = false; }); })
                .UseWorkflowsApi()
                // Tasks, candidate lists, revisions and audit events survive a restart.
                .UseUserTasks(tasks => { if (!swaggerPreview) tasks.UseEntityFrameworkCore(ef => { ef.UsePostgreSql(connectionString); ef.RunMigrations = false; }); })
                .UseFlowchart(flowchart => flowchart.UseTokenBasedExecution())
                .AddActivitiesFrom<TicketReview>()
                .UseHttp(http => http.ConfigureHttpOptions = options => configuration.GetSection("Http").Bind(options));

            if (environment.IsDevelopment()) elsa.AddSwagger();
        });
    }

    /// <summary>Our own tables, in the "application" schema. Liquibase creates them (changelogs/ilworkflow); the history table
    /// is only read by the startup check.</summary>
    private static void AddApplicationDatabase(this IServiceCollection services, string connectionString) =>
        services.AddDbContext<ApplicationDbContext>(options => options.UseNpgsql(connectionString,
            provider => provider.MigrationsHistoryTable("__EFMigrationsHistory", ApplicationDbContext.Schema)));

    /// <summary>User-task services: our form validation, scoped runtime services, and closing cancelled sibling tasks.</summary>
    private static void AddTaskServices(this IServiceCollection services, bool swaggerPreview)
    {
        // Elsa 3.10's defaults are singletons that capture the root provider, but these services need scoped runtime services.
        services.AddScoped<IUserTaskNotificationSink, DefaultUserTaskNotificationSink>();
        services.AddScoped<DefaultUserTaskWorkflowResumer>();
        services.AddScoped<IUserTaskWorkflowResumer>(sp => swaggerPreview
            ? sp.GetRequiredService<DefaultUserTaskWorkflowResumer>()
            : ActivatorUtilities.CreateInstance<SiblingTaskFinalizer>(sp));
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
        services.AddScoped<ITaskPermissions, TaskPermissions>();
        // Member groups: the tables, the "groups" claim Elsa matches tasks against, and the group and user APIs.
        services.AddScoped<IMemberGroups, MemberGroups>();
        services.AddScoped<IClaimsTransformation, GroupClaims>();
        services.AddScoped<GroupService>();
        services.AddScoped<UserService>();
        services.AddScoped<RoleService>();
        services.AddScoped<IUserTaskParticipantDirectory, IdentityParticipantDirectory>();
        services.AddScoped<IAssignmentLoad, AssignmentLoad>();
    }
}
