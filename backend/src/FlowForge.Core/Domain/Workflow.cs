namespace FlowForge.Core.Domain;

/// <summary>A user-defined automation: a directed acyclic graph of nodes connected by edges.</summary>
public sealed class Workflow
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Untitled workflow";
    public string? Description { get; set; }

    /// <summary>Active workflows respond to webhooks and schedules. Manual runs work either way.</summary>
    public bool IsActive { get; set; }

    public WorkflowDefinition Definition { get; set; } = new();
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public NodeDefinition? TriggerNode =>
        Definition.Nodes.FirstOrDefault(n => n.Type.StartsWith(NodeTypes.TriggerPrefix, StringComparison.Ordinal));
}

public sealed class WorkflowDefinition
{
    public List<NodeDefinition> Nodes { get; set; } = [];
    public List<EdgeDefinition> Edges { get; set; } = [];
}

public sealed class NodeDefinition
{
    /// <summary>Stable id, also the name used to reference this node's output in templates: <c>{{ http_1.body }}</c>.</summary>
    public string Id { get; set; } = "";
    public string Type { get; set; } = "";
    public string? Label { get; set; }
    public Dictionary<string, string?> Config { get; set; } = [];
    public NodePosition Position { get; set; } = new();
}

public sealed class NodePosition
{
    public double X { get; set; }
    public double Y { get; set; }
}

public sealed class EdgeDefinition
{
    public string Id { get; set; } = "";
    public string Source { get; set; } = "";
    public string Target { get; set; } = "";

    /// <summary>For branching nodes, the output port this edge leaves from (e.g. "true" / "false").</summary>
    public string? SourceHandle { get; set; }
}
