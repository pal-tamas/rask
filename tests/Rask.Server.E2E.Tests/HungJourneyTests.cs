namespace Rask.Server.E2E.Tests;

/// <summary>A journey whose step waits for what never comes ends by itself and says which step it was, long before its whole run would be cut.</summary>
public sealed class HungJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task A_step_that_never_ends_fails_by_its_name()
    {
        await using var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(HungJourneyTests));

        var failed = await Assert.ThrowsAsync<JourneyStepFailedException>(() => journey.StepAsync(
            "waiting for nothing", () => journey.Page.EvaluateAsync("() => new Promise(() => {})"), TimeSpan.FromMilliseconds(200)));

        Assert.Contains("waiting for nothing", failed.Message, StringComparison.Ordinal);
        Assert.IsType<TimeoutException>(failed.InnerException);
        Directory.Delete(Journey.ArtifactsFor("server", nameof(HungJourneyTests)), recursive: true);
    }
}
