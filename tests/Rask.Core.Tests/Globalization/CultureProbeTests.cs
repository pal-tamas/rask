namespace Rask.Core.Tests.Globalization;

public sealed class CultureProbeTests
{
    [Fact]
    public void The_probe_answers()
    {
        Assert.Fail(string.Join("\n", CultureProbe.Answers()));
    }
}
