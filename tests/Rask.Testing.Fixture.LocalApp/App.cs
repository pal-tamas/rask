using Rask.Core;
using Rask.Core.Routing;

namespace Rask.Testing.Fixture.LocalApp;

public sealed partial class App : Component
{
    protected override Component? Render() => Router;
}

/// <summary>The app's wall clock, as its host shows it: the zone a visit reads back.</summary>
[Route("/")]
public sealed partial class HomePage : Component
{
    protected override Component? Render() => P.Id("zone")[Clock.Zone.Id];
}
