namespace Parcels;

// The Counter of the front pages: README.md and NUGET.md are written from this file (scripts/docs/readme.cs), so what they show is what compiles.
[Route("/counter")]
public sealed partial class CounterPage : Component
{
    private int _count;

    protected override Component? Render() =>
        Button.OnClick(() => _count++)[$"Current count: {_count}"];
}
