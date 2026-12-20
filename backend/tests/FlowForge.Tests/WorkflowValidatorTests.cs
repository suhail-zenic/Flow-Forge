using FlowForge.Core.Domain;
using FlowForge.Core.Engine;
using FlowForge.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace FlowForge.Tests;

public sealed class WorkflowValidatorTests : IDisposable
{
    private readonly ServiceProvider _services = TestWorkflow.Services();
    private WorkflowValidator Validator => _services.GetRequiredService<WorkflowValidator>();

    public void Dispose() => _services.Dispose();

    private IReadOnlyList<ValidationIssue> Errors(TestWorkflow w) =>
        Validator.Validate(w.Definition).Where(i => i.Severity == IssueSeverity.Error).ToList();

    [Fact]
    public void Valid_workflow_has_no_issues()
    {
        var workflow = new TestWorkflow()
            .Node("start", NodeTypes.ManualTrigger)
            .Node("log", NodeTypes.Log, ("message", "hi"))
            .Edge("start", "log");

        Assert.Empty(Validator.Validate(workflow.Definition));
    }

    [Fact]
    public void Requires_exactly_one_trigger()
    {
        Assert.Contains(Errors(new TestWorkflow().Node("log", NodeTypes.Log, ("message", "x"))),
            i => i.Message.Contains("trigger"));

        Assert.Contains(Errors(new TestWorkflow().Node("a", NodeTypes.ManualTrigger).Node("b", NodeTypes.WebhookTrigger)),
            i => i.Message.Contains("only have one trigger"));
    }

    [Fact]
    public void Detects_cycles()
    {
        var workflow = new TestWorkflow()
            .Node("start", NodeTypes.ManualTrigger)
            .Node("a", NodeTypes.Log, ("message", "a"))
            .Node("b", NodeTypes.Log, ("message", "b"))
            .Edge("start", "a").Edge("a", "b").Edge("b", "a");

        Assert.Contains(Errors(workflow), i => i.Message.Contains("loop"));
    }

    [Fact]
    public void Reports_missing_required_fields_and_bad_config()
    {
        var workflow = new TestWorkflow()
            .Node("start", NodeTypes.ScheduleTrigger, ("cron", "not a cron"))
            .Node("http", NodeTypes.HttpRequest, ("url", ""))
            .Edge("start", "http");

        var errors = Errors(workflow);

        Assert.Contains(errors, i => i.NodeId == "http" && i.Message.Contains("URL is required"));
        Assert.Contains(errors, i => i.NodeId == "start" && i.Message.Contains("cron"));
    }

    [Fact]
    public void Branch_connections_must_use_a_named_output()
    {
        var workflow = new TestWorkflow()
            .Node("start", NodeTypes.ManualTrigger)
            .Node("if", NodeTypes.Condition, ("left", "1"))
            .Node("log", NodeTypes.Log, ("message", "x"))
            .Edge("start", "if")
            .Edge("if", "log");

        Assert.Contains(Errors(workflow), i => i.NodeId == "if" && i.Message.Contains("true, false"));
    }

    [Fact]
    public void Warns_about_unreachable_nodes()
    {
        var workflow = new TestWorkflow()
            .Node("start", NodeTypes.ManualTrigger)
            .Node("orphan", NodeTypes.Log, ("message", "x"));

        var issue = Assert.Single(Validator.Validate(workflow.Definition));
        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Equal("orphan", issue.NodeId);
    }
}
