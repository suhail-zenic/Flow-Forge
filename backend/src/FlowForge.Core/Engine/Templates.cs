using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace FlowForge.Core.Engine;

/// <summary>
/// A small, safe template language: <c>{{ path.to.value }}</c> is resolved against execution data.
/// Paths support dots, array indexes (<c>items[0].name</c>) and <c>.length</c>, plus the built-ins
/// <c>$now</c> and <c>$uuid</c>. No code runs, so templates cannot escape the sandbox.
/// </summary>
public static partial class Templates
{
    [GeneratedRegex(@"\{\{\s*(.+?)\s*\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex Expression();

    /// <summary>Renders a template to a string. Objects and arrays are inlined as JSON.</summary>
    public static string Render(string? template, JsonObject data)
    {
        if (string.IsNullOrEmpty(template)) return "";
        return Expression().Replace(template, m => Stringify(Resolve(m.Groups[1].Value, data)));
    }

    /// <summary>
    /// Like <see cref="Render"/>, but a template that is exactly one expression keeps its JSON type,
    /// so <c>"{{ http_1.body }}"</c> yields the object itself rather than a string.
    /// </summary>
    public static JsonNode? Evaluate(string template, JsonObject data)
    {
        var match = Expression().Match(template);
        if (match.Success && match.Index == 0 && match.Length == template.Length)
            return Resolve(match.Groups[1].Value, data)?.DeepClone();

        return JsonValue.Create(Render(template, data));
    }

    /// <summary>Renders every string inside a JSON document, keeping the document's structure.</summary>
    public static JsonNode? RenderJson(JsonNode? template, JsonObject data) => template switch
    {
        null => null,
        JsonObject obj => new JsonObject(obj.Select(p =>
            new KeyValuePair<string, JsonNode?>(Render(p.Key, data), RenderJson(p.Value, data)))),
        JsonArray arr => new JsonArray(arr.Select(i => RenderJson(i, data)).ToArray()),
        JsonValue v when v.GetValueKind() == JsonValueKind.String => Evaluate(v.GetValue<string>(), data),
        _ => template.DeepClone(),
    };

    public static JsonNode? Resolve(string path, JsonObject data)
    {
        path = path.Trim();
        switch (path)
        {
            case "$now": return JsonValue.Create(DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            case "$uuid": return JsonValue.Create(Guid.NewGuid().ToString());
        }

        var segments = path.Replace("[", ".", StringComparison.Ordinal)
                           .Replace("]", "", StringComparison.Ordinal)
                           .Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        JsonNode? current = data;
        foreach (var segment in segments)
        {
            current = current switch
            {
                JsonObject obj => obj.TryGetPropertyValue(segment, out var value) ? value : null,
                JsonArray arr when segment == "length" => JsonValue.Create(arr.Count),
                JsonArray arr when int.TryParse(segment, NumberStyles.None, CultureInfo.InvariantCulture, out var i) && i < arr.Count => arr[i],
                JsonValue v when segment == "length" && v.GetValueKind() == JsonValueKind.String => JsonValue.Create(v.GetValue<string>().Length),
                _ => null,
            };
            if (current is null) return null;
        }
        return current;
    }

    public static string Stringify(JsonNode? node) => node switch
    {
        null => "",
        JsonValue v when v.GetValueKind() == JsonValueKind.String => v.GetValue<string>(),
        _ => node.ToJsonString(),
    };

    /// <summary>Parses text as JSON when it is JSON, otherwise wraps it as a JSON string.</summary>
    public static JsonNode? ParseLoose(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        try { return JsonNode.Parse(text); }
        catch (JsonException) { return JsonValue.Create(text); }
    }
}
