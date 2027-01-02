using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>RASK199 on a member a test's setup or every constructor sets: its <c>= null!</c> is dead, and goes.</summary>
public class SetupNullForgivenTests
{
    private const string Source = """
        using System.Threading.Tasks;
        namespace Package;
        public interface IAsyncLifetime { ValueTask InitializeAsync(); }
        public sealed class AppTests : IAsyncLifetime
        {
            private string _app = null!;
            private string _late = null!;
            public ValueTask InitializeAsync() { _app = "started"; return ValueTask.CompletedTask; }
            public void Later() => _late = "set";
        }
        public sealed class Built
        {
            private string _name = null!;
            public Built() { _name = "n"; }
        }
        """;

    [Fact]
    public async Task A_member_set_by_setup_or_by_every_constructor_is_told_to_drop_its_null_forgiven()
    {
        var found = await CodeFixHarness.AnalyzerDiagnosticsAsync(new NullForgivenInitializerAnalyzer(), Source);

        var said = found.OrderBy(static d => d.Location.SourceSpan.Start).Select(static d => d.GetMessage().Split('\'')[1] + ":" + d.Properties["Fix"]).ToList();
        Assert.Equal(["_app:Remove", "_late:Nullable", "_name:Remove"], said);
    }

    [Fact]
    public async Task The_RASK199_fix_takes_a_fields_null_forgiven_off()
    {
        var source = """
            using System.Threading.Tasks;
            namespace Package;
            public interface IAsyncLifetime { ValueTask InitializeAsync(); }
            public sealed class AppTests : IAsyncLifetime
            {
                private string _app = null!;
                public ValueTask InitializeAsync() { _app = "started"; return ValueTask.CompletedTask; }
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyNamedAnalyzerFixAsync(
            new NullForgivenInitializerAnalyzer(), new NullForgivenInitializerCodeFixProvider(), "RASK199", source, "RASK199_Remove");

        Assert.Contains("private string _app;", fixed_, StringComparison.Ordinal);
    }
}
