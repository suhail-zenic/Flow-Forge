using FlowForge.Api.Realtime;
using FlowForge.Core.Domain;
using FlowForge.Core.Engine;
using FlowForge.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowForge.Api.Runtime;

/// <summary>Takes executions off the queue and runs them, up to <see cref="MaxConcurrency"/> at a time.</summary>
public sealed class ExecutionWorker(
    ExecutionQueue queue,
    IServiceScopeFactory scopeFactory,
    ILogger<ExecutionWorker> logger) : BackgroundService
{
    public const int MaxConcurrency = 4;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RecoverAsync(stoppingToken);

        try
        {
            await Parallel.ForEachAsync(
                queue.ReadAllAsync(stoppingToken),
                new ParallelOptions { MaxDegreeOfParallelism = MaxConcurrency, CancellationToken = stoppingToken },
                async (executionId, ct) => await RunAsync(executionId, ct));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host is shutting down.
        }
    }

    private async Task RunAsync(Guid executionId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FlowForgeDbContext>();
        var engine = scope.ServiceProvider.GetRequiredService<WorkflowEngine>();
        var notifier = scope.ServiceProvider.GetRequiredService<ExecutionNotifier>();

        var execution = await db.Executions.FirstOrDefaultAsync(e => e.Id == executionId, cancellationToken);
        if (execution is not { Status: ExecutionStatus.Queued }) return;

        var workflow = await db.Workflows.AsNoTracking().FirstOrDefaultAsync(w => w.Id == execution.WorkflowId, cancellationToken);

        execution.Status = ExecutionStatus.Running;
        execution.StartedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await notifier.ExecutionChangedAsync(execution, workflow?.Name);

        try
        {
            if (workflow is null) throw new InvalidOperationException("The workflow no longer exists.");

            var observer = new PersistingObserver(db, notifier, workflow.Id);
            var input = Templates.ParseLoose(execution.InputJson);
            var result = await engine.RunAsync(workflow.Definition, execution.Id, input, observer, cancellationToken);

            execution.Status = result.Succeeded ? ExecutionStatus.Succeeded : ExecutionStatus.Failed;
            execution.Error = result.Error;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            execution.Status = ExecutionStatus.Failed;
            execution.Error = "Cancelled because the server shut down.";
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Execution {ExecutionId} crashed", executionId);
            execution.Status = ExecutionStatus.Failed;
            execution.Error = ex.Message;
        }

        execution.FinishedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(CancellationToken.None);
        await notifier.ExecutionChangedAsync(execution, workflow?.Name);
        logger.LogInformation("Execution {ExecutionId} of {Workflow} finished: {Status} in {Duration} ms",
            execution.Id, workflow?.Name, execution.Status, execution.DurationMs);
    }

    /// <summary>After a restart, fail runs that were cut off and requeue runs that never started.</summary>
    private async Task RecoverAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FlowForgeDbContext>();

        var unfinished = await db.Executions
            .Where(e => e.Status == ExecutionStatus.Running || e.Status == ExecutionStatus.Queued)
            .ToListAsync(cancellationToken);

        foreach (var execution in unfinished.Where(e => e.Status == ExecutionStatus.Running))
        {
            execution.Status = ExecutionStatus.Failed;
            execution.Error = "Interrupted by a server restart.";
            execution.FinishedAt = DateTime.UtcNow;
        }
        await db.SaveChangesAsync(cancellationToken);

        foreach (var execution in unfinished.Where(e => e.Status == ExecutionStatus.Queued).OrderBy(e => e.CreatedAt))
            await queue.EnqueueAsync(execution.Id, cancellationToken);

        if (unfinished.Count > 0)
            logger.LogInformation("Recovered {Count} unfinished executions", unfinished.Count);
    }
}

/// <summary>Saves each step as it changes and streams it to the editor.</summary>
internal sealed class PersistingObserver(FlowForgeDbContext db, ExecutionNotifier notifier, Guid workflowId) : IExecutionObserver
{
    public async Task OnStepStartedAsync(ExecutionStep step, CancellationToken cancellationToken)
    {
        db.ExecutionSteps.Add(step);
        await db.SaveChangesAsync(cancellationToken);
        await notifier.StepChangedAsync(workflowId, step);
    }

    public async Task OnStepFinishedAsync(ExecutionStep step, CancellationToken cancellationToken)
    {
        if (db.Entry(step).State == EntityState.Detached) db.ExecutionSteps.Add(step);
        await db.SaveChangesAsync(cancellationToken);
        await notifier.StepChangedAsync(workflowId, step);
    }
}
