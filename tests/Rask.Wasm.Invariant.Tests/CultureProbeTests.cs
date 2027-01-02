using Rask.Core.Tests.Globalization;

namespace Rask.Wasm.Invariant.Tests;

/// <summary>
///     What the runtime answers with no ICU, as an English-only browser app has it (<see cref="CultureProbe" />, the same
///     questions the server and the full-ICU browser are asked): nothing a CLDR feature may take from the runtime. Week
///     data, the metric flag, the Hungarian alphabet and accent folding all have to come from the app's own CLDR data.
/// </summary>
public sealed class CultureProbeTests
{
    private static readonly Dictionary<string, string> Answers =
        CultureProbe.Answers().Select(line => line.Split('=', 2)).ToDictionary(parts => parts[0], parts => parts[1]);

    [Theory]
    [InlineData("week.hu-HU")]
    [InlineData("week.en-US")]
    [InlineData("week.en-GB")]
    [InlineData("week.de-DE")]
    public void Without_ICU_every_culture_starts_its_week_on_Sunday_so_the_week_comes_from_CLDR(string key)
    {
        Assert.Equal("Sunday/FirstDay", Answers[key]);
    }

    [Theory]
    [InlineData("metric.US")]
    [InlineData("metric.HU")]
    public void Without_ICU_every_region_is_metric_so_the_measurement_system_comes_from_CLDR(string key)
    {
        Assert.Equal("True", Answers[key]);
    }

    [Fact]
    public void Without_ICU_Hungarian_sorts_by_code_point_and_accents_neither_fold_nor_decompose()
    {
        Assert.Equal("csaba,cukor,dobos,dzsem,lapos,lyuk,ottó,szabó,sándor,zoltán,zsolt,ósz,ödön,öt,őz", Answers["hu.sorted"]);
        Assert.Equal("-1", Answers["hu.compare.ignoreNonSpace.a.á"]);
        Assert.Equal("1", Answers["normalize.formD.length.á"]);
    }

    [Fact]
    public void The_runtime_is_invariant_and_has_no_hybrid_globalization_switch()
    {
        Assert.Equal("True", Answers["switch.invariant"]);
        Assert.Equal("absent", Answers["switch.hybrid"]);
        Assert.Equal("¤1,234.50", Answers["en-US.currency.1234.5"]);
    }
}
