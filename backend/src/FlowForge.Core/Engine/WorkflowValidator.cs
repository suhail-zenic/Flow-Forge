using FlowForge.Core.Domain;

namespace FlowForge.Core.Engine;

public enum IssueSeverity { Error, Warning }

public sealed record ValidationIssue(IssueSeverity Severity, string Message, string? NodeId = null);

/// <summary>Static checks run before a workflow can be activated or executed.</summary>
public sealed class WorkflowValidator(NodeRegistry registry)
{
    public IReadOnlyList<ValidationIssue> Validate(WorkflowDefinition definition)
    {
        var issues = new List<ValidationIssue>();
        void Error(string message, string? nodeId = null) => issues.Add(new(IssueSeverity.Error, message, nodeId));
        void Warn(string message, string? nodeId = null) => issues.Add(new(IssueSeverity.Warning, message, nodeId));

        if (definition.Nodes.Count == 0)
        {
            Error("The workflow has no nodes.");
            return issues;
        }

        var nodes = new Dictionary<string, NodeDefinition>(StringComparer.Ordinal);
        foreach (var node in definition.Nodes)
        {
            if (string.IsNullOrWhiteSpace(node.Id)) { Error("A node is missing its id."); continue; }
            if (!nodes.TryAdd(node.Id, node)) Error($"Duplicate node id '{node.Id}'.", node.Id);
        }

        var triggers = nodes.Values.Where(n => NodeTypes.IsTrigger(n.Type)).ToList();
        if (triggers.Count == 0) Error("Add a trigger node to start the workflow.");
        if (triggers.Count > 1) Error("A workflow can only have one trigger.", triggers[1].Id);

        foreach (var node in nodes.Values)
        {
            var name = node.Label ?? node.Id;
            var executor = registry.Find(node.Type);
            if (executor is null) { Error($"'{name}' has unknown type '{node.Type}'.", node.Id); continue; }

            foreach (var field in executor.Descriptor.Fields.Where(f => f.Required))
            {
                var value = node.Config.GetValueOrDefault(field.Key) ?? field.Default;
                if (string.IsNullOrWhiteSpace(value)) Error($"'{name}': {field.Label} is required.", node.Id);
            }
            foreach (var message in executor.Validate(node)) Error($"'{name}': {message}", node.Id);
        }

        foreach (var edge in definition.Edges)
        {
            if (!nodes.TryGetValue(edge.Source, out var source) || !nodes.ContainsKey(edge.Target))
            {
                Error($"Connection '{edge.Id}' points to a node that does not exist.");
                continue;
            }
            if (NodeTypes.IsTrigger(nodes[edge.Target].Type)) Error("Triggers cannot have incoming connections.", edge.Target);
            if (edge.Source == edge.Target) Error("A node cannot connect to itself.", edge.Source);

            var outputs = registry.Find(source.Type)?.Descriptor.Outputs;
            if (outputs is { Count: > 0 } && (edge.SourceHandle is null || !outputs.Contains(edge.SourceHandle)))
                Error($"Connection from '{source.Label ?? source.Id}' must leave from one of: {string.Join(", ", outputs)}.", source.Id);
        }

        if (issues.Any(i => i.Severity == IssueSeverity.Error)) return issues;

        if (GraphAnalysis.HasCycle(definition))
            Error("The workflow contains a loop. Connections must flow in one direction.");
        else if (triggers.Count == 1)
        {
            var reachable = GraphAnalysis.ReachableFrom(definition, triggers[0].Id);
            foreach (var node in nodes.Values.Where(n => !reachable.Contains(n.Id)))
                Warn($"'{node.Label ?? node.Id}' is not connected to the trigger and will never run.", node.Id);
        }

        return issues;
    }
}

internal static class GraphAnalysis
{
    /// <summary>Kahn's algorithm: if a topological order cannot consume every node, there is a cycle.</summary>
    public static bool HasCycle(WorkflowDefinition definition)
    {
        var inDegree = definition.Nodes.ToDictionary(n => n.Id, _ => 0);
        foreach (var e in definition.Edges) inDegree[e.Target]++;

        var queue = new Queue<string>(inDegree.Where(kv => kv.Value == 0).Select(kv => kv.Key));
        var visited = 0;
        while (queue.TryDequeue(out var id))
        {
            visited++;
            foreach (var e in definition.Edges.Where(e => e.Source == id))
                if (--inDegree[e.Target] == 0) queue.Enqueue(e.Target);
        }
        return visited != inDegree.Count;
    }

    public static HashSet<string> ReachableFrom(WorkflowDefinition definition, string start)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal) { start };
        var stack = new Stack<string>([start]);
        while (stack.TryPop(out var id))
            foreach (var e in definition.Edges.Where(e => e.Source == id))
                if (seen.Add(e.Target)) stack.Push(e.Target);
        return seen;
    }
}
