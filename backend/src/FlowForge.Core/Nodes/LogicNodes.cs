using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using FlowForge.Core.Domain;
using FlowForge.Core.Engine;

namespace FlowForge.Core.Nodes;

public sealed class ConditionNode : INodeExecutor
{
    public static readonly IReadOnlyList<string> Operators =
        ["equals", "not_equals", "contains", "not_contains", "greater_than", "less_than", "is_empty", "is_not_empty"];

    public NodeDescriptor Descriptor { get; } = new(
        NodeTypes.Condition, "If / Else", NodeCategory.Logic,
        "Route the flow down the true or false branch by comparing two values.",
        Icon: "git-branch", Color: "#ec4899",
        Fields:
        [
            new("left", "Value", Required: true, Placeholder: "{{ trigger.total }}"),
            new("operator", "Operator", FieldKind.Select, Default: "equals", Options: Operators),
            new("right", "Compare to", Placeholder: "100", Help: "Numbers are compared numerically, everything else as text."),
        ],
        Outputs: ["true", "false"]);

    public Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var left = context.Get("left");
        var op = context.Get("operator");
        var right = context.Get("right");

        var result = Evaluate(left, op, right);
        context.Log($"\"{left}\" {op} \"{right}\" is {result.ToString().ToLowerInvariant()}");

        var output = new JsonObject { ["result"] = result, ["left"] = left, ["operator"] = op, ["right"] = right };
        return Task.FromResult(new NodeResult(output, result ? "true" : "false"));
    }

    public static bool Evaluate(string left, string op, string right)
    {
        var numeric = TryNumber(left, out var l) & TryNumber(right, out var r);
        return op switch
        {
            "equals" => numeric ? l == r : string.Equals(left, right, StringComparison.Ordinal),
            "not_equals" => numeric ? l != r : !string.Equals(left, right, StringComparison.Ordinal),
            "contains" => left.Contains(right, StringComparison.OrdinalIgnoreCase),
            "not_contains" => !left.Contains(right, StringComparison.OrdinalIgnoreCase),
            "greater_than" => numeric ? l > r : string.CompareOrdinal(left, right) > 0,
            "less_than" => numeric ? l < r : string.CompareOrdinal(left, right) < 0,
            "is_empty" => string.IsNullOrWhiteSpace(left) || left is "[]" or "{}" or "null",
            "is_not_empty" => !(string.IsNullOrWhiteSpace(left) || left is "[]" or "{}" or "null"),
            _ => throw new InvalidOperationException($"Unknown operator '{op}'."),
        };
    }

    private static bool TryNumber(string value, out decimal number) =>
        decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number);
}

public sealed class TransformNode : INodeExecutor
{
    public NodeDescriptor Descriptor { get; } = new(
        NodeTypes.Transform, "Set Data", NodeCategory.Action,
        "Build a new JSON object from earlier data. Every string can contain {{ expressions }}.",
        Icon: "braces", Color: "#14b8a6",
        Fields:
        [
            new("data", "Output JSON", FieldKind.Json, Required: true,
                Default: "{\n  \"greeting\": \"Hello {{ trigger.customer }}\",\n  \"receivedAt\": \"{{ $now }}\"\n}",
                Help: "A value that is exactly one expression, like \"{{ http_1.body }}\", keeps its original type."),
        ]);

    public Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken)
    {
        JsonNode? template;
        try { template = JsonNode.Parse(context.Raw("data") ?? "{}"); }
        catch (JsonException ex) { throw new InvalidOperationException($"Output JSON is invalid: {ex.Message}"); }

        var output = Templates.RenderJson(template, context.Data);
        context.Log($"Produced {output?.GetValueKind().ToString().ToLowerInvariant() ?? "null"} output.");
        return Task.FromResult(NodeResult.Ok(output));
    }

    public IEnumerable<string> Validate(NodeDefinition node)
    {
        var data = node.Config.GetValueOrDefault("data");
        if (string.IsNullOrWhiteSpace(data)) return [];
        try { JsonNode.Parse(data); return []; }
        catch (JsonException) { return ["Output JSON must be valid JSON."]; }
    }
}

public sealed class DelayNode : INodeExecutor
{
    public const double MaxSeconds = 300;

    public NodeDescriptor Descriptor { get; } = new(
        NodeTypes.Delay, "Delay", NodeCategory.Logic,
        "Pause the workflow for a number of seconds (up to 5 minutes).",
        Icon: "timer", Color: "#64748b",
        Fields: [new("seconds", "Seconds", FieldKind.Number, Required: true, Default: "2")]);

    public async Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var seconds = ParseSeconds(context.Get("seconds"))
            ?? throw new InvalidOperationException($"Seconds must be a number between 0 and {MaxSeconds}.");

        context.Log($"Waiting {seconds:0.##}s");
        await Task.Delay(TimeSpan.FromSeconds(seconds), cancellationToken);
        return NodeResult.Ok(new JsonObject { ["waitedSeconds"] = seconds });
    }

    public IEnumerable<string> Validate(NodeDefinition node)
    {
        var raw = node.Config.GetValueOrDefault("seconds");
        if (string.IsNullOrWhiteSpace(raw) || raw.Contains("{{", StringComparison.Ordinal) || ParseSeconds(raw) is not null) return [];
        return [$"Seconds must be a number between 0 and {MaxSeconds}."];
    }

    private static double? ParseSeconds(string raw) =>
        double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var s) && s is >= 0 and <= MaxSeconds ? s : null;
}
