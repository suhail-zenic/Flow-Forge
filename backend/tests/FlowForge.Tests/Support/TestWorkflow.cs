using System.Text.Json.Nodes;
using FlowForge.Core;
using FlowForge.Core.Domain;
using FlowForge.Core.Engine;
using Microsoft.Extensions.DependencyInjection;

namespace FlowForge.Tests.Support;

/// <summary>Fluent builder that keeps the graphs in the tests short and readable.</summary>
internal sealed class TestWorkflow
{
    public WorkflowDefinition Definition { get; } = new();

    public TestWorkflow Node(string id, string type, params (string Key, string Value)[] config)
    {
        Definition.Nodes.Add(new NodeDefinition
        {
            Id = id,
            Type = type,
            Label = id,
            Config = config.ToDictionary(c => c.Key, c => (string?)c.Value),
        });
        return this;
    }

    public TestWorkflow Edge(string source, string target, string? handle = null)
    {
        Definition.Edges.Add(new EdgeDefinition
        {
            Id = $"{source}->{target}:{handle}",
            Source = source,
            Target = target,
            SourceHandle = handle,
        });
        return this;
    }

    public static ServiceProvider Services() => new ServiceCollection()
        .AddLogging()
        .AddFlowForgeCore()
        .AddSingleton<INodeExecutor, ThrowingNode>()
        .BuildServiceProvider();
}

internal sealed class RecordingObserver : IExecutionObserver
{
    public List<ExecutionStep> Finished { get; } = [];
    public List<string> Started { get; } = [];

    public Task OnStepStartedAsync(ExecutionStep step, CancellationToken cancellationToken)
    {
        Started.Add(step.NodeId);
        return Task.CompletedTask;
    }

    public Task OnStepFinishedAsync(ExecutionStep step, CancellationToken cancellationToken)
    {
        Finished.Add(step);
        return Task.CompletedTask;
    }

    public StepStatus StatusOf(string nodeId) => Finished.Single(s => s.NodeId == nodeId).Status;
}

internal sealed class ThrowingNode : INodeExecutor
{
    public const string Type = "test.throw";

    public NodeDescriptor Descriptor { get; } =
        new(Type, "Throw", NodeCategory.Action, "Always fails.", "x", "#000", []);

    public Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("boom");
}

internal static class Json
{
    public static JsonObject Obj(string json) => JsonNode.Parse(json)!.AsObject();
}
