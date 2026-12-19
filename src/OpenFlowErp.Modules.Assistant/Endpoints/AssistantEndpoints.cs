using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Assistant.Application;

namespace OpenFlowErp.Modules.Assistant.Endpoints;

public sealed record AskAssistantRequest(string Question, string? Mode = null);

internal static class AssistantEndpoints
{
    public static void MapAssistantEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/assistant")
            .WithTags("Assistant")
            .RequireAuthorization();

        group.MapPost("/query", async (
            AskAssistantRequest request,
            ClaimsPrincipal user,
            AssistantOrchestrator orchestrator,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Question) || request.Question.Length > 1000)
            {
                return Results.BadRequest(new { error = "Question must be between 1 and 1000 characters." });
            }

            var response = await orchestrator.AskAsync(request.Question, request.Mode, user, ct);
            return Results.Ok(response);
        })
        .RequirePermission(AssistantPermissions.Query)
        .RequireRateLimiting(AssistantModule.AssistantRateLimitPolicy);

        group.MapGet("/capabilities", async (
            ClaimsPrincipal user,
            AssistantOrchestrator orchestrator,
            CancellationToken ct) =>
        {
            var capabilities = await orchestrator.GetCapabilitiesAsync(user, ct);
            return Results.Ok(capabilities);
        })
        .RequirePermission(AssistantPermissions.Query);
    }
}
