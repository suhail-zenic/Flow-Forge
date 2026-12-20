using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using FlowForge.Api.Contracts;
using FlowForge.Core.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace FlowForge.Tests;

/// <summary>Boots the real API (SQLite, background worker and all) and drives it over HTTP.</summary>
public sealed class ApiIntegrationTests : IClassFixture<ApiIntegrationTests.ApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly HttpClient _client;

    public ApiIntegrationTests(ApiFactory factory) => _client = factory.CreateClient();

    public sealed class ApiFactory : WebApplicationFactory<Program>
    {
        private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"flowforge-test-{Guid.NewGuid():N}.db");

        protected override void ConfigureWebHost(IWebHostBuilder builder) =>
            builder.UseSetting("ConnectionStrings:FlowForge", $"Data Source={_dbPath};Pooling=False");
    }

    private static WorkflowDefinition GreetingFlow(string triggerType) => new()
    {
        Nodes =
        [
            new() { Id = "start", Type = triggerType },
            new() { Id = "greet", Type = NodeTypes.Transform, Config = { ["data"] = """{ "hello": "{{ trigger.name }}" }""" } },
        ],
        Edges = [new() { Id = "e1", Source = "start", Target = "greet" }],
    };

    private async Task<WorkflowDto> CreateAsync(string name, WorkflowDefinition definition, bool active = false)
    {
        var response = await _client.PostAsJsonAsync("/api/workflows", new SaveWorkflowRequest(name, null, active, definition), JsonOptions);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<WorkflowDto>(JsonOptions))!;
    }

    private async Task<ExecutionDetailDto> WaitForCompletionAsync(Guid executionId)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            var detail = await _client.GetFromJsonAsync<ExecutionDetailDto>($"/api/executions/{executionId}", JsonOptions);
            if (detail!.Execution.Status is ExecutionStatus.Succeeded or ExecutionStatus.Failed) return detail;
            await Task.Delay(100);
        }
        throw new TimeoutException("Execution did not finish.");
    }

    [Fact]
    public async Task Seeds_example_workflows_and_lists_node_types()
    {
        var workflows = await _client.GetFromJsonAsync<List<WorkflowSummaryDto>>("/api/workflows", JsonOptions);
        var nodes = await _client.GetFromJsonAsync<JsonArray>("/api/nodes");

        Assert.Contains(workflows!, w => w.Name == "Order Router");
        Assert.Equal(10, nodes!.Count);
    }

    [Fact]
    public async Task Manual_run_executes_in_background_and_records_steps()
    {
        var workflow = await CreateAsync("Greeting", GreetingFlow(NodeTypes.ManualTrigger));

        var run = await _client.PostAsJsonAsync($"/api/workflows/{workflow.Id}/run", new { name = "Linus" });
        Assert.Equal(HttpStatusCode.Accepted, run.StatusCode);
        var executionId = (await run.Content.ReadFromJsonAsync<RunResponse>(JsonOptions))!.ExecutionId;

        var detail = await WaitForCompletionAsync(executionId);

        Assert.Equal(ExecutionStatus.Succeeded, detail.Execution.Status);
        Assert.Equal(["start", "greet"], detail.Steps.Select(s => s.NodeId));
        Assert.Equal("Linus", detail.Steps[1].Output!["hello"]!.GetValue<string>());
    }

    [Fact]
    public async Task Invalid_workflow_cannot_be_activated_or_run()
    {
        var broken = new WorkflowDefinition { Nodes = [new() { Id = "lonely", Type = NodeTypes.Log }] };

        var activate = await _client.PostAsJsonAsync("/api/workflows", new SaveWorkflowRequest("Broken", null, true, broken), JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, activate.StatusCode);

        var draft = await CreateAsync("Broken draft", broken);
        var run = await _client.PostAsync($"/api/workflows/{draft.Id}/run", null);
        Assert.Equal(HttpStatusCode.BadRequest, run.StatusCode);
    }

    [Fact]
    public async Task Webhook_only_fires_for_active_workflows()
    {
        var workflow = await CreateAsync("Hook", GreetingFlow(NodeTypes.WebhookTrigger));
        var payload = new StringContent("""{ "name": "Grace" }""");

        var inactive = await _client.PostAsync($"/api/hooks/{workflow.Id}", payload);
        Assert.Equal(HttpStatusCode.Conflict, inactive.StatusCode);

        await _client.PutAsJsonAsync($"/api/workflows/{workflow.Id}",
            new SaveWorkflowRequest(workflow.Name, null, true, workflow.Definition), JsonOptions);

        var fired = await _client.PostAsync($"/api/hooks/{workflow.Id}", new StringContent("""{ "name": "Grace" }"""));
        Assert.Equal(HttpStatusCode.Accepted, fired.StatusCode);

        var detail = await WaitForCompletionAsync((await fired.Content.ReadFromJsonAsync<RunResponse>(JsonOptions))!.ExecutionId);
        Assert.Equal("webhook", detail.Execution.Trigger);
        Assert.Equal("Grace", detail.Steps[1].Output!["hello"]!.GetValue<string>());
    }
}
