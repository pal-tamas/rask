using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     RASK364: a menu item's retired <c>.SignOut()</c> is an error, and the quick-fix writes the item that signs out in
///     one press — <c>Ui.MenuItem.Icon(Ui.IconName.ArrowRightStartOnRectangle).OnClick(() =&gt; User.SignOut())["Kijelentkezés"]</c>.
///     Compiled against the kit itself, which no longer has the step.
/// </summary>
public class RetiredMenuItemSignOutTests
{
    private const string Fixed = "Ui.MenuItem.Icon(Ui.IconName.ArrowRightStartOnRectangle).OnClick(() => User.SignOut())";

    [Fact]
    public async Task A_menu_items_SignOut_is_RASK364_naming_the_one_press_item()
    {
        var source = """
            namespace App
            {
                using Rask;

                public static class Layout
                {
                    public static object Item() => Ui.MenuItem.Href("/kilepes").SignOut();
                }
            }
            """;

        var d = Assert.Single(await Diagnostics(source));

        Assert.Equal("RASK364", d.Id);
        Assert.Equal(DiagnosticSeverity.Error, d.Severity);
        Assert.Contains("User.SignOut()", d.GetMessage(), StringComparison.Ordinal);
        Assert.Equal("Ui.MenuItem.Href(\"/kilepes\").SignOut()", d.Location.SourceTree!.GetText(TestContext.Current.CancellationToken).ToString(d.Location.SourceSpan));
    }

    [Fact]
    public async Task Another_types_SignOut_and_one_with_arguments_are_not_reported()
    {
        var source = """
            namespace App
            {
                public sealed class Session
                {
                    public void SignOut() { }

                    public void SignOut(string returnUrl) { }
                }

                public static class Layout
                {
                    public static void Leave(Session session)
                    {
                        session.SignOut();
                        session.SignOut("/bye");
                    }
                }
            }
            """;

        var found = await Diagnostics(source);

        Assert.Empty(found);
    }

    [Fact]
    public async Task The_fix_writes_the_one_press_item_in_place_of_the_whole_item()
    {
        var source = """
            namespace App
            {
                using Rask;

                public static class Layout
                {
                    public static object Item() => Ui.MenuItem.Icon(Ui.IconName.Cog6Tooth).Href("/kilepes").SignOut();
                }
            }
            """;

        var fixhed = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new RetiredMenuItemSignOutAnalyzer(), new RetiredMenuItemSignOutCodeFixProvider(), "RASK364", source);

        Assert.Contains("public static object Item() => " + Fixed + "[\"Kijelentkezés\"];", fixhed, StringComparison.Ordinal);
        Assert.DoesNotContain("/kilepes", fixhed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_fix_keeps_the_words_the_item_already_had()
    {
        var source = """
            namespace App
            {
                using Rask;

                public static class Layout
                {
                    public static object Item() => Ui.MenuItem.Href("/logout").SignOut()["Log out"];
                }
            }
            """;

        var fixhed = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new RetiredMenuItemSignOutAnalyzer(), new RetiredMenuItemSignOutCodeFixProvider(), "RASK364", source);

        Assert.Contains("public static object Item() => " + Fixed + "[\"Log out\"];", fixhed, StringComparison.Ordinal);
    }

    private static async Task<ImmutableArray<Diagnostic>> Diagnostics(string source) =>
        await CSharpCompilation.Create(
                "Test",
                [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
                GeneratorDriverFixture.BuildReferences(),
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable))
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new RetiredMenuItemSignOutAnalyzer()))
            .GetAnalyzerDiagnosticsAsync();
}
