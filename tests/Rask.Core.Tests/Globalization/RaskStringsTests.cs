using System.Globalization;
using Rask.Core.Globalization;
using Rask.Core.Live;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Core.Tests.Globalization;

using static Rask.Markup;

// The framework's own text: the app's translation first, then a library's, then the English at the call
// site. One process-wide chain, so these share CultureFlowTests' collection and never overlap it.
[Collection(CultureCollection.Name)]
public partial class RaskStringsTests : IDisposable
{
    private static readonly CultureInfo Hungarian = CultureInfo.GetCultureInfo("hu-HU");

    private readonly IDisposable _cultures = RaskCulture.UseInFlow(true);

    public void Dispose()
    {
        RaskStrings.ResetForTests();
        _cultures.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    [RestoreCulture]
    public void With_no_source_the_english_is_written_with_its_values()
    {
        CultureInfo.CurrentUICulture = Hungarian;

        var text = RaskStrings.Get(RaskString.PaginationSummary, "Showing {0} to {1} of {2} results", 1, 10, 13);

        Assert.Equal("Showing 1 to 10 of 13 results", text);
    }

    [Fact]
    [RestoreCulture]
    public void A_key_pinned_above_a_gap_in_the_numbers_writes_its_english_with_its_values()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");

        var unknown = RaskStrings.Get(RaskString.CultureUnknown, "\"{0}\" is no culture Unicode CLDR has data for.", "tlh");
        var refused = RaskStrings.Get(RaskString.ValidationInUseBy, "The {0} cannot be deleted: a {1} refers to it.", "tank", "fueling");

        Assert.Equal(336, (int)RaskString.CultureUnknown);
        Assert.Equal("\"tlh\" is no culture Unicode CLDR has data for.", unknown);
        Assert.Equal("The tank cannot be deleted: a fueling refers to it.", refused);
    }

    [Fact]
    [RestoreCulture]
    public void A_key_pinned_above_a_gap_in_the_numbers_is_written_in_english()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");

        // The highest number, above as many keys as there are while 232 and 233 stay retired.
        var text = RaskStrings.Get(RaskString.ClearUndo, "Undo");

        Assert.True((int)RaskString.ClearUndo >= Enum.GetValues<RaskString>().Length, "the key is no longer above a gap");
        Assert.Equal("Undo", text);
    }

    [Fact]
    [RestoreCulture]
    public void A_translation_puts_the_values_in_its_own_order()
    {
        CultureInfo.CurrentUICulture = Hungarian;
        RaskStrings.UseSource(new Table("hu", (RaskString.PaginationSummary, "Összesen {2}, ebből {0}–{1}")));

        var text = RaskStrings.Get(RaskString.PaginationSummary, "Showing {0} to {1} of {2} results", 1, 10, 13);

        Assert.Equal("Összesen 13, ebből 1–10", text);
    }

    [Fact]
    public void The_english_of_the_highest_pinned_key_is_written()
    {
        // The key's own English, as its one call site writes it (ShownWrites, Rask.Data): a key's template is kept from the
        // first call that writes it, so a test that wrote other English here would read whichever call came first.
        var highest = Enum.GetValues<RaskString>()[^1];

        var text = RaskStrings.Get(highest, "Someone deleted this meanwhile.");

        Assert.Equal(RaskString.DeletedMeanwhile, highest);
        Assert.Equal("Someone deleted this meanwhile.", text);
    }

    [Fact]
    [RestoreCulture]
    public void A_translated_value_is_written_in_the_visitors_culture()
    {
        (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (Hungarian, Hungarian);
        RaskStrings.UseSource(new Table("hu", (RaskString.OtpCharacter, "{0:N1} / {1}")));

        var text = RaskStrings.Get(RaskString.OtpCharacter, "{0} of {1}", 2.5, 5);

        Assert.Equal("2,5 / 5", text);
    }

    [Fact]
    [RestoreCulture]
    public void The_english_writes_its_values_the_same_in_every_culture()
    {
        (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (Hungarian, Hungarian);
        RaskStrings.UseSource(new Table("hu"));

        var text = RaskStrings.Get(RaskString.OtpCharacter, "{0} of {1}", 2.5, 5);

        Assert.Equal("2.5 of 5", text);
    }

    [Theory]
    [InlineData("{0} / {1} / {2}")]
    [InlineData("{0} of {")]
    [RestoreCulture]
    public void A_translation_the_text_cannot_fill_is_passed_over_for_the_english(string broken)
    {
        CultureInfo.CurrentUICulture = Hungarian;
        RaskStrings.UseSource(new Table("hu", (RaskString.OtpCharacter, broken)));

        var text = RaskStrings.Get(RaskString.OtpCharacter, "{0} of {1}", 2, 5);

        Assert.Equal("2 of 5", text);
    }

    [Fact]
    [RestoreCulture]
    public void A_library_translates_what_the_app_has_not()
    {
        CultureInfo.CurrentUICulture = Hungarian;
        RaskStrings.UseLibrarySource(new Table("hu", (RaskString.SelectEmpty, "Nincs találat"), (RaskString.ModalClose, "Ablak bezárása")));
        RaskStrings.UseSource(new Table("hu", (RaskString.ModalClose, "Bezárás")));

        var fromLibrary = RaskStrings.Get(RaskString.SelectEmpty, "No results found");
        var fromApp = RaskStrings.Get(RaskString.ModalClose, "Close modal");
        var fromNeither = RaskStrings.Get(RaskString.SelectLoading, "Loading...");

        Assert.Equal("Nincs találat", fromLibrary);
        Assert.Equal("Bezárás", fromApp);
        Assert.Equal("Loading...", fromNeither);
    }

    [Fact]
    [RestoreCulture]
    public void A_library_is_silent_until_the_app_names_its_languages()
    {
        // Without that list the language is the machine's: an English app on a Hungarian server would
        // otherwise draw a Hungarian pager.
        CultureInfo.CurrentUICulture = Hungarian;
        RaskStrings.UseLibrarySource(new Table("hu", (RaskString.SelectEmpty, "Nincs találat")));
        using var off = RaskCulture.UseInFlow(false);

        var text = RaskStrings.Get(RaskString.SelectEmpty, "No results found");

        Assert.Equal("No results found", text);
    }

    [Fact]
    [RestoreCulture]
    public void Reading_a_library_translation_marks_the_component_so_a_language_switch_repaints_it()
    {
        RaskStrings.UseLibrarySource(new Table("hu", (RaskString.SelectEmpty, "Nincs találat")));
        var reader = new EmptyRow { RenderHandle = new FixedCultureHandle(Hungarian) };

        string html;
        using (LiveRenderContext.Begin(reader))
        {
            html = System.Net.WebUtility.HtmlDecode(reader.ToHtml());
        }

        Assert.Contains("Nincs találat", html, StringComparison.Ordinal);
        Assert.True(reader.ReadsAmbientStateInternal);
    }

    [Fact]
    [RestoreCulture]
    public void A_sentence_of_the_models_names_is_read_in_the_apps_language_under_an_english_reader()
    {
        using var off = RaskCulture.UseInFlow(false);
        RaskStrings.UseLibrarySource(CoreHungarian.Instance);
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
        var before = AppLanguage.Started;
        AppLanguage.Started = "hu";

        string refused;
        try
        {
            refused = RaskStrings.InAppLanguage(RaskString.ValidationInUseBy, "The {0} cannot be deleted: a {1} refers to it.", "partner", "felhasználó");
        }
        finally
        {
            AppLanguage.Started = before;
        }

        Assert.Equal(
            "A partner nem törölhető, mert felhasználó hivatkozik rá. Előbb törölje a rá hivatkozó tételeket, vagy állítsa át őket máshová.",
            refused);
    }

    // TA (2026-12-18): an app that names its language but lets no visitor choose another (no Rask:Cultures list, as in its
    // tests) read Rask's own text in English — a library spoke only the languages a culture service lists. With no
    // language to choose, the reader's is the app's.
    [Fact]
    [RestoreCulture]
    public void Rasks_own_text_is_read_in_the_apps_language_when_no_visitor_can_choose_another()
    {
        using var off = RaskCulture.UseInFlow(false);
        RaskStrings.UseLibrarySource(CoreHungarian.Instance);
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
        var before = AppLanguage.Started;
        AppLanguage.Started = "hu";

        string plain;
        string taken;
        try
        {
            plain = RaskStrings.Get(RaskString.ValidationTaken, "This is already taken.");
            taken = RaskStrings.Get(RaskString.ValidationNameTaken, "A {0} with this name already exists.", "tartály");
        }
        finally
        {
            AppLanguage.Started = before;
        }

        Assert.Equal("Ez már foglalt.", plain);
        Assert.Equal("Ilyen néven már létezik tartály.", taken);
    }

    // The other way round: an app whose language is not Hungarian reads the default text, whatever the machine speaks.
    [Fact]
    [RestoreCulture]
    public void Rasks_own_text_stays_the_default_when_the_apps_language_is_not_hungarian()
    {
        using var off = RaskCulture.UseInFlow(false);
        RaskStrings.UseLibrarySource(CoreHungarian.Instance);
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("hu-HU");
        var before = AppLanguage.Started;
        AppLanguage.Started = "en";

        string taken;
        try
        {
            taken = RaskStrings.Get(RaskString.ValidationNameTaken, "A {0} with this name already exists.", "tank");
        }
        finally
        {
            AppLanguage.Started = before;
        }

        Assert.Equal("A tank with this name already exists.", taken);
    }

    // Languages configured: a job or an outbox handler pushes the app's culture (RaskCultureScope.PushApp) and reads
    // Hungarian whatever the thread speaks, and a visitor who chose English is read in English.
    [Fact]
    [RestoreCulture]
    public void With_languages_configured_a_job_speaks_the_apps_language_and_a_visitor_their_own()
    {
        RaskStrings.UseLibrarySource(CoreHungarian.Instance);
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
        var before = AppLanguage.Started;
        RaskCulture.UseAppLanguage("hu");

        string job;
        string visitor;
        try
        {
            using (RaskCultureScope.PushApp())
            {
                job = RaskStrings.Get(RaskString.ValidationTaken, "This is already taken.");
            }

            using (RaskCultureScope.PushAppCulture(CultureInfo.GetCultureInfo("en")))
            {
                visitor = RaskStrings.Get(RaskString.ValidationTaken, "This is already taken.");
            }
        }
        finally
        {
            RaskCulture.UseAppLanguage(before ?? "en");
            AppLanguage.Started = before;
        }

        Assert.Equal("Ez már foglalt.", job);
        Assert.Equal("This is already taken.", visitor);
    }

    [Fact]
    [RestoreCulture]
    public void A_sentence_of_the_models_names_follows_the_reader_when_the_app_names_no_language()
    {
        RaskStrings.UseLibrarySource(CoreHungarian.Instance);
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
        var before = AppLanguage.Started;
        AppLanguage.Started = null;

        string refused;
        try
        {
            refused = RaskStrings.InAppLanguage(RaskString.ValidationInUseBy, "The {0} cannot be deleted: a {1} refers to it.", "tank", "fueling");
        }
        finally
        {
            AppLanguage.Started = before;
        }

        Assert.Equal("The tank cannot be deleted: a fueling refers to it.", refused);
    }

    private sealed class Table(string culture, params (RaskString Key, string Text)[] texts) : IRaskStringSource
    {
        public string? Get(RaskString key, string cultureTag) =>
            cultureTag.StartsWith(culture, StringComparison.Ordinal)
                ? texts.FirstOrDefault(text => text.Key == key).Text
                : null;
    }

    private sealed class FixedCultureHandle(CultureInfo culture) : IRenderHandle
    {
        public Task RequestRender() => Task.CompletedTask;

        CultureInfo IRenderHandle.Culture => culture;
        CultureInfo IRenderHandle.UICulture => culture;
    }

    private sealed class EmptyRow : Component
    {
        protected override Component Render() => Div[RaskStrings.Get(RaskString.SelectEmpty, "No results found")];
    }
}
