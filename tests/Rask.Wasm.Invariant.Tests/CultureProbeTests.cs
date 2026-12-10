using Rask.Core.Tests.Globalization;

namespace Rask.Wasm.Invariant.Tests;

public sealed class CultureProbeTests
{
    [Fact]
    public void The_probe_answers_without_icu()
    {
        Assert.Fail(string.Join("\n", CultureProbe.Answers()));
    }
}
