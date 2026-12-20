using System.Text.Json.Nodes;
using FlowForge.Core.Domain;

namespace FlowForge.Core.Engine;

/// <summary>A pluggable unit of work. Implementations are discovered through DI.</summary>
public interface INodeExecutor
{
    NodeDescriptor Descriptor { get; }

    Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken);

    /// <summary>Extra node-specific validation, beyond required fields.</summary>
    IEnumerable<string> Validate(NodeDefinition node) => [];
}

/// <summary>The result of running a node.</summary>
/// <param name="Output">Stored under the node id and available to downstream templates.</param>
/// <param name="Branch">For branching nodes, the output port to follow; null follows every edge.</param>
public sealed record NodeResult(JsonNode? Output, string? Branch = null)
{
    public static NodeResult Ok(JsonNode? output) => new(output);
}

/// <summary>Everything a node needs at run time: its config, upstream data and a logger.</summary>
public sealed class NodeContext
{
    private readonly List<string> _logs = [];

    public required NodeDefinition Node { get; init; }

    /// <summary>Raw (un-rendered) config, with descriptor defaults applied.</summary>
    public required IReadOnlyDictionary<string, string?> Config { get; init; }

    /// <summary>Execution data: <c>trigger</c> plus the output of every node that has run, by node id.</summary>
    public required JsonObject Data { get; init; }

    public IReadOnlyList<string> Logs => _logs;

    public void Log(string message) => _logs.Add($"[{DateTime.UtcNow:HH:mm:ss.fff}] {message}");

    /// <summary>The config value with every <c>{{ expression }}</c> replaced.</summary>
    public string Get(string key) => Templates.Render(Config.GetValueOrDefault(key), Data);

    public string? Raw(string key) => Config.GetValueOrDefault(key);
}
