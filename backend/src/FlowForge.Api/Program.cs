using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using FlowForge.Api.Endpoints;
using FlowForge.Api.Realtime;
using FlowForge.Api.Runtime;
using FlowForge.Core;
using FlowForge.Core.Nodes;
using FlowForge.Infrastructure;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddFlowForgeCore()
    .Configure<SmtpOptions>(builder.Configuration.GetSection("Smtp"))
    .AddInfrastructure(sp => sp.GetRequiredService<IConfiguration>().GetConnectionString("FlowForge"));

builder.Services.AddSingleton<ExecutionQueue>();
builder.Services.AddScoped<ExecutionDispatcher>();
builder.Services.AddSingleton<ExecutionNotifier>();
builder.Services.AddHostedService<ExecutionWorker>();
builder.Services.AddHostedService<ScheduleWorker>();

var enumConverter = new JsonStringEnumConverter(JsonNamingPolicy.CamelCase);
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(enumConverter));
builder.Services.AddSignalR().AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(enumConverter));

// Webhooks are public endpoints, so each workflow gets its own fixed-window budget.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(ExecutionEndpoints.WebhookRateLimit, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Request.RouteValues["id"]?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1) }));
});

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

var app = builder.Build();

await app.Services.InitializeDatabaseAsync();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRateLimiter();

app.MapOpenApi();
app.MapScalarApiReference(o => o.WithTitle("FlowForge API"));
app.MapHealthChecks("/health");

app.MapWorkflowEndpoints();
app.MapExecutionEndpoints();
app.MapHub<ExecutionHub>("/hubs/executions");

// In the container image the built React app is served from wwwroot.
if (File.Exists(Path.Combine(app.Environment.WebRootPath ?? "wwwroot", "index.html")))
{
    app.UseDefaultFiles();
    app.UseStaticFiles();
    app.MapFallbackToFile("index.html");
}

app.Run();

public partial class Program;
