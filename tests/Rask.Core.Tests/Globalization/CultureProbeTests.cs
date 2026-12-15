namespace Rask.Core.Tests.Globalization;

/// <summary>
///     What the server's runtime answers, with the full ICU of a Linux or macOS machine (<see cref="CultureProbe" />, the
///     same questions the browser runtime and the no-ICU runtime are asked): the week, the metric flag, the Hungarian
///     alphabet and accent folding all come from ICU here. The browser's half is <c>CultureProbeJourneyTests</c> in
///     <c>Rask.Wasm.E2E.Tests</c>, the no-ICU half <c>CultureProbeTests</c> in <c>Rask.Wasm.Invariant.Tests</c>.
/// </summary>
public sealed class CultureProbeTests
{
    private static readonly Dictionary<string, string> Answers =
        CultureProbe.Answers().Select(line => line.Split('=', 2)).ToDictionary(parts => parts[0], parts => parts[1]);

    [Theory]
    [InlineData("week.hu", "Monday/FirstFourDayWeek")]
    [InlineData("week.hu-HU", "Monday/FirstFourDayWeek")]
    [InlineData("week.en", "Sunday/FirstDay")]
    [InlineData("week.en-US", "Sunday/FirstDay")]
    [InlineData("week.en-GB", "Monday/FirstFourDayWeek")]
    [InlineData("week.de-DE", "Monday/FirstFourDayWeek")]
    public void With_ICU_each_culture_starts_its_week_as_CLDR_says(string key, string week)
    {
        Assert.Equal(week, Answers[key]);
    }

    [Theory]
    [InlineData("metric.HU", "True")]
    [InlineData("metric.US", "False")]
    [InlineData("metric.GB", "True")]
    [InlineData("metric.DE", "True")]
    public void With_ICU_the_measurement_system_is_the_region_s(string key, string metric)
    {
        Assert.Equal(metric, Answers[key]);
    }

    [Theory]
    [InlineData("hu.compare.c.cs", "-1")]
    [InlineData("hu.compare.cs.d", "-1")]
    [InlineData("hu.compare.ccs.cscs", "1")]
    [InlineData("hu.compare.dz.dzs", "-1")]
    [InlineData("hu.compare.ly.lly", "-1")]
    [InlineData("hu.compare.zs.zz", "1")]
    [InlineData("hu.compare.o.ö", "-1")]
    [InlineData("hu.compare.ö.ő", "-1")]
    [InlineData("hu.compare.ő.p", "-1")]
    [InlineData("hu.compare.u.ü", "-1")]
    [InlineData("hu.compare.ü.ű", "-1")]
    [InlineData("hu.compare.ű.v", "-1")]
    [InlineData("hu.compare.ignoreNonSpace.a.á", "0")]
    [InlineData("hu.compare.ignoreCase.cs.CS", "0")]
    public void With_ICU_Hungarian_compares_in_its_own_alphabet(string key, string order)
    {
        Assert.Equal(order, Answers[key]);
    }

    [Fact]
    public void With_ICU_Hungarian_sorts_its_digraphs_and_accented_vowels_as_letters()
    {
        Assert.Equal("cukor,csaba,dobos,dzsem,lapos,lyuk,ósz,ottó,ödön,öt,őz,sándor,szabó,zoltán,zsolt", Answers["hu.sorted"]);
        Assert.Equal("2", Answers["normalize.formD.length.á"]);
        Assert.Equal("2", Answers["normalize.formD.length.ő"]);
    }

    [Fact]
    public void The_server_runtime_sets_neither_globalization_switch_and_writes_dollars_with_their_sign()
    {
        Assert.Equal("absent", Answers["switch.invariant"]);
        Assert.Equal("absent", Answers["switch.hybrid"]);
        Assert.Equal("$1,234.50", Answers["en-US.currency.1234.5"]);
    }
}
