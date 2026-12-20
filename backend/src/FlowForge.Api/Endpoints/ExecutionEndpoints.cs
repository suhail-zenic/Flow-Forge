using FlowForge.Api.Contracts;
using FlowForge.Api.Runtime;
using FlowForge.Core.Domain;
using FlowForge.Core.Engine;
using FlowForge.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace FlowForge.Api.Endpoints;

public static class ExecutionEndpoints
{
    public const string WebhookRateLimit = "webhooks";

    public static IEndpointRouteBuilder MapExecutionEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/nodes", (NodeRegistry registry) => TypedResults.Ok(registry.Descriptors))
            .WithTags("Nodes").WithSummary("Every available node type, with the fields the editor renders");

        var executions = app.MapGroup("/api/executions").WithTags("Executions");
        executions.MapGet("/", RecentAsync).WithSummary("Most recent runs across all workflows");
        executions.MapGet("/{id:guid}", GetAsync).WithSummary("A run with every step's output and logs");

        app.MapPost("/api/hooks/{id:guid}", WebhookAsync)
            .WithTags("Webhooks")
            .WithSummary("Trigger an active webhook workflow. The JSON body becomes {{ trigger }}.")
            .RequireRateLimiting(WebhookRateLimit);

        app.MapGet("/api/stats", StatsAsync).WithTags("Stats").WithSummary("Dashboard metrics for the last 14 days");

        return app;
    }

    private static async Task<Ok<List<ExecutionDto>>> RecentAsync(FlowForgeDbContext db, CancellationToken ct, int limit = 15)
    {
        var rows = await db.Executions.AsNoTracking()
            .OrderByDescending(e => e.CreatedAt)
            .Take(Math.Clamp(limit, 1, 100))
            .Join(db.Workflows, e => e.WorkflowId, w => w.Id, (e, w) => new { Execution = e, w.Name })
            .ToListAsync(ct);
        return TypedResults.Ok(rows.Select(r => r.Execution.ToDto(r.Name)).ToList());
    }

    private static async Task<Results<Ok<ExecutionDetailDto>, NotFound>> GetAsync(Guid id, FlowForgeDbContext db, CancellationToken ct)
    {
        var execution = await db.Executions.AsNoTracking()
            .Include(e => e.Steps.OrderBy(s => s.Order))
            .FirstOrDefaultAsync(e => e.Id == id, ct);
        if (execution is null) return TypedResults.NotFound();

        var name = await db.Workflows.Where(w => w.Id == execution.WorkflowId).Select(w => w.Name).FirstOrDefaultAsync(ct);
        return TypedResults.Ok(new ExecutionDetailDto(
            execution.ToDto(name),
            Templates.ParseLoose(execution.InputJson),
            execution.Steps.Select(s => s.ToDto()).ToList()));
    }

    private static async Task<Results<Accepted<RunResponse>, NotFound<string>, Conflict<string>>> WebhookAsync(
        Guid id, HttpRequest request, FlowForgeDbContext db, ExecutionDispatcher dispatcher, CancellationToken ct)
    {
        var workflow = await db.Workflows.AsNoTracking().FirstOrDefaultAsync(w => w.Id == id, ct);
        if (workflow?.TriggerNode?.Type != NodeTypes.WebhookTrigger)
            return TypedResults.NotFound("No webhook workflow with that id.");
        if (!workflow.IsActive)
            return TypedResults.Conflict("The workflow is not active. Activate it in the editor first.");

        using var reader = new StreamReader(request.Body);
        var payload = Templates.ParseLoose(await reader.ReadToEndAsync(ct));

        var execution = await dispatcher.DispatchAsync(workflow, TriggerSources.Webhook, payload, ct);
        return TypedResults.Accepted($"/api/executions/{execution.Id}", new RunResponse(execution.Id));
    }

    private static async Task<Ok<StatsDto>> StatsAsync(FlowForgeDbContext db, CancellationToken ct)
    {
        const int days = 14;
        var since = DateTime.UtcNow.Date.AddDays(-(days - 1));

        var workflows = await db.Workflows.CountAsync(ct);
        var active = await db.Workflows.CountAsync(w => w.IsActive, ct);
        var total = await db.Executions.CountAsync(ct);
        var succeeded = await db.Executions.CountAsync(e => e.Status == ExecutionStatus.Succeeded, ct);
        var failed = await db.Executions.CountAsync(e => e.Status == ExecutionStatus.Failed, ct);

        var recent = await db.Executions.AsNoTracking()
            .Where(e => e.CreatedAt >= since)
            .Select(e => new { e.CreatedAt, e.Status, e.StartedAt, e.FinishedAt })
            .ToListAsync(ct);

        var daily = Enumerable.Range(0, days).Select(i => since.AddDays(i)).Select(day => new DailyStatDto(
            DateOnly.FromDateTime(day),
            recent.Count(r => r.CreatedAt.Date == day && r.Status == ExecutionStatus.Succeeded),
            recent.Count(r => r.CreatedAt.Date == day && r.Status == ExecutionStatus.Failed))).ToList();

        var durations = recent
            .Where(r => r is { StartedAt: not null, FinishedAt: not null })
            .Select(r => (r.FinishedAt!.Value - r.StartedAt!.Value).TotalMilliseconds)
            .ToList();

        var finished = succeeded + failed;
        return TypedResults.Ok(new StatsDto(
            workflows, active, total, succeeded, failed,
            finished == 0 ? 0 : Math.Round(succeeded * 100.0 / finished, 1),
            durations.Count == 0 ? null : Math.Round(durations.Average()),
            daily));
    }
}
