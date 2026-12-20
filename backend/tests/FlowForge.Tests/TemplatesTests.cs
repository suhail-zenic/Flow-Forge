using System.Text.Json;
using System.Text.Json.Nodes;
using FlowForge.Core.Engine;
using FlowForge.Tests.Support;

namespace FlowForge.Tests;

public sealed class TemplatesTests
{
    private static readonly JsonObject Data = Json.Obj("""
        {
          "trigger": { "customer": "Ada", "total": 120, "items": [ { "sku": "A-1" }, { "sku": "B-2" } ] },
          "http_1": { "status": 200, "body": { "stars": 42 } }
        }
        """);

    [Theory]
    [InlineData("Hello {{ trigger.customer }}!", "Hello Ada!")]
    [InlineData("{{trigger.total}}", "120")]
    [InlineData("{{ trigger.items[1].sku }}", "B-2")]
    [InlineData("{{ trigger.items.length }} items", "2 items")]
    [InlineData("{{ http_1.body.stars }} stars", "42 stars")]
    [InlineData("missing: [{{ trigger.nope.deeper }}]", "missing: []")]
    [InlineData("no expressions", "no expressions")]
    public void Render_resolves_paths(string template, string expected) =>
        Assert.Equal(expected, Templates.Render(template, Data));

    [Fact]
    public void Render_inlines_objects_as_json() =>
        Assert.Equal("""{"stars":42}""", Templates.Render("{{ http_1.body }}", Data));

    [Fact]
    public void Evaluate_keeps_type_of_single_expression()
    {
        var node = Templates.Evaluate("{{ trigger.items }}", Data);

        Assert.IsType<JsonArray>(node);
        Assert.Null(node!.Parent);
    }

    [Fact]
    public void RenderJson_preserves_structure_and_types()
    {
        var template = JsonNode.Parse("""{ "name": "{{ trigger.customer }}", "total": "{{ trigger.total }}", "fixed": 7, "list": ["{{ http_1.status }}"] }""");

        var result = Templates.RenderJson(template, Data)!;

        Assert.Equal("Ada", result["name"]!.GetValue<string>());
        Assert.Equal(JsonValueKind.Number, result["total"]!.GetValueKind());
        Assert.Equal(7, result["fixed"]!.GetValue<int>());
        Assert.Equal(200, result["list"]![0]!.GetValue<int>());
    }

    [Fact]
    public void Builtins_are_available()
    {
        Assert.True(Guid.TryParse(Templates.Render("{{ $uuid }}", Data), out _));
        Assert.True(DateTime.TryParse(Templates.Render("{{ $now }}", Data), out _));
    }
}
