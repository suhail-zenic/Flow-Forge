namespace FlowForge.Core.Domain;

public enum ExecutionStatus { Queued, Running, Succeeded, Failed }

public enum StepStatus { Running, Succeeded, Failed, Skipped }

/// <summary>One run of a workflow, together with the per-node steps it produced.</summary>
public sealed class Execution
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WorkflowId { get; set; }

    /// <summary>What started the run: manual, webhook or schedule.</summary>
    public string Trigger { get; set; } = TriggerSources.Manual;

    public ExecutionStatus Status { get; set; } = ExecutionStatus.Queued;
    public string? InputJson { get; set; }
    public string? Error { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public List<ExecutionStep> Steps { get; set; } = [];

    public long? DurationMs => StartedAt is { } s && FinishedAt is { } f ? (long)(f - s).TotalMilliseconds : null;
}

public sealed class ExecutionStep
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ExecutionId { get; set; }
    public int Order { get; set; }
    public string NodeId { get; set; } = "";
    public string NodeType { get; set; } = "";
    public string? Label { get; set; }
    public StepStatus Status { get; set; }
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? FinishedAt { get; set; }
    public string? OutputJson { get; set; }
    public string? Error { get; set; }
    public List<string> Logs { get; set; } = [];

    public long? DurationMs => FinishedAt is { } f ? (long)(f - StartedAt).TotalMilliseconds : null;
}

public static class TriggerSources
{
    public const string Manual = "manual";
    public const string Webhook = "webhook";
    public const string Schedule = "schedule";
}
