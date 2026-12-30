using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Globalization;
using Rask.Testing;
using Rask.Values;

namespace UiTests;

/// <summary>What the kit says itself is said in the reader's language: English, and Hungarian from its own file.</summary>
public sealed partial class KitWordsTests : ComponentTest
{
    // An app's languages are the process's, with no way back: on for every test here, which reads English unless it says otherwise.
    [ModuleInitializer]
    internal static void AnAppThatShipsEnglishAndHungarian()
    {
        new ServiceCollection().AddRaskCulture(options =>
        {
            options.SupportedCultures.Add(Culture.En);
            options.SupportedCultures.Add(Culture.Hu);
        });
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo("en-US");
    }

    [Theory]
    [InlineData("en-US", "pagination", "Go to previous page", "Previous", "Go to next page", "Next")]
    [InlineData("hu-HU", "lapozás", "Ugrás az előző oldalra", "Előző", "Ugrás a következő oldalra", "Következő")]
    public void A_row_of_pages_is_said_in_the_readers_language(string language, string row, string back, string previous, string on, string next)
    {
        var page = In(language, () => Render(Ui.Pagination[Ui.PaginationPrevious.Href("#1"), Ui.PaginationNext.Href("#3")]));

        var links = page.FindAll("a");

        Assert.Equal(row, page.Find("nav").Attribute("aria-label"));
        Assert.Equal([back, on], links.Select(l => l.Attribute("aria-label")));
        Assert.Equal([previous, next], links.Select(l => l.TextContent.Trim()));
    }

    [Theory]
    [InlineData("en-US", "breadcrumb", "More")]
    [InlineData("hu-HU", "morzsamenü", "Továbbiak")]
    public void A_breadcrumb_is_said_in_the_readers_language(string language, string trail, string more)
    {
        var page = In(language, () => Render(Ui.Breadcrumb[Ui.BreadcrumbEllipsis]));

        Assert.Equal(trail, page.Find("nav").Attribute("aria-label"));
        Assert.Contains(more, page.Find("[data-slot=\"breadcrumb-ellipsis\"]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_word_the_kit_asks_for_has_its_hungarian_and_the_file_holds_no_other()
    {
        var kit = Path.Combine(Repo(), "src", "Rask.Ui");
        var asked = Directory.EnumerateFiles(kit, "*.cs", SearchOption.AllDirectories)
            .Where(f => !Regex.IsMatch(f, @"[\\/](obj|bin)[\\/]", RegexOptions.None, TimeSpan.FromSeconds(1)))
            .SelectMany(f => Asked().Matches(File.ReadAllText(f)).Select(static m => m.Groups[1].Value))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(kit, "Resources", "RaskStrings.hu.json")));

        var said = file.RootElement.EnumerateObject().Select(static e => e.Name).Order(StringComparer.Ordinal);

        Assert.Equal(asked, said);
    }

    private static T In<T>(string language, Func<T> render)
    {
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        try
        {
            return render();
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    private static string Repo([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    [GeneratedRegex(@"RaskString\.(\w+),")]
    private static partial Regex Asked();
}
