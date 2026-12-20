using FlowForge.Core.Engine;
using FlowForge.Core.Nodes;
using FlowForge.Core.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FlowForge.Core;

public static class DependencyInjection
{
    /// <summary>Registers the engine and every built-in node. Register more <see cref="INodeExecutor"/>s to extend it.</summary>
    public static IServiceCollection AddFlowForgeCore(this IServiceCollection services)
    {
        services.AddOptions<SmtpOptions>();
        services.AddOptions<OutboundHttpOptions>();

        services.AddHttpClient(HttpRequestNode.ClientName, client =>
            {
                client.Timeout = TimeSpan.FromSeconds(30);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("FlowForge/1.0");
            })
            .ConfigurePrimaryHttpMessageHandler(sp =>
            {
                var block = sp.GetRequiredService<IOptions<OutboundHttpOptions>>().Value.BlockPrivateNetworks;
                return new SocketsHttpHandler
                {
                    ConnectCallback = (context, ct) => NetworkGuard.ConnectAsync(context, block, ct),
                    AllowAutoRedirect = true,
                    MaxAutomaticRedirections = 5,
                };
            });

        services.AddSingleton<INodeExecutor, ManualTriggerNode>();
        services.AddSingleton<INodeExecutor, WebhookTriggerNode>();
        services.AddSingleton<INodeExecutor, ScheduleTriggerNode>();
        services.AddSingleton<INodeExecutor, HttpRequestNode>();
        services.AddSingleton<INodeExecutor, TransformNode>();
        services.AddSingleton<INodeExecutor, ConditionNode>();
        services.AddSingleton<INodeExecutor, DelayNode>();
        services.AddSingleton<INodeExecutor, LogNode>();
        services.AddSingleton<INodeExecutor, ChatMessageNode>();
        services.AddSingleton<INodeExecutor, EmailNode>();

        services.AddSingleton<NodeRegistry>();
        services.AddSingleton<WorkflowValidator>();
        services.AddSingleton<WorkflowEngine>();
        return services;
    }
}
