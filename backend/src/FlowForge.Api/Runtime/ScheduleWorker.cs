using System.Text.Json.Nodes;
using FlowForge.Core.Domain;
using FlowForge.Core.Nodes;
using FlowForge.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowForge.Api.Runtime;

/// <summary>
/// Checks active scheduled workflows on a fixed tick. A workflow fires when its next cron occurrence
/// after the previous tick falls at or before now, so a slow tick never skips or double-fires a run.
/// </summary>
public sealed class ScheduleWorker(IServiceScopeFactory scopeFactory, ILogger<ScheduleWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var lastTick = DateTime.UtcNow;
        using var timer = new PeriodicTimer(Tick);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                var now = DateTime.UtcNow;
                try
                {
                    await FireDueWorkflowsAsync(lastTick, now, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Scheduler tick failed");
                }
                lastTick = now;
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host is shutting down.
        }
    }

    private async Task FireDueWorkflowsAsync(DateTime from, DateTime to, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FlowForgeDbContext>();
        var dispatcher = scope.ServiceProvider.GetRequiredService<ExecutionDispatcher>();

        var active = await db.Workflows.AsNoTracking().Where(w => w.IsActive).ToListAsync(cancellationToken);

        foreach (var workflow in active)
        {
            var trigger = workflow.TriggerNode;
            if (trigger?.Type != NodeTypes.ScheduleTrigger) continue;
            if (!ScheduleTriggerNode.TryParse(trigger.Config.GetValueOrDefault("cron") ?? "", out var cron) || cron is null) continue;

            var next = cron.GetNextOccurrence(from);
            if (next is null || next > to) continue;

            logger.LogInformation("Schedule fired for {Workflow} ({Cron})", workflow.Name, trigger.Config["cron"]);
            await dispatcher.DispatchAsync(workflow, TriggerSources.Schedule,
                new JsonObject { ["firedAt"] = next.Value.ToString("O") }, cancellationToken);
        }
    }
}
