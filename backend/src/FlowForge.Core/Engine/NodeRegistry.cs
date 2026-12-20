namespace FlowForge.Core.Engine;

/// <summary>Looks up node executors by type. Every <see cref="INodeExecutor"/> registered in DI is picked up.</summary>
public sealed class NodeRegistry
{
    private readonly Dictionary<string, INodeExecutor> _executors;

    public NodeRegistry(IEnumerable<INodeExecutor> executors)
    {
        _executors = new Dictionary<string, INodeExecutor>(StringComparer.Ordinal);
        foreach (var executor in executors)
        {
            if (!_executors.TryAdd(executor.Descriptor.Type, executor))
                throw new InvalidOperationException($"Duplicate node type '{executor.Descriptor.Type}'.");
        }
    }

    public IEnumerable<NodeDescriptor> Descriptors =>
        _executors.Values.Select(e => e.Descriptor).OrderBy(d => d.Category).ThenBy(d => d.DisplayName);

    public INodeExecutor? Find(string type) => _executors.GetValueOrDefault(type);

    public INodeExecutor Get(string type) =>
        Find(type) ?? throw new InvalidOperationException($"Unknown node type '{type}'.");
}
