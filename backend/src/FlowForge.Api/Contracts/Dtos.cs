using System.Text.Json.Nodes;
using FlowForge.Core.Domain;
using FlowForge.Core.Engine;

namespace FlowForge.Api.Contracts;

public sealed record WorkflowSummaryDto(
    Guid Id, string Name, string? Description, bool IsActive, string? TriggerType, int NodeCount,
    DateTime UpdatedAt, int RunCount, ExecutionStatus? LastStatus, DateTime? LastRunAt);

public sealed record WorkflowDto(
    Guid Id, string Name, string? Description, bool IsActive, WorkflowDefinition Definition,
    DateTime CreatedAt, DateTime UpdatedAt);

public sealed record SaveWorkflowRequest(string Name, string? Description, bool IsActive, WorkflowDefinition? Definition);

public sealed record ValidationResultDto(bool IsValid, IReadOnlyList<ValidationIssue> Issues);

public sealed record RunResponse(Guid ExecutionId);

public sealed record ExecutionDto(
    Guid Id, Guid WorkflowId, string? WorkflowName, string Trigger, ExecutionStatus Status,
    DateTime CreatedAt, DateTime? StartedAt, DateTime? FinishedAt, long? DurationMs, string? Error);

public sealed record ExecutionDetailDto(ExecutionDto Execution, JsonNode? Input, IReadOnlyList<StepDto> Steps);

public sealed record StepDto(
    Guid Id, Guid ExecutionId, int Order, string NodeId, string NodeType, string? Label, StepStatus Status,
    DateTime StartedAt, DateTime? FinishedAt, long? DurationMs, JsonNode? Output, string? Error, IReadOnlyList<string> Logs);

public sealed record StatsDto(
    int Workflows, int ActiveWorkflows, int Executions, int Succeeded, int Failed,
    double SuccessRate, double? AvgDurationMs, IReadOnlyList<DailyStatDto> Daily);

public sealed record DailyStatDto(DateOnly Date, int Succeeded, int Failed);

public static class Mapping
{
    public static WorkflowDto ToDto(this Workflow w) =>
        new(w.Id, w.Name, w.Description, w.IsActive, w.Definition, w.CreatedAt, w.UpdatedAt);

    public static ExecutionDto ToDto(this Execution e, string? workflowName) =>
        new(e.Id, e.WorkflowId, workflowName, e.Trigger, e.Status, e.CreatedAt, e.StartedAt, e.FinishedAt, e.DurationMs, e.Error);

    public static StepDto ToDto(this ExecutionStep s) =>
        new(s.Id, s.ExecutionId, s.Order, s.NodeId, s.NodeType, s.Label, s.Status, s.StartedAt, s.FinishedAt,
            s.DurationMs, Templates.ParseLoose(s.OutputJson), s.Error, s.Logs);
}
