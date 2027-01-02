using Rask.Core;
using Rask.Core.Routing;

namespace Rask.Wasm.Fixture.OnePage;

public sealed partial class App : Component
{
    protected override Component? Render() => Main[Router];
}

[Route("/")]
public sealed partial class CounterPage : Component
{
    private int _count;

    protected override Component? Render() => [H1["Counter"], P.Id("count")[$"count={_count}"], Button.Id("more").OnClick(() => _count++)["more"]];
}
