using Rask.Core;
using Rask.Core.Routing;
using Rask.Core.Tests.Globalization;

namespace Rask.Wasm.Fixture.Wasm;

/// <summary>What the browser runtime's culture data answers (<see cref="CultureProbe" />), one answer a line.</summary>
[Route("/probe")]
public sealed partial class ProbePage : Component
{
    private bool _room;

    // The one web call this app makes: its own types come with it, and no others (TrimmedLibrariesTests).
    protected override async Task OnFirstRender() => _room = (await Rask.Web.Navigator.Storage.Estimate()).Quota > 0;

    protected override Component? Render() => [Pre.Id("probe")[string.Join("\n", CultureProbe.Answers())], P.Id("room")[_room ? "room" : "asking"]];
}
