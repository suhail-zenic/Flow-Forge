using System.Text.Json;
using System.Text.Json.Nodes;
using Cronos;
using FlowForge.Core.Domain;
using FlowForge.Core.Engine;

namespace FlowForge.Core.Nodes;

public sealed class ManualTriggerNode : INodeExecutor
{
    public NodeDescriptor Descriptor { get; } = new(
        NodeTypes.ManualTrigger, "Manual Trigger", NodeCategory.Trigger,
        "Run the workflow on demand from the editor, with an optional JSON payload.",
        Icon: "play", Color: "#22c55e",
        Fields:
        [
            new("samplePayload", "Default payload", FieldKind.Json,
                Default: "{\n  \"customer\": \"Ada Lovelace\",\n  \"total\": 120\n}",
                Help: "Used when a run doesn't supply its own payload. Reference it as {{ trigger.customer }}."),
        ]);

    public Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken)
    {
        if (context.Data["trigger"] is null)
        {
            context.Data["trigger"] = Templates.ParseLoose(context.Raw("samplePayload")) ?? new JsonObject();
            context.Log("No payload supplied, using the default payload.");
        }
        return Task.FromResult(NodeResult.Ok(context.Data["trigger"]));
    }

    public IEnumerable<string> Validate(NodeDefinition node)
    {
        var payload = node.Config.GetValueOrDefault("samplePayload");
        if (string.IsNullOrWhiteSpace(payload)) yield break;

        string? error = null;
        try { JsonNode.Parse(payload); }
        catch (JsonException) { error = "Default payload must be valid JSON."; }
        if (error is not null) yield return error;
    }
}

public sealed class WebhookTriggerNode : INodeExecutor
{
    public NodeDescriptor Descriptor { get; } = new(
        NodeTypes.WebhookTrigger, "Webhook", NodeCategory.Trigger,
        "Run when an HTTP POST arrives at this workflow's webhook URL. The JSON body becomes {{ trigger }}.",
        Icon: "webhook", Color: "#a855f7",
        Fields: []);

    public Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken)
    {
        context.Data["trigger"] ??= new JsonObject();
        context.Log("Webhook payload received.");
        return Task.FromResult(NodeResult.Ok(context.Data["trigger"]));
    }
}

public sealed class ScheduleTriggerNode : INodeExecutor
{
    public NodeDescriptor Descriptor { get; } = new(
        NodeTypes.ScheduleTrigger, "Schedule", NodeCategory.Trigger,
        "Run on a cron schedule (UTC) while the workflow is active.",
        Icon: "clock", Color: "#f59e0b",
        Fields:
        [
            new("cron", "Cron expression", Required: true, Default: "0 9 * * *",
                Placeholder: "*/5 * * * *",
                Help: "Five fields: minute hour day-of-month month day-of-week. \"0 9 * * 1-5\" means weekdays at 09:00 UTC."),
        ]);

    public Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken)
    {
        context.Data["trigger"] ??= new JsonObject { ["firedAt"] = DateTime.UtcNow.ToString("O") };
        return Task.FromResult(NodeResult.Ok(context.Data["trigger"]));
    }

    public IEnumerable<string> Validate(NodeDefinition node)
    {
        var cron = node.Config.GetValueOrDefault("cron");
        if (string.IsNullOrWhiteSpace(cron) || TryParse(cron, out _)) return [];
        return [$"\"{cron}\" is not a valid cron expression."];
    }

    public static bool TryParse(string expression, out CronExpression? cron)
    {
        try
        {
            cron = CronExpression.Parse(expression.Trim());
            return true;
        }
        catch (CronFormatException)
        {
            cron = null;
            return false;
        }
    }
}
