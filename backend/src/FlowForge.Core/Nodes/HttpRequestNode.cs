using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FlowForge.Core.Domain;
using FlowForge.Core.Engine;

namespace FlowForge.Core.Nodes;

public sealed class HttpRequestNode(IHttpClientFactory httpClientFactory) : INodeExecutor
{
    public const string ClientName = "flowforge-http";
    private const int MaxBodyChars = 256 * 1024;

    public NodeDescriptor Descriptor { get; } = new(
        NodeTypes.HttpRequest, "HTTP Request", NodeCategory.Action,
        "Call any REST API. The response status, headers and parsed JSON body become this node's output.",
        Icon: "globe", Color: "#3b82f6",
        Fields:
        [
            new("method", "Method", FieldKind.Select, Default: "GET", Options: ["GET", "POST", "PUT", "PATCH", "DELETE"]),
            new("url", "URL", Required: true, Placeholder: "https://api.example.com/orders/{{ trigger.id }}"),
            new("headers", "Headers", FieldKind.Json, Placeholder: "{ \"Authorization\": \"Bearer ...\" }"),
            new("body", "Body", FieldKind.Json, Placeholder: "{ \"name\": \"{{ trigger.name }}\" }",
                Help: "JSON is sent as application/json. Anything else is sent as plain text."),
            new("failOnError", "Fail on non-2xx response", FieldKind.Select, Default: "true", Options: ["true", "false"]),
        ]);

    public async Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var url = context.Get("url").Trim();
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException($"'{url}' is not a valid http(s) URL.");

        var method = new HttpMethod(context.Get("method").ToUpperInvariant());
        using var request = new HttpRequestMessage(method, uri);

        var rawBody = context.Raw("body");
        if (!string.IsNullOrWhiteSpace(rawBody) && method != HttpMethod.Get)
        {
            request.Content = Templates.ParseLoose(rawBody) is JsonObject or JsonArray
                ? new StringContent(Templates.RenderJson(JsonNode.Parse(rawBody), context.Data)!.ToJsonString(), Encoding.UTF8, "application/json")
                : new StringContent(context.Get("body"), Encoding.UTF8, "text/plain");
        }

        foreach (var (name, value) in RenderHeaders(context))
        {
            if (request.Headers.TryAddWithoutValidation(name, value) || request.Content is null) continue;
            request.Content.Headers.Remove(name);
            request.Content.Headers.TryAddWithoutValidation(name, value);
        }

        context.Log($"{method} {uri}");
        var stopwatch = Stopwatch.StartNew();
        var client = httpClientFactory.CreateClient(ClientName);
        using var response = await client.SendAsync(request, cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        stopwatch.Stop();

        var status = (int)response.StatusCode;
        context.Log($"Response {status} {response.ReasonPhrase} in {stopwatch.ElapsedMilliseconds} ms ({text.Length:N0} chars)");

        var headers = new JsonObject();
        foreach (var header in response.Headers.Concat(response.Content.Headers))
            headers[header.Key.ToLowerInvariant()] = string.Join(", ", header.Value);

        var output = new JsonObject
        {
            ["status"] = status,
            ["ok"] = response.IsSuccessStatusCode,
            ["durationMs"] = stopwatch.ElapsedMilliseconds,
            ["headers"] = headers,
            ["body"] = text.Length > MaxBodyChars
                ? JsonValue.Create(text[..MaxBodyChars] + "…(truncated)")
                : Templates.ParseLoose(text),
        };

        if (!response.IsSuccessStatusCode && context.Get("failOnError") != "false")
            throw new HttpRequestException($"{method} {uri.Host} returned {status} {response.ReasonPhrase}.");

        return NodeResult.Ok(output);
    }

    private static IEnumerable<(string Name, string Value)> RenderHeaders(NodeContext context)
    {
        var raw = context.Raw("headers");
        if (string.IsNullOrWhiteSpace(raw)) yield break;

        if (Templates.RenderJson(JsonNode.Parse(raw), context.Data) is not JsonObject headers)
            throw new InvalidOperationException("Headers must be a JSON object.");

        foreach (var (name, value) in headers)
            yield return (name, Templates.Stringify(value));
    }

    public IEnumerable<string> Validate(NodeDefinition node)
    {
        var headers = node.Config.GetValueOrDefault("headers");
        if (string.IsNullOrWhiteSpace(headers)) return [];
        try
        {
            return JsonNode.Parse(headers) is JsonObject ? [] : ["Headers must be a JSON object."];
        }
        catch (JsonException)
        {
            return ["Headers must be valid JSON."];
        }
    }
}
