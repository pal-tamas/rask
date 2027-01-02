using System.Text.RegularExpressions;
using Rask.Core.Globalization;

namespace Rask.Core.Tests.Globalization;

/// <summary>
///     Core says the framework's own sentences in Hungarian itself: an app with no kit (an API, a job host, plain markup)
///     refuses, fails and reconnects in Hungarian too.
/// </summary>
public sealed partial class CoreHungarianTests
{
    [Theory]
    [InlineData(RaskString.EditorNotFound, "Ez már nem létezik.")]
    [InlineData(RaskString.ValidationRequired, "Kötelező kitölteni.")]
    [InlineData(RaskString.ValidationChangedSince, "Közben más módosította. Töltse be újra, és próbálja meg ismét.")]
    [InlineData(RaskString.ValidationInUse, "Még használatban van, ezért nem törölhető. Előbb törölje a rá hivatkozó tételeket, vagy állítsa át őket máshová.")]
    [InlineData(RaskString.ValidationInUseBy, "A {0} nem törölhető, mert {1} hivatkozik rá. Előbb törölje a rá hivatkozó tételeket, vagy állítsa át őket máshová.")]
    [InlineData(RaskString.ValidationTooLong, "Maximum {0} karakter hosszúnak kell lennie.")]
    [InlineData(RaskString.MoneyCurrencyMismatch, "{0} és {1} nem számolható össze.")]
    [InlineData(RaskString.AccountNameTaken, "Ezzel a névvel már egy másik fiók lép be.")]
    [InlineData(RaskString.AccountPasswordTooShort, "A jelszónak legalább {0} karakter hosszúnak kell lennie.")]
    [InlineData(RaskString.ValidationTaxNumber, "Érvényes adószámot adjon meg, pl. {0}.")]
    [InlineData(RaskString.ValidationIban, "Érvényes bankszámlaszámot adjon meg, pl. {0}.")]
    [InlineData(RaskString.PhoneNationalPrefixAfterCountryCode, "A +{0} után ne írja be a {1} előhívót: {2}.")]
    [InlineData(RaskString.ValidationOverlapsWith, "Ütközik ezzel: {0}, {1}.")]
    [InlineData(RaskString.RangeOpenEnded, "{0} – határozatlan ideig")]
    [InlineData(RaskString.ChangedMeanwhileReread, "Közben valaki módosította. Frissítettük – nézze át, és próbálja újra.")]
    [InlineData(RaskString.DeletedAlready, "Ezt közben valaki már törölte.")]
    [InlineData(RaskString.DeletedMeanwhile, "Ezt közben valaki törölte.")]
    public void A_refusal_sentence_is_hungarian_with_no_kit(RaskString key, string hungarian)
    {
        var said = CoreHungarian.Instance.Get(key, "hu-HU");

        Assert.Equal(hungarian, said);
    }

    // Read off the sources, so a sentence added anywhere outside a kit cannot reach a Hungarian reader in English.
    [Fact]
    public void Every_sentence_read_outside_a_kit_is_said_by_core()
    {
        var src = Path.Combine(RepoRoot(), "src");
        string[] kits = ["Rask.Old", "Rask.Ui", "Rask.Site", "Rask.Templates"];

        var read = Directory.EnumerateDirectories(src).Where(project => !kits.Contains(Path.GetFileName(project), StringComparer.Ordinal))
            .SelectMany(static project => Directory.EnumerateFiles(project, "*.cs", SearchOption.AllDirectories))
            .Where(static file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(static file => File.ReadLines(file).Where(static line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)))
            .SelectMany(static line => Key().Matches(line).Select(static key => key.Groups[1].Value))
            .Distinct(StringComparer.Ordinal)
            .Where(static key => Enum.TryParse<RaskString>(key, out _))
            .Select(Enum.Parse<RaskString>)
            .ToList();
        var missing = read.Where(static key => CoreHungarian.Instance.Get(key, "hu") is null);

        Assert.True(read.Count > 50, "the scan found next to nothing");
        Assert.Empty(missing);
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Rask.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException($"No Rask.slnx above {AppContext.BaseDirectory}.");
    }

    [GeneratedRegex(@"\bRaskString\.(\w+)", RegexOptions.None, 1000)]
    private static partial Regex Key();

    [Fact]
    public void It_says_nothing_in_another_language_nor_for_the_kits_own_words()
    {
        var english = CoreHungarian.Instance.Get(RaskString.ValidationRequired, "en-US");
        var kits = CoreHungarian.Instance.Get(RaskString.PaginationSummary, "hu");

        Assert.Null(english);
        Assert.Null(kits);
    }

    public static TheoryData<RaskString> EveryKey => new(Enum.GetValues<RaskString>());

    [Theory]
    [MemberData(nameof(EveryKey))]
    public void Every_hungarian_sentence_core_says_is_a_template_its_values_fit(RaskString key)
    {
        var said = CoreHungarian.Instance.Get(key, "hu");

        // Core says what the framework says with no kit; the kit's own words are the kit's.
        if (said is not null)
        {
            var template = System.Text.CompositeFormat.Parse(said);
            Assert.False(string.IsNullOrWhiteSpace(said));
            Assert.InRange(template.MinimumArgumentCount, 0, 3);
            Assert.Equal(said, CoreHungarian.Instance.Get(key, "hu-HU"));
        }

        Assert.Null(CoreHungarian.Instance.Get(key, "de-DE"));
    }
}
