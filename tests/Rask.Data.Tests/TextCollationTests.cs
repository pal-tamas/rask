using System.Globalization;

namespace Rask.Data.Tests;

// The app's language, read as every database's comparison of it: case aside, accents kept apart, its alphabet.
public sealed class TextCollationTests
{
    [Theory]
    [InlineData("hu", "Hungarian_100_CI_AS_SC", "hu-u-ks-level2", "hu-x-icu")]
    [InlineData("hu-HU", "Hungarian_100_CI_AS_SC", "hu-HU-u-ks-level2", "hu-HU-x-icu")]
    [InlineData("en", "Latin1_General_100_CI_AS_SC", "en-u-ks-level2", "en-x-icu")]
    [InlineData("de", "Latin1_General_100_CI_AS_SC", "de-u-ks-level2", "de-x-icu")]
    [InlineData("fr", "French_100_CI_AS_SC", "fr-u-ks-level2", "fr-x-icu")]
    [InlineData("pl", "Polish_100_CI_AS_SC", "pl-u-ks-level2", "pl-x-icu")]
    public void A_language_is_one_collation_on_each_database(string culture, string sqlServer, string icu, string icuOrder)
    {
        var collation = TextCollation.For(culture);

        Assert.Equal(sqlServer, collation.SqlServerName);
        Assert.Equal(icu, collation.IcuLocale);
        Assert.Equal(icuOrder, collation.IcuCollation);
    }

    [Fact]
    public void The_comparison_ignores_case_kana_and_width_and_never_accents()
    {
        var options = TextCollation.Options;

        Assert.Equal(CompareOptions.IgnoreCase | CompareOptions.IgnoreKanaType | CompareOptions.IgnoreWidth, options);
    }

    [Fact]
    public void Text_compares_case_insensitively_in_the_language_s_order()
    {
        var collation = TextCollation.For("hu");

        var equal = collation.Compare("ÁRVÍZTŰRŐ", "árvíztűrő");
        var accents = collation.Compare("Arvizturo", "Árvíztűrő");
        var letters = collation.Compare("Cu", "Cs");

        Assert.Equal(0, equal);
        Assert.NotEqual(0, accents);
        Assert.True(letters < 0);
    }

    [Theory]
    [InlineData("tlh")]
    [InlineData("zz")]
    [InlineData("ja")]
    public void A_language_SQL_Server_has_no_collation_of_is_refused_naming_the_ones_there_are(string culture)
    {
        var refused = Assert.Throws<InvalidOperationException>(() => TextCollation.For(culture));

        Assert.Contains($"\"{culture}\"", refused.Message, StringComparison.Ordinal);
        Assert.Contains("hu", refused.Message, StringComparison.Ordinal);
        Assert.Contains("c.Cultures", refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Hungarian_100_CI_AS", true)]
    [InlineData("Hungarian_CI_AS", true)]
    [InlineData("Hungarian_100_CI_AS_SC_UTF8", true)]
    [InlineData("Hungarian_100_CS_AS", false)]
    [InlineData("Hungarian_100_CI_AI", false)]
    [InlineData("Hungarian_100_BIN2", false)]
    [InlineData("SQL_Latin1_General_CP1_CI_AS", false)]
    [InlineData(null, false)]
    public void A_database_compares_in_the_language_when_its_collation_is_the_language_s_case_aside(string? database, bool ordered)
    {
        var collation = TextCollation.For("hu");

        var isOrdered = collation.IsOrderedBy(database);

        Assert.Equal(ordered, isOrdered);
    }

    [Fact]
    public void English_is_ordered_by_a_Latin1_General_database_SQL_collations_included()
    {
        var collation = TextCollation.For("en");

        var windows = collation.IsOrderedBy("Latin1_General_100_CI_AS");
        var sql = collation.IsOrderedBy("SQL_Latin1_General_CP1_CI_AS");

        Assert.True(windows);
        Assert.True(sql);
    }
}
