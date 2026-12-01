using Dapr.Workflow;
using EnterpriseDiagnostics.ApiService.Activities;
using EnterpriseDiagnostics.ApiService.Models;
using EnterpriseDiagnostics.ApiService.Workflows;
using NSubstitute;

namespace EnterpriseDiagnostics.Tests;

public class EnterpriseDiagnosticsWorkflowTests
{
    private static readonly DiagnosticsInput Input = new("diag-001", "47988.1");

    [Fact]
    public async Task RunsSevenDiagnosticAgentsThenPrioritizeThenSummarizeAndSkipsTheBridgeWhenNothingIsImmediate()
    {
        var context = FakeAgents.Context();

        var output = await new EnterpriseDiagnosticsWorkflow().RunAsync(context, Input);

        var runs = FakeAgents.Runs(context);
        Assert.All(runs, r => Assert.Equal("AgentRunWorkflow", r.Workflow));
        Assert.Equal(9, runs.Count);
        // The seven diagnostics are started together, in this order, before the two follow-up agents.
        Assert.Equal(FakeAgents.DiagnosticAgentNames, runs.Take(7).Select(r => r.Agent));
        Assert.Equal(["PrioritizeDiagnosticsAgent", "SummarizeDiagnosticsAgent"], runs.Skip(7).Select(r => r.Agent));
        Assert.All(runs.Take(7), r => Assert.Contains("stardate 47988.1", r.Message));
        Assert.Empty(FakeAgents.Activities(context));

        Assert.Equal("47988.1", output.Stardate);
        Assert.Equal(new HullIntegrityResult(91, "LOW", "Hull holds."), output.HullIntegrity);
        Assert.Equal(new LifeSupportResult(21, 0.04, "LOW", "Air is fine."), output.LifeSupport);
        Assert.Equal(new WarpCoreResult(88, 4.2, "MEDIUM", "Slight drift."), output.WarpCore);
        Assert.Equal(new ShieldsResult(77, 3.1, "LOW", "Shields up."), output.Shields);
        Assert.Equal(new WeaponsResult(64, 6, "LOW", "Armed."), output.Weapons);
        Assert.Equal(new NavigationResult(70, 82, "LOW", "On course."), output.Navigation);
        Assert.Equal(new TransporterResult(95, 90, "LOW", "Energize."), output.Transporter);
        Assert.Equal(7, output.Priorities.Count);
        Assert.Equal("All systems nominal.", output.Summary);
        Assert.False(output.BridgeNotified);
    }

    [Fact]
    public async Task NotifiesTheBridgeWithTheSummaryWhenAnyPriorityIsImmediate()
    {
        var context = FakeAgents.Context(agent =>
            agent == "PrioritizeDiagnosticsAgent" ? FakeAgents.Priorities(immediateSystem: "WarpCore") : FakeAgents.DefaultAnswer(agent));
        context.CallActivityAsync<bool>(nameof(NotifyBridgeActivity), Arg.Any<object?>(), Arg.Any<WorkflowTaskOptions?>())
            .Returns(true);

        var output = await new EnterpriseDiagnosticsWorkflow().RunAsync(context, Input);

        var activities = FakeAgents.Activities(context);
        var activity = Assert.Single(activities);
        Assert.Equal(nameof(NotifyBridgeActivity), activity.Name);
        Assert.Equal(new NotifyBridgeInput("47988.1", "All systems nominal."), activity.Input);
        Assert.True(output.BridgeNotified);
    }

    [Fact]
    public async Task PrioritizationPromptListsEverySystemWithItsSeverityAndNotes()
    {
        var context = FakeAgents.Context();

        await new EnterpriseDiagnosticsWorkflow().RunAsync(context, Input);

        var prompt = FakeAgents.Runs(context).Single(r => r.Agent == "PrioritizeDiagnosticsAgent").Message;
        Assert.StartsWith("Stardate 47988.1. ", prompt);
        Assert.Contains("HullIntegrity: severity=LOW, notes=Hull holds.", prompt);
        Assert.Contains("WarpCore: severity=MEDIUM, notes=Slight drift.", prompt);
        Assert.Contains("Transporter: severity=LOW, notes=Energize.", prompt);
    }

    [Fact]
    public async Task SummaryPromptListsThePrioritiesOrderedByRank()
    {
        var reversed = "{\"priorities\": [" + string.Join(", ", FakeAgents.SystemNames
            .Select((s, i) => (System: s, Rank: i + 1)).Reverse()
            .Select(p => $"{{\"system\": \"{p.System}\", \"rank\": {p.Rank}, \"action\": \"MONITOR\", \"rationale\": \"r{p.Rank}\"}}")) + "]}";
        var context = FakeAgents.Context(agent => agent == "PrioritizeDiagnosticsAgent" ? reversed : FakeAgents.DefaultAnswer(agent));

        var output = await new EnterpriseDiagnosticsWorkflow().RunAsync(context, Input);

        var prompt = FakeAgents.Runs(context).Single(r => r.Agent == "SummarizeDiagnosticsAgent").Message;
        Assert.Contains("Diagnostics: HullIntegrity: severity=LOW", prompt);
        Assert.True(
            prompt.IndexOf("[rank=1 system=HullIntegrity action=MONITOR rationale=r1]", StringComparison.Ordinal)
            < prompt.IndexOf("[rank=7 system=Transporter action=MONITOR rationale=r7]", StringComparison.Ordinal));
        // The output keeps the priorities in the order the model returned them.
        Assert.Equal(7, output.Priorities[0].Rank);
    }

    [Fact]
    public async Task FailsWhenThePrioritizationDoesNotHaveExactlySevenEntries()
    {
        var context = FakeAgents.Context(agent =>
            agent == "PrioritizeDiagnosticsAgent" ? """{"priorities": []}""" : FakeAgents.DefaultAnswer(agent));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new EnterpriseDiagnosticsWorkflow().RunAsync(context, Input));

        Assert.Equal("PrioritizeDiagnosticsAgent returned 0 priorities; expected exactly 7.", ex.Message);
        Assert.DoesNotContain(FakeAgents.Runs(context), r => r.Agent == "SummarizeDiagnosticsAgent");
    }

    [Theory]
    [InlineData("HullIntegrityAgent")]
    [InlineData("LifeSupportAgent")]
    [InlineData("WarpCoreAgent")]
    [InlineData("ShieldsAgent")]
    [InlineData("WeaponsAgent")]
    [InlineData("NavigationAgent")]
    [InlineData("TransporterAgent")]
    [InlineData("PrioritizeDiagnosticsAgent")]
    [InlineData("SummarizeDiagnosticsAgent")]
    public async Task FailsWithAJsonExceptionWhenAnAgentAnswersWithMalformedJson(string badAgent)
    {
        var context = FakeAgents.Context(agent => agent == badAgent ? "this is not json" : FakeAgents.DefaultAnswer(agent));

        await Assert.ThrowsAsync<System.Text.Json.JsonException>(
            () => new EnterpriseDiagnosticsWorkflow().RunAsync(context, Input));
    }

    [Theory]
    [InlineData("HullIntegrityAgent")]
    [InlineData("PrioritizeDiagnosticsAgent")]
    [InlineData("SummarizeDiagnosticsAgent")]
    public async Task FailsWithNoUsableResponseWhenAnAgentAnswersWithNoText(string silentAgent)
    {
        var context = FakeAgents.Context(agent => agent == silentAgent ? "" : FakeAgents.DefaultAnswer(agent));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new EnterpriseDiagnosticsWorkflow().RunAsync(context, Input));

        Assert.Equal($"{silentAgent} returned no usable response.", ex.Message);
    }
}
