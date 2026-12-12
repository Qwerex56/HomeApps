using HomeApps.BuildingBlocks.Application;
using Jarvis.Application.Automations;
using Jarvis.Application.Conversations;
using Jarvis.Application.Runs;
using Jarvis.Application.ToolCalls;
using Jarvis.Application.Voice;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Jarvis.Application;

public static class DependencyInjection
{
    /// <summary>Handlers, validators and the kit's pipeline; ports come from Infrastructure.</summary>
    public static IServiceCollection AddJarvisApplication(this IServiceCollection services)
    {
        services.AddHomeAppsApplication(typeof(DependencyInjection).Assembly);
        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<AssistantOptions>().BindConfiguration(AssistantOptions.SectionName);
        services.AddOptions<VoiceOptions>().BindConfiguration(VoiceOptions.SectionName)
            .PostConfigure(voice => voice.Enabled |= voice.SttUrl.Length > 0 && voice.TtsUrl.Length > 0);
        services.AddScoped<RunAccess>();
        services.AddScoped<Agent>();
        services.AddScoped<OwnConversation>();
        services.AddScoped<AutomationAccess>();
        services.AddScoped<AutomationSchedules>();
        services.AddScoped<AutomationRunner>();
        services.AddScoped<ActionExecutor>();
        services.AddScoped<Jarvis.Application.Automations.EvaluateGraph.JarvisNode>();
        services.AddScoped<Jarvis.Application.Automations.EvaluateGraph.CallNode>();
        services.AddScoped<Jarvis.Application.Automations.EvaluateGraph.GraphExecutor>();
        return services;
    }
}
