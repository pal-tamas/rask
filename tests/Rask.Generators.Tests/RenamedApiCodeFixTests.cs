using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     The quick-fix for a name Rask renamed before 1.0: the compiler's own CS0117, CS1061 and CS0234 at an app's call
///     site, put right with the new name — and only where the receiver is Rask's and has it. Its tables are empty (every app
///     has taken the renames so far), so what is pinned here is that a missing name nobody renamed is offered no fix.
/// </summary>
public class RenamedApiCodeFixTests
{
    [Fact]
    public async Task A_missing_member_on_a_type_of_the_apps_own_is_left_alone()
    {
        const string source = """
            namespace Fuel;
            public sealed class Queue { public void Enqueue(int n) { } }
            public static class Use
            {
                public static void Put(Queue queue) => queue.Add(1);
            }
            """;

        var offered = await CodeFixHarness.IsCompilerFixOfferedAsync(new RenamedApiCodeFixProvider(), "CS1061", source);

        Assert.False(offered);
    }

    [Fact]
    public async Task A_missing_static_member_is_left_alone()
    {
        const string source = """
            namespace Fuel;
            public static class Readings { public static int Now() => 1; }
            public static class Use
            {
                public static int At() => Readings.Wall();
            }
            """;

        var offered = await CodeFixHarness.IsCompilerFixOfferedAsync(new RenamedApiCodeFixProvider(), "CS0117", source);

        Assert.False(offered);
    }

    [Fact]
    public async Task A_missing_namespace_is_left_alone()
    {
        const string source = """
            using Rask.Background;
            namespace Fuel;
            public static class Use { }
            """;

        var offered = await CodeFixHarness.IsCompilerFixOfferedAsync(new RenamedApiCodeFixProvider(), "CS0234", source);

        Assert.False(offered);
    }
}
