using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;

namespace Rask.Server.E2E.Tests;

/// <summary>Two peers over WebRTC on the server host, over the socket and over plain requests. In WebAssembly: <c>PeersJourneyTests</c>.</summary>
public sealed class PeersTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WebRtc_comes_with_the_first_call_and_a_call_without_it_is_refused(bool overHttp)
    {
        await using var session = await HookSession.OpenAsync<PeersPage>(
            playwright, blockWebSockets: overHttp, journey: nameof(PeersTests) + (overHttp ? "-http" : ""));

        await PeersJourneys.AllAsync(session.Page, session.StepAsync);
    }
}
