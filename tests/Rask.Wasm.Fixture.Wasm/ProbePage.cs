using Rask.Core;
using Rask.Core.Routing;
using Rask.Core.Tests.Globalization;

namespace Rask.Wasm.Fixture.Wasm;

/// <summary>What the browser runtime's culture data answers (<see cref="CultureProbe" />), one answer a line.</summary>
[Route("/probe")]
public sealed partial class ProbePage : Component
{
    protected override Component? Render() => Pre.Id("probe")[string.Join("\n", CultureProbe.Answers())];
}
