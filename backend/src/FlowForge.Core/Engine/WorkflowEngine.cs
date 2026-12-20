using System.Text.Json.Nodes;
using FlowForge.Core.Domain;
using Microsoft.Extensions.Logging;

namespace FlowForge.Core.Engine;

/// <summary>Receives step lifecycle events, for persistence and live streaming to clients.</summary>
public interface IExecutionObserver
{
    Task OnStepStartedAsync(ExecutionStep step, CancellationToken cancellationToken);
    Task OnStepFinishedAsync(ExecutionStep step, CancellationToken cancellationToken);
}

public sealed record EngineResult(bool Succeeded, string? Error, JsonObject Data);

/// <summary>
/// Executes a workflow graph.
/// <para>
/// Nodes run in topological order, and every edge gets a decision: <i>active</i> or <i>inactive</i>.
/// A node is scheduled once all of its incoming edges are decided. It runs if at least one of them
/// is active and is skipped otherwise; a skipped node marks all its outgoing edges inactive. This
/// handles if/else branches that join again downstream, with no special cases.
/// </para>
/// The first failing node stops the run.
/// </summary>
public sealed class WorkflowEngine(NodeRegistry registry, ILogger<WorkflowEngine> logger)
{
    public async Task<EngineResult> RunAsync(
        WorkflowDefinition definition,
        Guid executionId,
        JsonNode? input,
        IExecutionObserver observer,
        CancellationToken cancellationToken = default)
    {
        var nodes = definition.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        var incoming = nodes.Keys.ToDictionary(id => id, _ => new List<EdgeDefinition>(), StringComparer.Ordinal);
        var outgoing = nodes.Keys.ToDictionary(id => id, _ => new List<EdgeDefinition>(), StringComparer.Ordinal);
        foreach (var edge in definition.Edges.Where(e => nodes.ContainsKey(e.Source) && nodes.ContainsKey(e.Target)))
        {
            outgoing[edge.Source].Add(edge);
            incoming[edge.Target].Add(edge);
        }

        var edgeActive = new Dictionary<string, bool>(StringComparer.Ordinal);
        var data = new JsonObject { ["trigger"] = input?.DeepClone() };
        var ready = new Queue<NodeDefinition>(definition.Nodes.Where(n => incoming[n.Id].Count == 0));
        var order = 0;

        while (ready.TryDequeue(out var node))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var inbound = incoming[node.Id];
            var shouldRun = inbound.Count == 0
                ? NodeTypes.IsTrigger(node.Type)
                : inbound.Any(e => edgeActive[e.Id]);
            string? branch = null;

            if (shouldRun)
            {
                var step = await RunNodeAsync(node, executionId, order++, data, observer, cancellationToken);
                if (step.Status == StepStatus.Failed)
                {
                    logger.LogWarning("Execution {ExecutionId} failed at node {NodeId}: {Error}", executionId, node.Id, step.Error);
                    return new EngineResult(false, $"'{node.Label ?? node.Id}' failed: {step.Error}", data);
                }
                branch = step.Branch;
            }
            else if (inbound.Count > 0)
            {
                var skipped = NewStep(node, executionId, order++, StepStatus.Skipped);
                skipped.FinishedAt = skipped.StartedAt;
                await observer.OnStepFinishedAsync(skipped, cancellationToken);
            }

            foreach (var edge in outgoing[node.Id])
            {
                edgeActive[edge.Id] = shouldRun && (branch is null || edge.SourceHandle is null || edge.SourceHandle == branch);
                if (incoming[edge.Target].All(e => edgeActive.ContainsKey(e.Id)))
                    ready.Enqueue(nodes[edge.Target]);
            }
        }

        return new EngineResult(true, null, data);
    }

    private async Task<StepOutcome> RunNodeAsync(
        NodeDefinition node, Guid executionId, int order, JsonObject data,
        IExecutionObserver observer, CancellationToken cancellationToken)
    {
        var step = NewStep(node, executionId, order, StepStatus.Running);
        await observer.OnStepStartedAsync(step, cancellationToken);

        var executor = registry.Get(node.Type);
        var context = new NodeContext
        {
            Node = node,
            Config = WithDefaults(executor.Descriptor, node.Config),
            Data = data,
        };

        string? branch = null;
        try
        {
            var result = await executor.ExecuteAsync(context, cancellationToken);
            var output = result.Output is { Parent: not null } attached ? attached.DeepClone() : result.Output;
            data[node.Id] = output;
            step.OutputJson = output?.ToJsonString();
            step.Status = StepStatus.Succeeded;
            branch = result.Branch;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            step.Status = StepStatus.Failed;
            step.Error = ex.Message;
        }

        step.Logs = [.. context.Logs];
        step.FinishedAt = DateTime.UtcNow;
        await observer.OnStepFinishedAsync(step, cancellationToken);
        return new StepOutcome(step.Status, step.Error, branch);
    }

    private static ExecutionStep NewStep(NodeDefinition node, Guid executionId, int order, StepStatus status) => new()
    {
        ExecutionId = executionId,
        Order = order,
        NodeId = node.Id,
        NodeType = node.Type,
        Label = node.Label,
        Status = status,
        StartedAt = DateTime.UtcNow,
    };

    private static Dictionary<string, string?> WithDefaults(NodeDescriptor descriptor, Dictionary<string, string?> config)
    {
        var merged = descriptor.Fields.ToDictionary(f => f.Key, f => f.Default, StringComparer.Ordinal);
        foreach (var (key, value) in config)
            if (value is not null) merged[key] = value;
        return merged;
    }

    private sealed record StepOutcome(StepStatus Status, string? Error, string? Branch);
}
