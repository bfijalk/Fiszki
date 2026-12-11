using System.Text.Json;
using Fiszki.McpServer.Tools;

namespace Fiszki.McpServer.Authentication;

/// <summary>
/// Refuses a tools/call whose tool needs a scope the access token lacks, with HTTP 403 and
/// <c>WWW-Authenticate: Bearer error="insufficient_scope"</c> naming the scope, so a host can ask the user for
/// more access (spec mcp-server, "Scope check per tool"; design D5). The SDK's authorization filters answer
/// inside JSON-RPC instead, which does not allow that. Every other method passes, so tools/list shows both tools.
/// </summary>
public sealed class ScopeCheckMiddleware
{
    private static readonly IReadOnlyDictionary<string, string> RequiredScopes = new Dictionary<string, string>
    {
        [FiszkiTools.GetLeaderboardName] = McpScopes.LeaderboardRead,
        [FiszkiTools.GetUserFlashcardsName] = McpScopes.FlashcardsRead,
    };

    private readonly RequestDelegate _next;
    private readonly McpServerOptions _options;

    public ScopeCheckMiddleware(RequestDelegate next, McpServerOptions options)
    {
        _next = next;
        _options = options;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!HttpMethods.IsPost(context.Request.Method)
            || !context.Request.Path.StartsWithSegments("/mcp")
            || context.User.Identity?.IsAuthenticated != true)
        {
            await _next(context);
            return;
        }

        var toolName = await ReadCalledToolAsync(context.Request);
        if (toolName is not null
            && RequiredScopes.TryGetValue(toolName, out var requiredScope)
            && !HasScope(context, requiredScope))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.Headers.WWWAuthenticate =
                $"Bearer error=\"insufficient_scope\", scope=\"{requiredScope}\", resource_metadata=\"{ResourceMetadataUrl()}\"";
            await context.Response.WriteAsync($"The access token does not allow {toolName}; it needs the scope {requiredScope}.");
            return;
        }

        await _next(context);
    }

    private static bool HasScope(HttpContext context, string scope) =>
        context.User.FindAll("scope")
            .SelectMany(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Contains(scope, StringComparer.Ordinal);

    /// <summary>The name of the tool a JSON-RPC tools/call asks for, or null for anything else.</summary>
    private static async Task<string?> ReadCalledToolAsync(HttpRequest request)
    {
        request.EnableBuffering();
        try
        {
            using var json = await JsonDocument.ParseAsync(request.Body, cancellationToken: request.HttpContext.RequestAborted);
            var root = json.RootElement;
            if (root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("method", out var method) && method.ValueEquals("tools/call")
                && root.TryGetProperty("params", out var parameters) && parameters.ValueKind == JsonValueKind.Object
                && parameters.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String)
            {
                return name.GetString();
            }
            return null;
        }
        catch (JsonException)
        {
            return null; // not ours to judge; the MCP endpoint answers malformed requests itself
        }
        finally
        {
            request.Body.Position = 0;
        }
    }

    /// <summary>RFC 9728 address of the metadata, built from the configured resource, never from the request.</summary>
    private string ResourceMetadataUrl()
    {
        var resource = new Uri(_options.ResourceUrl);
        return $"{resource.GetLeftPart(UriPartial.Authority)}/.well-known/oauth-protected-resource{resource.AbsolutePath.TrimEnd('/')}";
    }
}
