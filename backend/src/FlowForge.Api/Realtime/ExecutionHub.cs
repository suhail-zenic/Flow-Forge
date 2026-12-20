using FlowForge.Api.Contracts;
using FlowForge.Core.Domain;
using Microsoft.AspNetCore.SignalR;

namespace FlowForge.Api.Realtime;

/// <summary>Strongly-typed client contract: the methods the browser listens for.</summary>
public interface IExecutionClient
{
    Task ExecutionUpdated(ExecutionDto execution);
    Task StepUpdated(StepDto step);
}

/// <summary>
/// Every client receives execution status changes (for the dashboard). Step-level events go only
/// to clients that opened the workflow in the editor.
/// </summary>
public sealed class ExecutionHub : Hub<IExecutionClient>
{
    public Task WatchWorkflow(Guid workflowId) => Groups.AddToGroupAsync(Context.ConnectionId, GroupFor(workflowId));

    public Task UnwatchWorkflow(Guid workflowId) => Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupFor(workflowId));

    internal static string GroupFor(Guid workflowId) => $"workflow:{workflowId}";
}

/// <summary>Pushes events to clients. Delivery is best effort: a failed broadcast never fails a run.</summary>
public sealed class ExecutionNotifier(IHubContext<ExecutionHub, IExecutionClient> hub, ILogger<ExecutionNotifier> logger)
{
    public Task ExecutionChangedAsync(Execution execution, string? workflowName) =>
        SafeAsync(() => hub.Clients.All.ExecutionUpdated(execution.ToDto(workflowName)));

    public Task StepChangedAsync(Guid workflowId, ExecutionStep step) =>
        SafeAsync(() => hub.Clients.Group(ExecutionHub.GroupFor(workflowId)).StepUpdated(step.ToDto()));

    private async Task SafeAsync(Func<Task> send)
    {
        try { await send(); }
        catch (Exception ex) { logger.LogWarning(ex, "Failed to broadcast execution event"); }
    }
}
