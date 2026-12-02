using System.Text.Json;
using EnterpriseDiagnostics.ApiService.Models;

namespace EnterpriseDiagnostics.Tests;

// The agents answer with JSON text that the workflow deserializes with DiagnosticsAgentJsonContext.
public class ModelAnswerParsingTests
{
    private static T Parse<T>(string json) =>
        (T)JsonSerializer.Deserialize(json, typeof(T), DiagnosticsAgentJsonContext.Default)!;

    [Fact]
    public void ParsesAValidHullAnswer() =>
        Assert.Equal(new HullIntegrityResult(91, "LOW", "Hull holds."), Parse<HullIntegrityResult>(FakeAgents.Hull));

    [Fact]
    public void ParsesAValidLifeSupportAnswer() =>
        Assert.Equal(new LifeSupportResult(21, 0.04, "LOW", "Air is fine."), Parse<LifeSupportResult>(FakeAgents.LifeSupport));

    [Fact]
    public void ParsesAValidWarpCoreAnswer() =>
        Assert.Equal(new WarpCoreResult(88, 4.2, "MEDIUM", "Slight drift."), Parse<WarpCoreResult>(FakeAgents.WarpCore));

    [Fact]
    public void ParsesAValidShieldsAnswer() =>
        Assert.Equal(new ShieldsResult(77, 3.1, "LOW", "Shields up."), Parse<ShieldsResult>(FakeAgents.Shields));

    [Fact]
    public void ParsesAValidWeaponsAnswer() =>
        Assert.Equal(new WeaponsResult(64, 6, "LOW", "Armed."), Parse<WeaponsResult>(FakeAgents.Weapons));

    [Fact]
    public void ParsesAValidNavigationAnswer() =>
        Assert.Equal(new NavigationResult(70, 82, "LOW", "On course."), Parse<NavigationResult>(FakeAgents.Navigation));

    [Fact]
    public void ParsesAValidTransporterAnswer() =>
        Assert.Equal(new TransporterResult(95, 90, "LOW", "Energize."), Parse<TransporterResult>(FakeAgents.Transporter));

    [Fact]
    public void ParsesAValidSummaryAnswer() =>
        Assert.Equal(new DiagnosticsSummaryResult("All systems nominal."), Parse<DiagnosticsSummaryResult>(FakeAgents.Summary));

    [Fact]
    public void ParsesAValidPrioritizationAnswer()
    {
        var result = Parse<PrioritizationResult>(FakeAgents.Priorities(immediateSystem: "Shields"));

        Assert.Equal(7, result.Priorities.Count);
        Assert.Equal(new PriorityEntry("Shields", 4, "IMMEDIATE", "because Shields"), result.Priorities[3]);
        Assert.Equal(new PriorityEntry("HullIntegrity", 1, "MONITOR", "because HullIntegrity"), result.Priorities[0]);
    }

    [Fact]
    public void MatchesPropertyNamesCaseInsensitively() =>
        Assert.Equal(
            new HullIntegrityResult(50, "HIGH", "Loud."),
            Parse<HullIntegrityResult>("""{"IntegrityPercent": 50, "SEVERITY": "HIGH", "Notes": "Loud."}"""));

    [Fact]
    public void SystemNameIsNotPartOfTheJson()
    {
        var json = JsonSerializer.Serialize(new HullIntegrityResult(91, "LOW", "Hull holds."), DiagnosticsAgentJsonContext.Default.HullIntegrityResult);

        Assert.DoesNotContain("systemName", json, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("HullIntegrity", new HullIntegrityResult(91, "LOW", "").SystemName);
    }

    public static TheoryData<Type> ResultTypes() => new()
    {
        typeof(HullIntegrityResult), typeof(LifeSupportResult), typeof(WarpCoreResult), typeof(ShieldsResult),
        typeof(WeaponsResult), typeof(NavigationResult), typeof(TransporterResult),
        typeof(PrioritizationResult), typeof(DiagnosticsSummaryResult),
    };

    [Theory]
    [MemberData(nameof(ResultTypes))]
    public void RejectsAnAnswerThatIsNotJson(Type type) =>
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize("Sorry, I cannot do that.", type, DiagnosticsAgentJsonContext.Default));

    [Theory]
    [MemberData(nameof(ResultTypes))]
    public void RejectsAnAnswerWrappedInCodeFences(Type type) =>
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize("```json\n{}\n```", type, DiagnosticsAgentJsonContext.Default));

    [Fact]
    public void RejectsANumberFieldWithAStringValue() =>
        Assert.Throws<JsonException>(() =>
            Parse<HullIntegrityResult>("""{"integrityPercent": "high", "severity": "LOW", "notes": "x"}"""));

    [Fact]
    public void RejectsAFractionalTorpedoCount() =>
        Assert.Throws<JsonException>(() =>
            Parse<WeaponsResult>("""{"phaserBanksPercent": 10, "torpedoBaysReady": 2.5, "severity": "LOW", "notes": "x"}"""));

    [Fact]
    public void AMissingFieldIsLeftNullOrZeroInsteadOfFailing()
    {
        var result = Parse<HullIntegrityResult>("""{"severity": "LOW"}""");

        Assert.Equal(0, result.IntegrityPercent);
        Assert.Equal("LOW", result.Severity);
        Assert.Null(result.Notes);
    }

    [Fact]
    public void ABareNullAnswerParsesToNull() =>
        Assert.Null(JsonSerializer.Deserialize("null", typeof(PrioritizationResult), DiagnosticsAgentJsonContext.Default));
}
