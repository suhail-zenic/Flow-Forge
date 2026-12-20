using System.Text.Json.Nodes;
using FlowForge.Api.Contracts;
using FlowForge.Api.Runtime;
using FlowForge.Core.Domain;
using FlowForge.Core.Engine;
using FlowForge.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FlowForge.Api.Endpoints;

public static class WorkflowEndpoints
{
    public static IEndpointRouteBuilder MapWorkflowEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/workflows").WithTags("Workflows");

        group.MapGet("/", ListAsync).WithSummary("List workflows with their latest run status");
        group.MapGet("/{id:guid}", GetAsync).WithSummary("Get a workflow and its graph");
        group.MapPost("/", CreateAsync).WithSummary("Create a workflow");
        group.MapPut("/{id:guid}", UpdateAsync).WithSummary("Replace a workflow");
        group.MapDelete("/{id:guid}", DeleteAsync).WithSummary("Delete a workflow and its run history");
        group.MapPost("/{id:guid}/duplicate", DuplicateAsync).WithSummary("Copy a workflow");
        group.MapPost("/validate", Validate).WithSummary("Validate a graph without saving it");
        group.MapPost("/{id:guid}/run", RunAsync).WithSummary("Queue a manual run with an optional JSON payload");
        group.MapGet("/{id:guid}/executions", ExecutionsAsync).WithSummary("Run history of one workflow");

        return app;
    }

    private static async Task<Ok<List<WorkflowSummaryDto>>> ListAsync(FlowForgeDbContext db, CancellationToken ct)
    {
        var workflows = await db.Workflows.AsNoTracking().OrderByDescending(w => w.UpdatedAt).ToListAsync(ct);

        var runCounts = await db.Executions
            .GroupBy(e => e.WorkflowId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        var latest = (await db.Executions.AsNoTracking()
                .OrderByDescending(e => e.CreatedAt)
                .Select(e => new { e.WorkflowId, e.Status, e.CreatedAt })
                .Take(1000)
                .ToListAsync(ct))
            .DistinctBy(e => e.WorkflowId)
            .ToDictionary(e => e.WorkflowId);

        return TypedResults.Ok(workflows.Select(w =>
        {
            var last = latest.GetValueOrDefault(w.Id);
            return new WorkflowSummaryDto(w.Id, w.Name, w.Description, w.IsActive, w.TriggerNode?.Type,
                w.Definition.Nodes.Count, w.UpdatedAt, runCounts.GetValueOrDefault(w.Id), last?.Status, last?.CreatedAt);
        }).ToList());
    }

    private static async Task<Results<Ok<WorkflowDto>, NotFound>> GetAsync(Guid id, FlowForgeDbContext db, CancellationToken ct) =>
        await db.Workflows.AsNoTracking().FirstOrDefaultAsync(w => w.Id == id, ct) is { } workflow
            ? TypedResults.Ok(workflow.ToDto())
            : TypedResults.NotFound();

    private static async Task<Results<Created<WorkflowDto>, BadRequest<ValidationResultDto>>> CreateAsync(
        SaveWorkflowRequest request, FlowForgeDbContext db, WorkflowValidator validator, CancellationToken ct)
    {
        var workflow = new Workflow();
        if (Apply(workflow, request, validator) is { } invalid) return TypedResults.BadRequest(invalid);

        db.Workflows.Add(workflow);
        await db.SaveChangesAsync(ct);
        return TypedResults.Created($"/api/workflows/{workflow.Id}", workflow.ToDto());
    }

    private static async Task<Results<Ok<WorkflowDto>, NotFound, BadRequest<ValidationResultDto>>> UpdateAsync(
        Guid id, SaveWorkflowRequest request, FlowForgeDbContext db, WorkflowValidator validator, CancellationToken ct)
    {
        var workflow = await db.Workflows.FirstOrDefaultAsync(w => w.Id == id, ct);
        if (workflow is null) return TypedResults.NotFound();
        if (Apply(workflow, request, validator) is { } invalid) return TypedResults.BadRequest(invalid);

        workflow.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(workflow.ToDto());
    }

    private static async Task<Results<NoContent, NotFound>> DeleteAsync(Guid id, FlowForgeDbContext db, CancellationToken ct)
    {
        var deleted = await db.Workflows.Where(w => w.Id == id).ExecuteDeleteAsync(ct);
        return deleted == 0 ? TypedResults.NotFound() : TypedResults.NoContent();
    }

    private static async Task<Results<Created<WorkflowDto>, NotFound>> DuplicateAsync(Guid id, FlowForgeDbContext db, CancellationToken ct)
    {
        var source = await db.Workflows.AsNoTracking().FirstOrDefaultAsync(w => w.Id == id, ct);
        if (source is null) return TypedResults.NotFound();

        var copy = new Workflow
        {
            Name = $"{source.Name} (copy)",
            Description = source.Description,
            Definition = source.Definition,
            IsActive = false,
        };
        db.Workflows.Add(copy);
        await db.SaveChangesAsync(ct);
        return TypedResults.Created($"/api/workflows/{copy.Id}", copy.ToDto());
    }

    private static Ok<ValidationResultDto> Validate(WorkflowDefinition definition, WorkflowValidator validator)
    {
        var issues = validator.Validate(definition);
        return TypedResults.Ok(new ValidationResultDto(issues.All(i => i.Severity != IssueSeverity.Error), issues));
    }

    private static async Task<Results<Accepted<RunResponse>, NotFound, BadRequest<ValidationResultDto>>> RunAsync(
        Guid id, [FromBody] JsonNode? payload, FlowForgeDbContext db, WorkflowValidator validator,
        ExecutionDispatcher dispatcher, CancellationToken ct)
    {
        var workflow = await db.Workflows.AsNoTracking().FirstOrDefaultAsync(w => w.Id == id, ct);
        if (workflow is null) return TypedResults.NotFound();

        var issues = validator.Validate(workflow.Definition);
        if (issues.Any(i => i.Severity == IssueSeverity.Error))
            return TypedResults.BadRequest(new ValidationResultDto(false, issues));

        var execution = await dispatcher.DispatchAsync(workflow, TriggerSources.Manual, payload, ct);
        return TypedResults.Accepted($"/api/executions/{execution.Id}", new RunResponse(execution.Id));
    }

    private static async Task<Ok<List<ExecutionDto>>> ExecutionsAsync(
        Guid id, FlowForgeDbContext db, CancellationToken ct, int limit = 30)
    {
        var name = await db.Workflows.Where(w => w.Id == id).Select(w => w.Name).FirstOrDefaultAsync(ct);
        var executions = await db.Executions.AsNoTracking()
            .Where(e => e.WorkflowId == id)
            .OrderByDescending(e => e.CreatedAt)
            .Take(Math.Clamp(limit, 1, 200))
            .ToListAsync(ct);
        return TypedResults.Ok(executions.Select(e => e.ToDto(name)).ToList());
    }

    /// <summary>Copies the request onto the entity. Returns validation problems, or null when it is fine to save.</summary>
    private static ValidationResultDto? Apply(Workflow workflow, SaveWorkflowRequest request, WorkflowValidator validator)
    {
        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 200)
            return new ValidationResultDto(false, [new(IssueSeverity.Error, "Name is required and must be at most 200 characters.")]);

        var definition = request.Definition ?? new WorkflowDefinition();

        // Drafts may be saved incomplete, but only a valid workflow can be switched on.
        if (request.IsActive)
        {
            var issues = validator.Validate(definition);
            if (issues.Any(i => i.Severity == IssueSeverity.Error)) return new ValidationResultDto(false, issues);
        }

        workflow.Name = name;
        workflow.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        workflow.IsActive = request.IsActive;
        workflow.Definition = definition;
        return null;
    }
}
