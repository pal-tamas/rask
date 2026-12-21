using Rask.Site.E2E.Tests.Infrastructure;

namespace Rask.Site.E2E.Tests;

// The Wasm.Host journey: the WASM bundle served by an ASP.NET host with a SPA fallback, so
// deep-link + refresh and slow-3G apply. There is no server WebSocket to drop, so the
// offline→reconnect step is off. The host's single page checks are WasmExamplePagesTests: a class's tests run one
// after another, and beside this journey (2 m 15 s on the warm ci run 50752873224) they made this class the longest
// chain of any browser shard.
[Collection(ClipboardCollection.Name)]
public sealed class WasmExampleTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    protected override string BaseUrl => app.BaseUrl;
    protected override string FixtureName => "Wasm";
    protected override string ServerLog => app.ServerLog;

    [Fact]
    public Task Journey_walks_every_page_and_unusual_activity() => RunAsync(() =>
        RunShowcaseJourneyAsync(new ShowcaseJourneyOptions
        {
            DeepLink = true,
            OfflineReconnect = false,
            Slow3g = true,
        }));
}
