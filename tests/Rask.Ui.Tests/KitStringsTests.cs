using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Globalization;
using Rask.UiTests.Flux;

namespace Rask.UiTests;

using static Rask.UiTests.Markup;

/// <summary>
///     The kit's fixed text — a pager's summary, a select's "No results found", the name of a close button —
///     is read from the <c>RaskStrings</c> catalog: the app's translation, then the kit's own Hungarian, then
///     the English at the call site.
/// </summary>
public partial class KitStringsTests
{
    private static readonly string Kit = Path.Combine(RepoRoot.FullPath, "src", "Rask.Ui");

    // Prose a kit source may hold that no visitor reads as language. Anything else must go through RaskStrings.
    private static readonly HashSet<string> NotText = new(StringComparer.Ordinal)
    {
        // Key caps and key lists.
        "Ctrl", "Win", "Alt", "Shift", "Enter", "Enter ArrowUp ArrowDown Home End PageUp PageDown", "Enter Space ArrowUp ArrowDown",
        "Space ArrowUp ArrowDown", "Arrows", "Arrows Home End PageUp PageDown", "Arrows Home End PageUp PageDown Space Enter",
        // A mode's name in a developer's exception message, and the shape of a link rather than a word.
        "Single", "https://...",
    };

    [Fact]
    public void A_visitor_who_reads_english_sees_what_flux_shows()
    {
        var pager = Ui.Pagination.Paginator(new UiPaginator { Page = 1, PerPage = 10, Total = 13 });

        var html = KitCulture.In("en-US", pager.ToHtml).AsText();

        Assert.Contains("Showing 1 to 10 of 13 results", html, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"« Previous\"", html, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Next »\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_hungarian_visitor_gets_a_hungarian_pager_with_no_catalog_in_the_app()
    {
        var pager = Ui.Pagination.Paginator(new UiPaginator { Page = 2, PerPage = 10, Total = 13 });

        var html = KitCulture.In("hu-HU", pager.ToHtml).AsText();

        Assert.Contains("13 találatból 11–13.", html, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"« Előző\"", html, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Következő »\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Showing", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("select", "Nincs találat", "No results found")]
    [InlineData("select", "Keresés…", "Search...")]
    [InlineData("date-picker", "Válasszon dátumot", "Select a date")]
    [InlineData("date-picker", "Válasszon időszakot", "Select a date range")]
    [InlineData("date-picker", "Elmúlt 7 nap", "Last 7 Days")]
    [InlineData("date-picker", "Mégse", "Cancel")]
    [InlineData("calendar", "Következő hónap", "Next month")]
    [InlineData("time-picker", "Válasszon időpontot", "Select a time")]
    [InlineData("datetime-picker", "Válasszon dátumot és időpontot", "Select a date and time")]
    [InlineData("datetime-picker", "A végének a kezdet utánra kell esnie", "End must be after start")]
    [InlineData("datetime-picker", "Kiválasztás", "Select")]
    [InlineData("color-picker", "Színminták", "Color swatches")]
    [InlineData("color-picker", "Szín felvétele a képernyőről", "Pick a color from the screen")]
    [InlineData("editor", "Félkövér", "Bold")]
    [InlineData("editor", "Formázott szövegszerkesztő", "Rich text editor")]
    [InlineData("input", "Mező törlése", "Clear input")]
    [InlineData("modal", "Ablak bezárása", "Close modal")]
    [InlineData("file-upload", "Fájl eltávolítása", "Remove file")]
    [InlineData("otp-input", "1. karakter, összesen 6", "Character 1 of 6")]
    [InlineData("slider", ", a tartomány eleje", " start range")]
    public void The_kit_speaks_hungarian_wherever_flux_writes_its_own_text(string page, string hungarian, string english)
    {
        var parity = Parities().Single(parity => string.Equals(parity.Page, page, StringComparison.Ordinal));

        var inEnglish = KitCulture.In("en-US", () => Render(parity));
        var inHungarian = KitCulture.In("hu-HU", () => Render(parity));

        Assert.Contains(english, inEnglish, StringComparison.Ordinal);
        Assert.Contains(hungarian, inHungarian, StringComparison.Ordinal);
    }

    [Fact]
    public void The_leave_dialog_asks_each_visitor_in_their_own_language()
    {
        // That a switch of language repaints a drawn one is the mark RaskStrings leaves on its reader,
        // which RaskStringsTests in Rask.Core.Tests holds.
        var first = KitCulture.In("en-US", () => Ui.ConfirmLeave.ToHtml());
        var switched = KitCulture.In("hu-HU", () => Ui.ConfirmLeave.ToHtml());

        Assert.Contains(">Stay<", first, StringComparison.Ordinal);
        Assert.Contains(">Leave<", first, StringComparison.Ordinal);
        Assert.Contains(">Maradok<", switched, StringComparison.Ordinal);
        Assert.Contains(">Elhagyom<", switched, StringComparison.Ordinal);
        Assert.DoesNotContain(">Stay<", switched, StringComparison.Ordinal);
    }

    [Fact]
    public void A_form_that_asks_before_it_is_left_with_no_question_of_its_own_asks_the_frameworks_in_each_language()
    {
        var model = new LeaveModel();

        var english = KitCulture.In("en-US", () => Form.Model(model).ConfirmLeave().ToHtml());
        var hungarian = KitCulture.In("hu-HU", () => Form.Model(model).ConfirmLeave().ToHtml()).AsText();

        Assert.Contains("data-rask-confirm-leave=\"Leave without saving?\"", english, StringComparison.Ordinal);
        Assert.Contains("data-rask-confirm-leave=\"Biztos elhagyja mentés nélkül az oldalt?\"", hungarian, StringComparison.Ordinal);
    }

    private sealed class LeaveModel
    {
        public string Note { get; set; } = "";
    }

    [Fact]
    public void The_confirm_dialog_asks_each_visitor_in_their_own_language()
    {
        var first = KitCulture.In("en-US", () => Ui.Confirm.ToHtml());
        var switched = KitCulture.In("hu-HU", () => Ui.Confirm.ToHtml()).AsText();

        Assert.Contains(">Confirm</div>", first, StringComparison.Ordinal);
        Assert.Contains(">No<", first, StringComparison.Ordinal);
        Assert.Contains(">Yes<", first, StringComparison.Ordinal);
        Assert.Contains(">Megerősítés</div>", switched, StringComparison.Ordinal);
        Assert.Contains(">Nem<", switched, StringComparison.Ordinal);
        Assert.Contains(">Igen<", switched, StringComparison.Ordinal);
    }

    [Fact]
    public void What_the_app_passes_in_is_said_as_given_in_every_language()
    {
        var dialog = Ui.ConfirmLeave.Stay("Nem").Leave("Igen");

        var html = KitCulture.In("hu-HU", dialog.ToHtml);

        Assert.Contains(">Nem<", html, StringComparison.Ordinal);
        Assert.Contains(">Igen<", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_field_that_must_be_filled_says_so_in_hungarian_though_no_kit_component_asks()
    {
        const string english = "This field is required.";

        var hungarian = KitCulture.In("hu-HU", () => RaskStrings.Get(RaskString.ValidationRequired, english));
        var elsewhere = KitCulture.In("en-US", () => RaskStrings.Get(RaskString.ValidationRequired, english));

        Assert.Equal("Kötelező kitölteni.", hungarian);
        Assert.Equal(english, elsewhere);
    }

    [Fact]
    public void The_tab_of_the_error_page_that_stands_in_for_the_app_is_titled_in_the_visitors_language()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
#pragma warning disable RASK014 // the host wraps the app in the root boundary: here the test is the host
        string Document() => new global::Rask.Core.Live.RootErrorBoundary(new AppThatThrows()).RenderAsLiveRoot(services).AsText();
#pragma warning restore RASK014

        var hungarian = KitCulture.In("hu-HU", Document);
        var english = KitCulture.In("en-US", Document);

        Assert.Contains(">Application error</title>", english, StringComparison.Ordinal);
        Assert.Contains("Hiba történt", hungarian, StringComparison.Ordinal);
        Assert.Equal("Alkalmazáshiba", Regex.Match(hungarian, "<title[^>]*>([^<]*)<").Groups[1].Value);
        Assert.DoesNotContain("Application error", hungarian, StringComparison.Ordinal);
    }

    [Fact]
    public void The_built_in_not_found_page_speaks_hungarian_to_a_hungarian_visitor_and_english_otherwise()
    {
        using var services = new ServiceCollection()
            .AddSingleton(new global::Rask.Core.Routing.RouteState { Path = "/nincs/ilyen" }).BuildServiceProvider();
#pragma warning disable RASK014 // the host wraps the app in the root boundary: here the test is the host
        string Document() => new global::Rask.Core.Live.RootErrorBoundary(new AppWithNoSuchPage()).RenderAsLiveRoot(services).AsText();
#pragma warning restore RASK014

        var hungarian = KitCulture.In("hu-HU", Document);
        var english = KitCulture.In("en-US", Document);

        Assert.Equal("Az oldal nem található", Regex.Match(hungarian, "<title[^>]*>([^<]*)<").Groups[1].Value);
        Assert.Matches("<h1[^>]*>Az oldal nem található</h1>", hungarian);
        Assert.Matches("Ezen a címen nincs oldal: <code[^>]*>/nincs/ilyen</code></p>", hungarian);
        Assert.Matches("<a[^>]*>Vissza a kezdőlapra</a>", hungarian);
        Assert.Equal("Page not found", Regex.Match(english, "<title[^>]*>([^<]*)<").Groups[1].Value);
        Assert.Matches("No route is registered for <code[^>]*>/nincs/ilyen</code>\\.</p>", english);
        Assert.Matches("<a[^>]*>Back to home</a>", english);
        Assert.DoesNotContain("Page not found", hungarian, StringComparison.Ordinal);
    }

    [global::Rask.Core.SkipFactory]
    private sealed class AppWithNoSuchPage : global::Rask.Core.Component
    {
#pragma warning disable RASK014 // the router draws this page for a path nothing answers: here the test does
        protected override global::Rask.Core.Component? Render() => new global::Rask.Core.Components.DefaultNotFoundPage();
#pragma warning restore RASK014
    }

    [global::Rask.Core.SkipFactory]
    private sealed class AppThatThrows : global::Rask.Core.Component
    {
        protected override global::Rask.Core.Component? Render() => throw new InvalidOperationException("db.internal");
    }

    [Fact]
    public void The_error_page_tells_a_hungarian_visitor_in_hungarian_and_nothing_of_the_exception()
    {
#pragma warning disable RASK014 // the page is [SkipFactory]: the framework draws it, and here so does the test
        var page = new global::Rask.Core.Components.DefaultErrorPage(
            new InvalidOperationException("Password=hunter2", new TimeoutException("db.internal")), isDevelopment: false, () => { });
#pragma warning restore RASK014

        var english = KitCulture.In("en-US", page.ToHtml).AsText();
        var hungarian = KitCulture.In("hu-HU", page.ToHtml).AsText();

        Assert.Contains("Something went wrong", english, StringComparison.Ordinal);
        Assert.Contains("The problem has been recorded. If it keeps happening, quote this reference: ", english, StringComparison.Ordinal);
        Assert.Contains("Hiba történt", hungarian, StringComparison.Ordinal);
        Assert.Contains("A hibát rögzítettük. Ha újra előfordul, erre az azonosítóra hivatkozzon: ", hungarian, StringComparison.Ordinal);
        Assert.Contains(">Újrapróbálom<", hungarian, StringComparison.Ordinal);
        Assert.Contains(">Az oldal újratöltése<", hungarian, StringComparison.Ordinal);
        Assert.All((string[])[english, hungarian], html => Assert.DoesNotContain("hunter2", html, StringComparison.Ordinal));
        Assert.All((string[])[english, hungarian], html => Assert.DoesNotContain("Exception", html, StringComparison.Ordinal));
    }

    [Fact]
    public void A_key_in_the_apps_own_catalog_is_used_over_the_kits()
    {
        // Slovakia's Hungarian, which no other test reads: the app's source is process-wide.
        RaskStrings.UseSource(new AppCatalog("hu-SK", RaskString.PaginationPrevious, "Vissza"));
        var pager = Ui.Pagination.Paginator(new UiPaginator { Page = 2, PerPage = 10, Total = 13 });

        var html = KitCulture.In("hu-SK", pager.ToHtml).AsText();

        Assert.Contains("aria-label=\"Vissza\"", html, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Következő »\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Asking_in_a_language_the_kit_has_no_catalog_for_allocates_nothing()
    {
        // The render path of every English page: the kit's Hungarian is registered and is not the answer.
        var kitIsLoaded = Ui.ConfirmLeave.ToHtml();
        var warm = KitCulture.In("en-US", () => RaskStrings.Get(RaskString.SelectEmpty, "No results found"));

        var allocated = KitCulture.In("en-US", () =>
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 1000; i++)
            {
                _ = RaskStrings.Get(RaskString.SelectEmpty, "No results found");
            }

            return (GC.GetAllocatedBytesForCurrentThread() - before).ToString(System.Globalization.CultureInfo.InvariantCulture);
        });

        Assert.NotEmpty(kitIsLoaded);
        Assert.Equal("No results found", warm);
        Assert.Equal("0", allocated);
    }

    [Fact]
    public void Every_key_the_kit_reads_has_a_hungarian_and_the_file_holds_no_other()
    {
        var read = KitEnglish().Keys.Concat(ReadOutsideTheKit).Order(StringComparer.Ordinal);

        var translated = KitHungarian().Keys.Order(StringComparer.Ordinal);

        Assert.Equal(read, translated);
    }

    [Fact]
    public void Every_key_is_documented_with_the_english_its_call_site_writes()
    {
        var docs = File.ReadAllText(Path.Combine(RepoRoot.FullPath, "docs", "localization.md"));
        var documented = DocumentedRow().Matches(docs).ToDictionary(row => row.Groups[1].Value, row => row.Groups[2].Value, StringComparer.Ordinal);

        var written = KitEnglish();

        Assert.Equal(Enum.GetNames<RaskString>().Order(StringComparer.Ordinal), documented.Keys.Order(StringComparer.Ordinal));
        Assert.All(written, text => Assert.Equal(documented[text.Key], text.Value));
    }

    [Fact]
    public void A_key_says_the_same_english_wherever_the_kit_reads_it()
    {
        var sites = KitSources().SelectMany(source => CallSite().Matches(source.Routed).Select(site => (Key: site.Groups[1].Value, English: site.Groups[2].Value)));

        var disagreeing = sites.GroupBy(site => site.Key, StringComparer.Ordinal)
            .Where(key => key.Select(site => site.English).Distinct(StringComparer.Ordinal).Count() > 1)
            .Select(key => key.Key);

        Assert.Empty(disagreeing);
    }

    [Fact]
    public void No_kit_source_writes_english_prose_past_the_catalog()
    {
        // What this sees: a string literal that reads as English prose (a capitalised word, then more or
        // nothing), and any literal handed straight to a name, a placeholder, a title, an alt or a tooltip.
        // What it cannot: text in lower case that reaches the page through a variable ("selected", "mm"),
        // text put together from pieces, and anything a script or a stylesheet writes.
        var stray = new List<string>();
        foreach (var (file, _, unrouted) in KitSources())
        {
            stray.AddRange(
                from literal in Prose().Matches(unrouted).Concat(Sink().Matches(unrouted))
                let text = literal.Groups[1].Value
                where text.Length > 0 && !NotText.Contains(text)
                select $"{file}: \"{text}\"");
        }

        Assert.Empty(stray.Distinct(StringComparer.Ordinal));
    }

    private static List<FluxParity> Parities() =>
        typeof(FluxParity).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && type.IsSubclassOf(typeof(FluxParity)))
            .Select(type => (FluxParity)Activator.CreateInstance(type)!)
            .ToList();

    private static string Render(FluxParity parity) =>
        string.Concat(parity.Examples().Select(example => example.Example.ToHtml())).AsText();

    // Keys no kit source reads, whose Hungarian the kit carries all the same: a generated model asks for
    // them, in the app's own assembly.
    private static readonly string[] ReadOutsideTheKit =
    [
        nameof(RaskString.ValidationRequired), nameof(RaskString.ValidationWholeNumber), nameof(RaskString.ValidationNumber),
        nameof(RaskString.ValidationNumberRange), nameof(RaskString.ValidationDate), nameof(RaskString.ValidationTime),
        nameof(RaskString.ValidationColor),
        // A form's list of ids or of rows: the generated model and Rask.Data's refused id.
        nameof(RaskString.ValidationNotFound), nameof(RaskString.ValidationDuplicateRow),
        // A reference, or an id an operation is handed, that names no row: Rask.Data's "No such vehicle.".
        nameof(RaskString.ValidationNoSuch),
        // A save over an aggregate somebody else saved since it was read: Rask.Data's whole-form refusal.
        nameof(RaskString.ValidationChangedSince), nameof(RaskString.ValidationDeletedSince),
        // A unique rule or a refused delete that names a row, when none is the reader's to name: Rask.Data's neutral sentences.
        nameof(RaskString.ValidationTaken), nameof(RaskString.ValidationInUse),
        nameof(RaskString.FormSaveFailed),
        nameof(RaskString.ErrorHeading), nameof(RaskString.ErrorTryAgain), nameof(RaskString.ErrorReload), nameof(RaskString.ErrorReference),
        nameof(RaskString.HandlerFailed),
        // A handler's [Authorize] refusing the person: the dispatch's toast. (A page's is Ui.Forbidden's, which the kit reads.)
        nameof(RaskString.HandlerForbidden),
        nameof(RaskString.ErrorTitle),
        // The built-in not-found page without the kit: its title and its sentence with the path. (The way home is Ui.NotFound's too.)
        nameof(RaskString.NotFoundTitle), nameof(RaskString.NotFoundBody),
        // The reconnect overlay: the Server host writes them on the runtime's script (ConnectionTexts).
        nameof(RaskString.ConnectionReconnecting), nameof(RaskString.ConnectionOffline), nameof(RaskString.ConnectionStillTrying),
        nameof(RaskString.ConnectionRetry), nameof(RaskString.ConnectionReload), nameof(RaskString.ConnectionUpdating),
        nameof(RaskString.ConnectionAuthenticating), nameof(RaskString.ConnectionSessionTimedOut),
        // A printed PDF's page numbers: Rask.Pdf writes them into the foot it hands Chromium.
        nameof(RaskString.PdfPageNumber),
        // A DataAnnotations attribute with no message of its own, and Rules: Core's validation words them.
        nameof(RaskString.ValidationTooLong), nameof(RaskString.ValidationTooShort), nameof(RaskString.ValidationLength),
        nameof(RaskString.ValidationTooMany), nameof(RaskString.ValidationTooFew), nameof(RaskString.ValidationCount),
        nameof(RaskString.ValidationBetween), nameof(RaskString.ValidationAboveAndAtMost), nameof(RaskString.ValidationAtLeastAndBelow),
        nameof(RaskString.ValidationAboveAndBelow), nameof(RaskString.ValidationEmail), nameof(RaskString.ValidationPhone),
        nameof(RaskString.ValidationUrl), nameof(RaskString.ValidationCreditCard), nameof(RaskString.ValidationPattern),
        nameof(RaskString.ValidationMatch), nameof(RaskString.ValidationFileType), nameof(RaskString.ValidationNotAllowed),
        nameof(RaskString.ValidationBase64), nameof(RaskString.ValidationInvalid),
        // A value object declared from Number, Integer or Range: the app's generated module initializer words its rules.
        nameof(RaskString.ValidationNumberMin), nameof(RaskString.ValidationNumberMax), nameof(RaskString.ValidationDecimals),
        nameof(RaskString.ValidationRangeNotBefore), nameof(RaskString.ValidationRangeAfter),
        // A value object declared from Url: Core's value words say it.
        nameof(RaskString.ValidationWebAddress),
        // A value object declared from FileValue: Core's value words say what it refuses.
        nameof(RaskString.ValidationFileEmpty), nameof(RaskString.ValidationFileTooLarge), nameof(RaskString.ValidationFileContent),
        // FluentValidation's GreaterThan, LessThan, Length(n) and PrecisionScale: Rask.Validation.FluentValidation words them.
        nameof(RaskString.ValidationAbove), nameof(RaskString.ValidationBelow), nameof(RaskString.ValidationExactLength),
        nameof(RaskString.ValidationDigits),
        // A form's .ConfirmLeave() with no question of its own: Core's chain step asks it.
        nameof(RaskString.ConfirmLeaveQuestion),
        // Rask.Values' Currency, Country, Pricing and Money: Core's refusals say them.
        nameof(RaskString.MoneyCurrencyUnknown), nameof(RaskString.MoneyCountryUnknown), nameof(RaskString.MoneyPricingRate),
        nameof(RaskString.MoneyPricingNet), nameof(RaskString.MoneyCurrencyMismatch),
    ];

    // Key → English, from every RaskStrings.Get in the kit's sources.
    private static Dictionary<string, string> KitEnglish() =>
        KitSources()
            .SelectMany(source => CallSite().Matches(source.Routed))
            .GroupBy(site => site.Groups[1].Value, StringComparer.Ordinal)
            .ToDictionary(key => key.Key, key => key.First().Groups[2].Value, StringComparer.Ordinal);

    private static Dictionary<string, string> KitHungarian()
    {
        using var catalog = JsonDocument.Parse(File.ReadAllText(Path.Combine(Kit, "Resources", "RaskStrings.hu.json")));
        return catalog.RootElement.EnumerateObject().ToDictionary(entry => entry.Name, entry => entry.Value.GetString()!, StringComparer.Ordinal);
    }

    // Each source as written, and with what is not page text taken out: comments, attributes, the messages
    // of exceptions, and every literal that already goes through RaskStrings.
    private static IEnumerable<(string File, string Routed, string Unrouted)> KitSources() =>
        from path in Directory.EnumerateFiles(Kit, "*.cs", SearchOption.TopDirectoryOnly)
        let file = Path.GetFileName(path)
        where !file.StartsWith("UiIconPaths", StringComparison.Ordinal)
        // Unicode CLDR's names of the countries, data and not the kit's words: the phone engine names them in
        // the page's own language once it runs, as the library it drives does.
        where file != "UiPhoneCountries.g.cs"
        let code = Comment().Replace(File.ReadAllText(path), string.Empty)
        select (file, code, CallSite().Replace(WithoutExceptions(code), "RaskStrings.Get("));

    private static string WithoutExceptions(string code)
    {
        for (var at = code.IndexOf("Exception(", StringComparison.Ordinal); at >= 0; at = code.IndexOf("Exception(", at, StringComparison.Ordinal))
        {
            var end = Closing(code, at + "Exception".Length);
            code = code.Remove(at, end - at);
        }

        return code;
    }

    // The index after the parenthesis that closes the one at `open`, with string literals stepped over.
    private static int Closing(string code, int open)
    {
        var depth = 0;
        for (var i = open; i < code.Length; i++)
        {
            switch (code[i])
            {
                case '"':
                    i = code.IndexOf('"', i + 1);
                    while (code[i - 1] == '\\')
                    {
                        i = code.IndexOf('"', i + 1);
                    }

                    break;
                case '(':
                    depth++;
                    break;
                case ')' when --depth == 0:
                    return i + 1;
            }
        }

        return code.Length;
    }

    [GeneratedRegex(@"^\s*(//|\[).*$", RegexOptions.Multiline)]
    private static partial Regex Comment();

    [GeneratedRegex("""RaskStrings\.Get\(\s*RaskString\.(\w+),\s*"((?:[^"\\]|\\.)*)"[,)]""")]
    private static partial Regex CallSite();

    [GeneratedRegex("""(?<![\w.])\$?"((?:&[a-z]+; )?[A-Z][a-z]+(?:(?:[ ,!?:…]|\.(?= |"))(?:[^"\\]|\\.)*)?)"(?!\s*=>)""")]
    private static partial Regex Prose();

    [GeneratedRegex("""(?:\.Aria\("(?:label|valuetext|description|roledescription|placeholder)",|\["(?:label|valuetext|placeholder|title)"\] =|\("(?:title|placeholder|alt|aria-label)",|\.(?:AriaLabel|Placeholder|Title|Alt|Content)\()\s*\$?"((?:[^"\\]|\\.)*[A-Za-z](?:[^"\\]|\\.)*)"\s*[,)\];]""")]
    private static partial Regex Sink();

    [GeneratedRegex(@"^\| `(\w+)` \| [^|]+ \| `(.+)` \|$", RegexOptions.Multiline)]
    private static partial Regex DocumentedRow();

    private sealed class AppCatalog(string culture, RaskString key, string text) : IRaskStringSource
    {
        public string? Get(RaskString asked, string cultureTag) =>
            asked == key && string.Equals(cultureTag, culture, StringComparison.Ordinal) ? text : null;
    }
}
