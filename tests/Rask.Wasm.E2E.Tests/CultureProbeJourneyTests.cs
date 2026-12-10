using Rask.Wasm.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Wasm.E2E.Tests;

/// <summary>
///     What the browser runtime's culture data answers (the page <c>/probe</c> of the fixture writes
///     <c>CultureProbe.Answers()</c>), recorded where the CLDR cars lean on it: the week of a culture, the metric flag,
///     Hungarian's alphabet, and the runtime switches. The server's half is <c>CultureProbeTests</c> in
///     <c>Rask.Core.Tests</c>; the two are asked the same questions.
/// </summary>
public sealed class CultureProbeJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task The_browser_runtime_answers_with_ICU_data_the_week_the_metric_flag_and_the_hungarian_alphabet()
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "wasm", nameof(CultureProbeJourneyTests), new() { Locale = "hu-HU" });
        var page = journey.Page;

        await page.GotoAsync(host.BaseUrl + "/probe");
        await Expect(page.Locator("#probe")).ToContainTextAsync("week.hu", new() { Timeout = 60_000 });
        var answers = (await page.Locator("#probe").InnerTextAsync())
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split('=', 2))
            .ToDictionary(parts => parts[0], parts => parts[1]);

        Assert.Equal("Monday/FirstFourDayWeek", answers["week.hu-HU"]);
        Assert.Equal("Sunday/FirstDay", answers["week.en-US"]);
        Assert.Equal("Monday/FirstFourDayWeek", answers["week.en-GB"]);
        Assert.Equal("Monday/FirstFourDayWeek", answers["week.de-DE"]);
        Assert.Equal("True", answers["metric.HU"]);
        Assert.Equal("False", answers["metric.US"]);
        Assert.Equal("True", answers["metric.GB"]);
        Assert.Equal("absent", answers["switch.hybrid"]);
        Assert.Equal("False", answers["switch.invariant"]);
        Assert.Equal("cukor,csaba,dobos,dzsem,lapos,lyuk,ósz,ottó,ödön,öt,őz,sándor,szabó,zoltán,zsolt", answers["hu.sorted"]);
        Assert.Equal("-1", answers["hu.compare.c.cs"]);
        Assert.Equal("-1", answers["hu.compare.cs.d"]);
        Assert.Equal("-1", answers["hu.compare.o.ö"]);
        Assert.Equal("-1", answers["hu.compare.ö.ő"]);
        Assert.Equal("0", answers["hu.compare.ignoreNonSpace.a.á"]);
        Assert.Equal("2", answers["normalize.formD.length.á"]);
    }
}
