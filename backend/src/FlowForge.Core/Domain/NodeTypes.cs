namespace FlowForge.Core.Domain;

/// <summary>Built-in node type identifiers. The prefix tells the node's category.</summary>
public static class NodeTypes
{
    public const string TriggerPrefix = "trigger.";

    public const string ManualTrigger = "trigger.manual";
    public const string WebhookTrigger = "trigger.webhook";
    public const string ScheduleTrigger = "trigger.schedule";

    public const string HttpRequest = "action.http";
    public const string Transform = "action.transform";
    public const string Log = "action.log";
    public const string ChatMessage = "action.chat";
    public const string Email = "action.email";

    public const string Condition = "logic.condition";
    public const string Delay = "logic.delay";

    public static bool IsTrigger(string type) => type.StartsWith(TriggerPrefix, StringComparison.Ordinal);
}
