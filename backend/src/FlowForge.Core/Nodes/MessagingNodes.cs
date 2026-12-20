using System.Net.Mail;
using System.Text;
using System.Text.Json.Nodes;
using FlowForge.Core.Domain;
using FlowForge.Core.Engine;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FlowForge.Core.Nodes;

public sealed class LogNode(ILogger<LogNode> logger) : INodeExecutor
{
    public NodeDescriptor Descriptor { get; } = new(
        NodeTypes.Log, "Log", NodeCategory.Action,
        "Write a message to the execution log. Handy for debugging and auditing.",
        Icon: "scroll-text", Color: "#94a3b8",
        Fields:
        [
            new("message", "Message", FieldKind.TextArea, Required: true, Default: "Hello {{ trigger.customer }}!"),
            new("level", "Level", FieldKind.Select, Default: "info", Options: ["info", "warning", "error"]),
        ]);

    public Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var message = context.Get("message");
        var level = context.Get("level");
        context.Log($"{level.ToUpperInvariant()}: {message}");

        var logLevel = level switch { "error" => LogLevel.Error, "warning" => LogLevel.Warning, _ => LogLevel.Information };
#pragma warning disable CA2254 // The message is user-defined workflow content
        logger.Log(logLevel, "[workflow log] {Message}", message);
#pragma warning restore CA2254

        return Task.FromResult(NodeResult.Ok(new JsonObject { ["message"] = message, ["level"] = level }));
    }
}

/// <summary>Posts to a Slack, Discord or Microsoft Teams incoming webhook.</summary>
public sealed class ChatMessageNode(IHttpClientFactory httpClientFactory) : INodeExecutor
{
    public NodeDescriptor Descriptor { get; } = new(
        NodeTypes.ChatMessage, "Chat Message", NodeCategory.Action,
        "Send a message to a Slack, Discord or Microsoft Teams channel through an incoming webhook.",
        Icon: "message-square", Color: "#8b5cf6",
        Fields:
        [
            new("platform", "Platform", FieldKind.Select, Default: "slack", Options: ["slack", "discord", "teams"]),
            new("webhookUrl", "Webhook URL", FieldKind.Secret, Required: true, Placeholder: "https://hooks.slack.com/services/..."),
            new("text", "Message", FieldKind.TextArea, Required: true, Default: "New order from {{ trigger.customer }} :tada:"),
        ]);

    public async Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var platform = context.Get("platform");
        var text = context.Get("text");
        var payload = platform == "discord" ? new JsonObject { ["content"] = text } : new JsonObject { ["text"] = text };

        var client = httpClientFactory.CreateClient(HttpRequestNode.ClientName);
        using var content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(context.Get("webhookUrl"), content, cancellationToken);

        context.Log($"Posted to {platform}: {(int)response.StatusCode} {response.ReasonPhrase}");
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"{platform} webhook returned {(int)response.StatusCode} {response.ReasonPhrase}.");

        return NodeResult.Ok(new JsonObject { ["platform"] = platform, ["status"] = (int)response.StatusCode, ["text"] = text });
    }
}

public sealed class SmtpOptions
{
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string From { get; set; } = "flowforge@localhost";
}

/// <summary>Sends email over SMTP, or records it in the execution log when no SMTP host is configured.</summary>
public sealed class EmailNode(IOptions<SmtpOptions> options) : INodeExecutor
{
    public NodeDescriptor Descriptor { get; } = new(
        NodeTypes.Email, "Send Email", NodeCategory.Action,
        "Send an email over SMTP. Without SMTP settings it runs in simulation mode and logs the message instead.",
        Icon: "mail", Color: "#ef4444",
        Fields:
        [
            new("to", "To", Required: true, Placeholder: "team@example.com, {{ trigger.email }}"),
            new("subject", "Subject", Required: true, Default: "Order from {{ trigger.customer }}"),
            new("body", "Body", FieldKind.TextArea, Required: true, Default: "Total: {{ trigger.total }}"),
        ]);

    public async Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var smtp = options.Value;
        var to = context.Get("to");
        var subject = context.Get("subject");
        var body = context.Get("body");

        var recipients = to.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (recipients.Length == 0) throw new InvalidOperationException("At least one recipient is required.");

        var simulated = string.IsNullOrWhiteSpace(smtp.Host);
        if (simulated)
        {
            context.Log($"Simulation mode (no SMTP host configured). Email to {string.Join(", ", recipients)}: \"{subject}\"");
        }
        else
        {
            using var message = new MailMessage { From = new MailAddress(smtp.From), Subject = subject, Body = body };
            foreach (var recipient in recipients) message.To.Add(recipient);

            using var client = new SmtpClient(smtp.Host, smtp.Port) { EnableSsl = smtp.EnableSsl };
            if (!string.IsNullOrEmpty(smtp.Username))
                client.Credentials = new System.Net.NetworkCredential(smtp.Username, smtp.Password);

            await client.SendMailAsync(message, cancellationToken);
            context.Log($"Sent to {string.Join(", ", recipients)} through {smtp.Host}");
        }

        return NodeResult.Ok(new JsonObject
        {
            ["to"] = new JsonArray(recipients.Select(r => (JsonNode?)JsonValue.Create(r)).ToArray()),
            ["subject"] = subject,
            ["simulated"] = simulated,
        });
    }
}
