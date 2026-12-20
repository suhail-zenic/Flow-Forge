namespace FlowForge.Core.Engine;

public enum NodeCategory { Trigger, Action, Logic }

public enum FieldKind { Text, TextArea, Number, Select, Json, Secret }

/// <summary>Describes one configurable field of a node. The editor renders its forms from these.</summary>
public sealed record NodeField(
    string Key,
    string Label,
    FieldKind Kind = FieldKind.Text,
    bool Required = false,
    string? Default = null,
    string? Placeholder = null,
    string? Help = null,
    IReadOnlyList<string>? Options = null);

/// <summary>
/// Self-description of a node type: the API exposes these so the editor's palette and config
/// panels are entirely data-driven. Adding a node is one class on the server.
/// </summary>
public sealed record NodeDescriptor(
    string Type,
    string DisplayName,
    NodeCategory Category,
    string Description,
    string Icon,
    string Color,
    IReadOnlyList<NodeField> Fields,
    IReadOnlyList<string>? Outputs = null);
