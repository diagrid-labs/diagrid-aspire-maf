using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Dapr.Workflow;
using Diagrid.AI.Microsoft.AgentFramework.Abstractions;
using Diagrid.AI.Microsoft.AgentFramework.Runtime;
using EnterpriseDiagnostics.ApiService.Models;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace EnterpriseDiagnostics.Tests;

// Same wiring as Program.cs: AddDaprAgents(opt => opt.AddContext(() => DiagnosticsAgentJsonContext.Default)).
internal sealed class DiagnosticsJsonResolver : IAgentJsonTypeInfoResolver
{
    public JsonTypeInfo<T> GetTypeInfo<T>() =>
        (JsonTypeInfo<T>)DiagnosticsAgentJsonContext.Default.GetTypeInfo(typeof(T))!;
}

internal static class AgentTestSetup
{
    [ModuleInitializer]
    internal static void Init() => AgentJsonResolverAccessor.Initialize(new DiagnosticsJsonResolver());
}

// A fake workflow context where every agent run (a child workflow) answers with a canned model answer.
internal static class FakeAgents
{
    public const string Hull = """{"integrityPercent": 91, "severity": "LOW", "notes": "Hull holds."}""";
    public const string LifeSupport = """{"oxygenPercent": 21, "co2Percent": 0.04, "severity": "LOW", "notes": "Air is fine."}""";
    public const string WarpCore = """{"dilithiumStability": 88, "plasmaFlowRate": 4.2, "severity": "MEDIUM", "notes": "Slight drift."}""";
    public const string Shields = """{"integrityPercent": 77, "harmonicFrequency": 3.1, "severity": "LOW", "notes": "Shields up."}""";
    public const string Weapons = """{"phaserBanksPercent": 64, "torpedoBaysReady": 6, "severity": "LOW", "notes": "Armed."}""";
    public const string Navigation = """{"sensorArrayPercent": 70, "inertialDamperPercent": 82, "severity": "LOW", "notes": "On course."}""";
    public const string Transporter = """{"patternBufferPercent": 95, "heisenbergCompensatorPercent": 90, "severity": "LOW", "notes": "Energize."}""";
    public const string Summary = """{"summary": "All systems nominal."}""";

    public static readonly string[] SystemNames =
        ["HullIntegrity", "LifeSupport", "WarpCore", "Shields", "Weapons", "Navigation", "Transporter"];

    public static readonly string[] DiagnosticAgentNames =
        ["HullIntegrityAgent", "LifeSupportAgent", "WarpCoreAgent", "ShieldsAgent", "WeaponsAgent", "NavigationAgent", "TransporterAgent"];

    public static string Priorities(string immediateSystem = "") =>
        "{\"priorities\": [" + string.Join(", ", SystemNames.Select((s, i) =>
            $"{{\"system\": \"{s}\", \"rank\": {i + 1}, \"action\": \"{(s == immediateSystem ? "IMMEDIATE" : "MONITOR")}\", \"rationale\": \"because {s}\"}}")) + "]}";

    public static string DefaultAnswer(string agentName) => agentName switch
    {
        "HullIntegrityAgent" => Hull,
        "LifeSupportAgent" => LifeSupport,
        "WarpCoreAgent" => WarpCore,
        "ShieldsAgent" => Shields,
        "WeaponsAgent" => Weapons,
        "NavigationAgent" => Navigation,
        "TransporterAgent" => Transporter,
        "PrioritizeDiagnosticsAgent" => Priorities(),
        "SummarizeDiagnosticsAgent" => Summary,
        _ => throw new ArgumentException($"Unexpected agent {agentName}"),
    };

    public static WorkflowContext Context(Func<string, string>? answer = null)
    {
        answer ??= DefaultAnswer;
        var context = Substitute.For<WorkflowContext>();
        context.InstanceId.Returns("diag-001");
        context.CreateReplaySafeLogger<Arg.AnyType>().ReturnsForAnyArgs(Substitute.For<ILogger>());
        context.CallChildWorkflowAsync<AgentRunResult>(
                Arg.Any<string>(), Arg.Any<object?>(), Arg.Any<ChildWorkflowTaskOptions?>())
            .Returns(call =>
            {
                var invocation = (DaprAgentInvocation)call.ArgAt<object?>(1)!;
                var response = new AgentResponse(new ChatMessage(ChatRole.Assistant, answer(invocation.AgentName)));
                return Task.FromResult(new AgentRunResult { Response = response });
            });
        return context;
    }

    // (workflow name, agent name, message) for each agent run, in the order the workflow started them.
    public static List<(string Workflow, string Agent, string Message)> Runs(WorkflowContext context) =>
        context.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(WorkflowContext.CallChildWorkflowAsync))
            .Select(c =>
            {
                var invocation = (DaprAgentInvocation)c.GetArguments()[1]!;
                return ((string)c.GetArguments()[0]!, invocation.AgentName, invocation.Message ?? "");
            })
            .ToList();

    public static List<(string Name, object? Input)> Activities(WorkflowContext context) =>
        context.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(WorkflowContext.CallActivityAsync))
            .Select(c => ((string)c.GetArguments()[0]!, c.GetArguments()[1]))
            .ToList();
}
