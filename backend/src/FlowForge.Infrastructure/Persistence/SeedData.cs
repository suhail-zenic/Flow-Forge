using FlowForge.Core.Domain;

namespace FlowForge.Infrastructure.Persistence;

/// <summary>Example workflows, so a fresh install shows something useful straight away.</summary>
internal static class SeedData
{
    public static IEnumerable<Workflow> Workflows()
    {
        yield return new Workflow
        {
            Name = "Order Router",
            Description = "Sends high-value orders down a VIP path with a welcome email; everything else is logged as standard.",
            Definition = Graph(
                [
                    Node("start", NodeTypes.ManualTrigger, "New order", 0, 160,
                        ("samplePayload", "{\n  \"customer\": \"Ada Lovelace\",\n  \"email\": \"ada@example.com\",\n  \"total\": 250\n}")),
                    Node("check", NodeTypes.Condition, "Total over 100?", 300, 160,
                        ("left", "{{ trigger.total }}"), ("operator", "greater_than"), ("right", "100")),
                    Node("vip", NodeTypes.Transform, "Build VIP profile", 600, 40,
                        ("data", "{\n  \"tier\": \"VIP\",\n  \"customer\": \"{{ trigger.customer }}\",\n  \"discount\": 15\n}")),
                    Node("standard", NodeTypes.Log, "Log standard order", 600, 290,
                        ("message", "Standard order from {{ trigger.customer }} ({{ trigger.total }})"), ("level", "info")),
                    Node("welcome", NodeTypes.Email, "Send VIP welcome", 900, 40,
                        ("to", "{{ trigger.email }}"),
                        ("subject", "Welcome to VIP, {{ vip.customer }}!"),
                        ("body", "Enjoy {{ vip.discount }}% off your next order.")),
                    Node("done", NodeTypes.Log, "Done", 1200, 160,
                        ("message", "Order from {{ trigger.customer }} processed at {{ $now }}"), ("level", "info")),
                ],
                [
                    Edge("start", "check"),
                    Edge("check", "vip", "true"),
                    Edge("check", "standard", "false"),
                    Edge("vip", "welcome"),
                    Edge("welcome", "done"),
                    Edge("standard", "done"),
                ]),
        };

        yield return new Workflow
        {
            Name = "GitHub Repo Pulse",
            Description = "Every morning, fetches live stats for a GitHub repository from the public API and logs a summary.",
            Definition = Graph(
                [
                    Node("start", NodeTypes.ScheduleTrigger, "Every day at 09:00", 0, 120, ("cron", "0 9 * * *")),
                    Node("fetch", NodeTypes.HttpRequest, "Fetch repository", 300, 120,
                        ("method", "GET"), ("url", "https://api.github.com/repos/dotnet/aspnetcore"), ("failOnError", "true")),
                    Node("summary", NodeTypes.Transform, "Summarise", 600, 120,
                        ("data", "{\n  \"repo\": \"{{ fetch.body.full_name }}\",\n  \"stars\": \"{{ fetch.body.stargazers_count }}\",\n  \"forks\": \"{{ fetch.body.forks_count }}\",\n  \"openIssues\": \"{{ fetch.body.open_issues_count }}\"\n}")),
                    Node("report", NodeTypes.Log, "Report", 900, 120,
                        ("message", "{{ summary.repo }}: {{ summary.stars }} stars, {{ summary.forks }} forks, {{ summary.openIssues }} open issues")),
                ],
                [Edge("start", "fetch"), Edge("fetch", "summary"), Edge("summary", "report")]),
        };

        yield return new Workflow
        {
            Name = "Incident Alert",
            Description = "Receives monitoring alerts over a webhook and pages on-call only for critical incidents.",
            Definition = Graph(
                [
                    Node("start", NodeTypes.WebhookTrigger, "Alert received", 0, 140),
                    Node("critical", NodeTypes.Condition, "Is it critical?", 300, 140,
                        ("left", "{{ trigger.severity }}"), ("operator", "equals"), ("right", "critical")),
                    Node("page", NodeTypes.Email, "Page on-call", 600, 30,
                        ("to", "oncall@example.com"),
                        ("subject", "[CRITICAL] {{ trigger.service }} is down"),
                        ("body", "{{ trigger.message }}")),
                    Node("ignore", NodeTypes.Log, "Log non-critical", 600, 260,
                        ("message", "Ignored {{ trigger.severity }} alert for {{ trigger.service }}"), ("level", "warning")),
                ],
                [Edge("start", "critical"), Edge("critical", "page", "true"), Edge("critical", "ignore", "false")]),
        };
    }

    private static WorkflowDefinition Graph(List<NodeDefinition> nodes, List<EdgeDefinition> edges) =>
        new() { Nodes = nodes, Edges = edges };

    private static NodeDefinition Node(string id, string type, string label, double x, double y, params (string Key, string Value)[] config) => new()
    {
        Id = id,
        Type = type,
        Label = label,
        Position = new NodePosition { X = x, Y = y },
        Config = config.ToDictionary(c => c.Key, c => (string?)c.Value),
    };

    private static EdgeDefinition Edge(string source, string target, string? handle = null) => new()
    {
        Id = $"e-{source}-{target}",
        Source = source,
        Target = target,
        SourceHandle = handle,
    };
}
