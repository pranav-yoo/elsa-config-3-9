using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.OpenApi;

namespace ILWorkFlow.API.Middleware;

public static class ApiServiceCollectionExtensions
{
    /// <summary>Registers what only the HTTP layer needs: controllers, JSON format and the authorization policy.</summary>
    public static IServiceCollection AddApi(this IServiceCollection services)
    {
        services.AddControllers(options =>
        {
            // FluentValidation handles required fields, so non-nullable properties are not implicitly [Required].
            options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
        }).AddJsonOptions(options =>
        {
            // Enums travel as names ("RoundRobin"); numbers are refused.
            options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
            // /api/* request and response properties are snake_case (start_stage, stage_key, ...).
            options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
        }).ConfigureApiBehaviorOptions(options =>
            // A request ASP.NET cannot read answers 400 in our Result envelope, not its own ProblemDetails.
            options.InvalidModelStateResponseFactory = ApiResultHelper.InvalidRequest);

        // API versioning: every controller says which version it serves ([ApiVersion("1.0")]) and the version is part of
        // the URL (/api/v1/...). A v2 controller can live next to v1 later without breaking v1 callers.
        services.AddApiVersioning(options =>
        {
            options.DefaultApiVersion = new ApiVersion(1, 0);
            options.ReportApiVersions = true; // responses list the supported versions in the "api-supported-versions" header
            options.ApiVersionReader = new UrlSegmentApiVersionReader();
        }).AddMvc().AddApiExplorer(options =>
        {
            options.GroupNameFormat = "'v'VVV";
            options.SubstituteApiVersionInUrl = true; // Swagger shows /api/v1/... instead of a {version} parameter
        });

        // Swagger (Development): Swashbuckle reads the JSON options above, so it shows snake_case names and enum names.
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo { Title = "ILWorkFlow API", Version = "v1" });
            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT",
                Description = "A token from POST /api/v1/auth/token (Development) or the company gateway."
            });
            options.AddSecurityRequirement(document => new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", document)] = [] });
        });

        services.AddAuthorization(options => options.AddPolicy("WorkflowConfigurator", policy =>
            policy.RequireAuthenticatedUser().RequireAssertion(context => Caller.From(context.User).IsConfigurator)));
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, AuthorizationResultHandler>(); // 401/403 in our Result body
        return services;
    }
}
