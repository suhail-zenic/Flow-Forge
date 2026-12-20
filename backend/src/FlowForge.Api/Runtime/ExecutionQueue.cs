using System.Text.Json.Nodes;
using System.Threading.Channels;
using FlowForge.Api.Realtime;
using FlowForge.Core.Domain;
using FlowForge.Infrastructure.Persistence;

namespace FlowForge.Api.Runtime;

/// <summary>In-process work queue. Executions are persisted before they are queued, so nothing is lost on restart.</summary>
public sealed class ExecutionQueue
{
    private readonly Channel<Guid> _channel = Channel.CreateUnbounded<Guid>(new UnboundedChannelOptions { SingleReader = true });

    public ValueTask EnqueueAsync(Guid executionId, CancellationToken cancellationToken = default) =>
        _channel.Writer.WriteAsync(executionId, cancellationToken);

    public IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAllAsync(cancellationToken);
}

/// <summary>Records a queued execution and hands it to the worker. Used by manual runs, webhooks and the scheduler.</summary>
public sealed class ExecutionDispatcher(FlowForgeDbContext db, ExecutionQueue queue, ExecutionNotifier notifier)
{
    public async Task<Execution> DispatchAsync(Workflow workflow, string trigger, JsonNode? input, CancellationToken cancellationToken)
    {
        var execution = new Execution
        {
            WorkflowId = workflow.Id,
            Trigger = trigger,
            InputJson = input?.ToJsonString(),
        };
        db.Executions.Add(execution);
        await db.SaveChangesAsync(cancellationToken);

        await notifier.ExecutionChangedAsync(execution, workflow.Name);
        await queue.EnqueueAsync(execution.Id, cancellationToken);
        return execution;
    }
}
