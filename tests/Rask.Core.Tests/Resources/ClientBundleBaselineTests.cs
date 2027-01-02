using Rask.Benchmarks;

namespace Rask.Core.Tests.Resources;

/// <summary>Which row of the size file a bundle is held to: the newest day's, and of one day the one further down.</summary>
public sealed class ClientBundleBaselineTests
{
    [Fact]
    public void The_newest_day_counts_and_of_one_day_the_later_section()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, """
                # 2026-12-31, grown.
                bundle,bytes
                rask.js,122286
                rask-hooks.js,58462
                #
                # 2026-12-31, lighter.
                bundle,bytes
                rask.js,115320
                #
                # 2026-12-01, an older block a merge put last.
                bundle,bytes
                rask.js,99
                rask-hooks.js,99
                """);

            var rows = ClientBundleBaseline.Parse(file);

            Assert.Equal((115320, 58462), (rows["rask.js"], rows["rask-hooks.js"]));
        }
        finally
        {
            File.Delete(file);
        }
    }
}
