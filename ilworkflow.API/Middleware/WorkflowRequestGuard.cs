using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Elsa.Common.Models;
using Elsa.Workflows.Management;
using Elsa.Workflows.Management.Filters;
using FluentValidation;
using IlWorkflow.Infrastructure.Persistence;
using IlWorkflow.Infrastructure.Workflows;
using Microsoft.EntityFrameworkCore;

namespace IlWorkflow.API.Middleware;

/// <summary>
/// Runs before Elsa's built-in endpoints (/elsa/api/*). Only the endpoints in <see cref="Allowed"/> are reachable; every other
/// Elsa endpoint answers 404, so an Elsa upgrade cannot expose a new one by accident. On the allowed ones it adds our rules:
/// <list type="bullet">
/// <item>workflow-definitions/{id}/execute: validate the ticket and set the requester from the token.</item>
/// <item>workflow-instances/{id} (+ journal): ordinary users may read only instances they take part in.</item>
/// <item>identity/*: local login and user admin, Development only.</item>
/// </list>
/// Tasks use /api/tasks. Errors are thrown as exceptions and turned into responses by <see cref="ExceptionHandlingMiddleware"/>.
/// </summary>
public sealed class WorkflowRequestGuard(RequestDelegate next, IConfiguration configuration, IHostEnvironment environment)
{
    private const string ElsaApi = "elsa/api/";
    private const string Execute = "POST elsa/api/workflow-definitions/{definitionId}/execute";
    private const int MaxBodyBytes = 1024 * 1024;

    /// <summary>"METHOD route-template" of every Elsa endpoint callers may use. Templates are matched, never raw paths.</summary>
    private static readonly HashSet<string> Allowed =
    [
        Execute,
        "GET elsa/api/workflow-instances/{id}",
        "GET elsa/api/workflow-instances/{id}/journal",
        "POST elsa/api/workflow-instances/{id}/journal",
    ];

    private readonly bool _development = environment.IsDevelopment();
    private readonly bool _preview = environment.IsDevelopment() && configuration.GetValue<bool>("SwaggerPreview");

    public async Task InvokeAsync(HttpContext http, ApplicationDbContext db, IWorkflowDefinitionStore definitions,
        WorkflowAccessService access)
    {
        var path = http.Request.Path.Value ?? "";
        var isAppApi = path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase);
        // UseRouting has already picked the endpoint; its template is the same whatever casing or IDs the caller used.
        var template = (http.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText?.Trim('/') ?? "";
        var isElsaApi = template.StartsWith(ElsaApi, StringComparison.Ordinal);

        if (_preview) RejectWritesInPreview(http, path, isAppApi, isElsaApi);
        if (isAppApi) RejectTenant(http);
        if (!isElsaApi)
        {
            await next(http);
            return;
        }

        var route = $"{http.Request.Method} {template}";
        var isIdentity = template.StartsWith(ElsaApi + "identity/", StringComparison.Ordinal);
        if (isIdentity ? !_development : !Allowed.Contains(route)) throw new ApiException(404, "Not found.");

        var originalBody = http.Request.Body;
        try
        {
            if (route == Execute)
                await PrepareExecuteAsync(http, (string)http.GetRouteValue("definitionId")!, db, definitions, RequireUser(http));
            else if (!isIdentity && !RequireUser(http)
                     && !await access.CanReadInstanceAsync((string)http.GetRouteValue("id")!, http.User, http.RequestAborted))
                throw new ApiException(404, "Workflow instance not found.");

            await next(http);
        }
        finally
        {
            // PrepareExecuteAsync may replace the body with a rewritten copy; restore the original stream.
            if (http.Request.Body != originalBody) await http.Request.Body.DisposeAsync();
            http.Request.Body = originalBody;
        }
    }

    /// <summary>Checks the caller is signed in to the default organization. Returns true for supervisors.</summary>
    private static bool RequireUser(HttpContext http)
    {
        if (http.User.Identity?.IsAuthenticated != true) throw new ApiException(401, "A valid bearer token is required.");
        RejectTenant(http);
        return PermissionChecks.IsSupervisor(http.User);
    }

    private static void RejectTenant(HttpContext http)
    {
        if (!string.IsNullOrEmpty(http.User.FindFirstValue("tenant")))
            throw new ApiException(403, "This version supports the default organization only.");
    }

    /// <summary>Swagger preview keeps Elsa in memory; block every write so nothing mixes with PostgreSQL.</summary>
    private static void RejectWritesInPreview(HttpContext http, string path, bool isAppApi, bool isElsaApi)
    {
        var isLogin = path.TrimEnd('/').Equals("/elsa/api/identity/login", StringComparison.OrdinalIgnoreCase);
        var isConfigurationApi = isAppApi && path.StartsWith("/api/workflow-configurations", StringComparison.OrdinalIgnoreCase);
        var isElsaWrite = isElsaApi && !IsRead(http) && !isLogin;
        if (isConfigurationApi || isElsaWrite)
            throw new ApiException(503, "Swagger preview is documentation-only. Set SwaggerPreview=false and configure PostgreSQL.");
    }

    private static bool IsRead(HttpContext http) => HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method);

    /// <summary>
    /// Validates POST execute and rewrites its body BEFORE Elsa creates an instance:
    /// the requester comes from the token and the exact published version is pinned.
    /// </summary>
    private static async Task PrepareExecuteAsync(HttpContext http, string definitionId, ApplicationDbContext db,
        IWorkflowDefinitionStore definitions, bool supervisor)
    {
        if (!HttpMethods.IsPost(http.Request.Method)) throw new ApiException(400, "Use POST execute with a JSON body.");
        if (!PermissionChecks.HasPermission(http.User, "workflows/definitions", "execute")) throw new ApiException(403, "Workflow execute permission is required.");

        var definition = await definitions.FindAsync(new WorkflowDefinitionFilter { DefinitionId = definitionId, VersionOptions = VersionOptions.Published }, http.RequestAborted)
            ?? throw new ApiException(404, "Published definition not found.");
        var row = await db.WorkflowConfigurations.AsNoTracking().SingleOrDefaultAsync(x => x.DefinitionVersionId == definition.Id, http.RequestAborted);
        if (row is null)
        {
            // A definition not created through /api/workflow-configurations: supervisors may run it unchanged.
            if (!supervisor) throw new ApiException(403, "Only configured published workflows can be submitted.");
            return;
        }
        if (!row.Ready || !row.Frozen || WorkflowConfigurationService.Hash(definition.StringData) != row.DefinitionHash)
            throw new ApiException(409, "This workflow version is not fully published or was changed outside the configuration API.");

        var body = await ReadJsonObjectAsync(http);
        await new ExecuteRequestValidator().ValidateAndThrowAsync(body, http.RequestAborted);

        var requester = http.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? http.User.FindFirstValue("sub");
        if (string.IsNullOrWhiteSpace(requester)) throw new ApiException(403, "A stable authenticated user ID is required.");
        var input = body["input"] as JsonObject ?? [];
        if (input[TicketState.Requester] is { } supplied && supplied.ToString() != requester)
            throw new ApiException(403, "You cannot submit a ticket on behalf of someone else.");

        body["input"] = new JsonObject
        {
            [TicketState.Requester] = requester,
            [TicketState.Attributes] = input[TicketState.Attributes]?.DeepClone() ?? new JsonObject()
        };
        // Always run the version this row belongs to: never a draft, never a newer version published meanwhile.
        body["versionOptions"] = JsonSerializer.SerializeToNode(VersionOptions.SpecificVersion(row.DefinitionVersion));

        var bytes = Encoding.UTF8.GetBytes(body.ToJsonString());
        http.Request.Body = new MemoryStream(bytes);
        http.Request.ContentLength = bytes.Length;
        http.Request.ContentType = "application/json";
    }

    private static async Task<JsonObject> ReadJsonObjectAsync(HttpContext http)
    {
        if (http.Request.ContentLength > MaxBodyBytes) throw new ApiException(413, "Request is too large.");
        // Also limit chunked requests, which have no Content-Length.
        var limit = http.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
        if (limit is { IsReadOnly: false }) limit.MaxRequestBodySize = MaxBodyBytes;

        // Reject duplicate keys now; otherwise JsonObject could throw later and cause a 500.
        var options = new JsonDocumentOptions { AllowDuplicateProperties = false };
        return await JsonNode.ParseAsync(http.Request.Body, documentOptions: options, cancellationToken: http.RequestAborted) as JsonObject
            ?? throw new ApiException(400, "Supply a JSON object.");
    }
}
