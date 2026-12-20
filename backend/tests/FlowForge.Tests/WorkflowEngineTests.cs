using System.Text.Json.Nodes;
using FlowForge.Core.Domain;
using FlowForge.Core.Engine;
using FlowForge.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace FlowForge.Tests;

public sealed class WorkflowEngineTests : IDisposable
{
    private readonly ServiceProvider _services = TestWorkflow.Services();
    private WorkflowEngine Engine => _services.GetRequiredService<WorkflowEngine>();

    public void Dispose() => _services.Dispose();

    /// <summary>trigger -> if (total > 100) -> vip | standard -> both join at "done".</summary>
    private static TestWorkflow OrderRouter() => new TestWorkflow()
        .Node("start", NodeTypes.ManualTrigger)
        .Node("check", NodeTypes.Condition, ("left", "{{ trigger.total }}"), ("operator", "greater_than"), ("right", "100"))
        .Node("vip", NodeTypes.Transform, ("data", """{ "tier": "vip", "customer": "{{ trigger.customer }}" }"""))
        .Node("standard", NodeTypes.Transform, ("data", """{ "tier": "standard" }"""))
        .Node("done", NodeTypes.Log, ("message", "done"))
        .Edge("start", "check")
        .Edge("check", "vip", "true")
        .Edge("check", "standard", "false")
        .Edge("vip", "done")
        .Edge("standard", "done");

    [Fact]
    public async Task Follows_true_branch_and_skips_false_branch()
    {
        var observer = new RecordingObserver();

        var result = await Engine.RunAsync(OrderRouter().Definition, Guid.NewGuid(),
            Json.Obj("""{ "customer": "Ada", "total": 250 }"""), observer);

        Assert.True(result.Succeeded);
        Assert.Equal(StepStatus.Succeeded, observer.StatusOf("vip"));
        Assert.Equal(StepStatus.Skipped, observer.StatusOf("standard"));
        Assert.Equal("Ada", result.Data["vip"]!["customer"]!.GetValue<string>());
    }

    [Fact]
    public async Task Follows_false_branch_when_condition_fails()
    {
        var observer = new RecordingObserver();

        var result = await Engine.RunAsync(OrderRouter().Definition, Guid.NewGuid(),
            Json.Obj("""{ "customer": "Bob", "total": 40 }"""), observer);

        Assert.True(result.Succeeded);
        Assert.Equal(StepStatus.Skipped, observer.StatusOf("vip"));
        Assert.Equal(StepStatus.Succeeded, observer.StatusOf("standard"));
    }

    [Fact]
    public async Task Node_where_branches_join_runs_exactly_once()
    {
        var observer = new RecordingObserver();

        await Engine.RunAsync(OrderRouter().Definition, Guid.NewGuid(), Json.Obj("""{ "total": 250 }"""), observer);

        Assert.Single(observer.Finished, s => s.NodeId == "done");
        Assert.Equal(StepStatus.Succeeded, observer.StatusOf("done"));
    }

    [Fact]
    public async Task Skips_propagate_down_an_inactive_branch()
    {
        var workflow = new TestWorkflow()
            .Node("start", NodeTypes.ManualTrigger)
            .Node("check", NodeTypes.Condition, ("left", "a"), ("operator", "equals"), ("right", "b"))
            .Node("one", NodeTypes.Log, ("message", "1"))
            .Node("two", NodeTypes.Log, ("message", "2"))
            .Edge("start", "check")
            .Edge("check", "one", "true")
            .Edge("one", "two");
        var observer = new RecordingObserver();

        var result = await Engine.RunAsync(workflow.Definition, Guid.NewGuid(), null, observer);

        Assert.True(result.Succeeded);
        Assert.Equal(StepStatus.Skipped, observer.StatusOf("one"));
        Assert.Equal(StepStatus.Skipped, observer.StatusOf("two"));
        Assert.DoesNotContain("one", observer.Started);
    }

    [Fact]
    public async Task First_failure_stops_the_run()
    {
        var workflow = new TestWorkflow()
            .Node("start", NodeTypes.ManualTrigger)
            .Node("explode", ThrowingNode.Type)
            .Node("after", NodeTypes.Log, ("message", "never"))
            .Edge("start", "explode")
            .Edge("explode", "after");
        var observer = new RecordingObserver();

        var result = await Engine.RunAsync(workflow.Definition, Guid.NewGuid(), null, observer);

        Assert.False(result.Succeeded);
        Assert.Contains("boom", result.Error);
        Assert.Equal(StepStatus.Failed, observer.StatusOf("explode"));
        Assert.DoesNotContain(observer.Finished, s => s.NodeId == "after");
    }

    [Fact]
    public async Task Manual_trigger_falls_back_to_its_default_payload()
    {
        var workflow = new TestWorkflow()
            .Node("start", NodeTypes.ManualTrigger, ("samplePayload", """{ "customer": "Grace" }"""))
            .Node("greet", NodeTypes.Transform, ("data", """{ "hello": "{{ start.customer }}" }"""))
            .Edge("start", "greet");

        var result = await Engine.RunAsync(workflow.Definition, Guid.NewGuid(), null, new RecordingObserver());

        Assert.Equal("Grace", result.Data["greet"]!["hello"]!.GetValue<string>());
    }

    [Fact]
    public async Task Steps_are_numbered_in_execution_order_and_capture_output()
    {
        var observer = new RecordingObserver();

        await Engine.RunAsync(OrderRouter().Definition, Guid.NewGuid(), Json.Obj("""{ "total": 1 }"""), observer);

        Assert.Equal(Enumerable.Range(0, observer.Finished.Count), observer.Finished.Select(s => s.Order));
        var check = observer.Finished.Single(s => s.NodeId == "check");
        Assert.False(JsonNode.Parse(check.OutputJson!)!["result"]!.GetValue<bool>());
        Assert.NotEmpty(check.Logs);
    }
}
