namespace Rask.Generators.Tests;

/// <summary>
///     A scoped stylesheet or script pairs with the one component of its file name in its folder; two such components
///     make the pairing arbitrary, so it is an error naming both (RASK016 for CSS, RASK018 for TypeScript), and nothing
///     is registered against either.
/// </summary>
public class AmbiguousScopedAssetTests
{
    private static readonly (string Path, string Source)[] TwoCounters =
    [
        ("/proj/Widgets/Counter.cs", Counter("Shop")),
        ("/proj/Widgets/OtherCounter.cs", Counter("Admin")),
    ];

    [Fact]
    public void A_stylesheet_two_same_named_components_in_its_folder_could_pair_with_is_RASK016_naming_both()
    {
        var run = GeneratorDriverFixture.Run(TwoCounters, new ComponentScopedCssGenerator(), [("/proj/Widgets/Counter.css", ".x { color: red; }")]);

        var refused = Assert.Single(run.Diagnostics, d => d.Id == "RASK016").GetMessage();
        Assert.Contains("Shop.Counter", refused, StringComparison.Ordinal);
        Assert.Contains("Admin.Counter", refused, StringComparison.Ordinal);
    }

    [Fact]
    public void A_script_two_same_named_components_in_its_folder_could_pair_with_is_RASK018_naming_both()
    {
        var run = GeneratorDriverFixture.RunScoped(TwoCounters, [("/proj/Widgets/Counter.ts", "export function go() {}")]);

        var refused = Assert.Single(run.Diagnostics, d => d.Id == "RASK018").GetMessage();
        Assert.Contains("Shop.Counter", refused, StringComparison.Ordinal);
        Assert.Contains("Admin.Counter", refused, StringComparison.Ordinal);
    }

    private static string Counter(string ns) =>
        $$"""
          namespace {{ns}};
          public sealed class Counter : Rask.Core.Component
          {
              protected override Rask.Core.Component? Render() => this;
          }
          """;
}
