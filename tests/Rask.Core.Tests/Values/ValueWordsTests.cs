using System.Globalization;
using Rask.Core.Globalization;
using Rask.Core.Tests.Globalization;
using Rask.Values;

namespace Rask.Core.Tests.Values;

// Every rule a value object can break is worded: in English with its limit written in where no catalog speaks, in the
// reader's language where one does, and as the value object's own words where it declares them. The language is
// process-wide, so these take turns with the other culture tests.
[Collection(CultureCollection.Name)]
public sealed class ValueWordsTests : IDisposable
{
    private readonly IDisposable _cultures = RaskCulture.UseInFlow(true);

    public ValueWordsTests()
    {
        RaskStrings.UseLibrarySource(CoreHungarian.Instance);
    }

    public static TheoryData<string> EveryKind => new(Enum.GetNames<ValueProblemKind>());

    public void Dispose() => _cultures.Dispose();

    [Theory]
    [MemberData(nameof(EveryKind))]
    [RestoreCulture]
    public void Every_rule_is_said_in_english_with_its_limit_written_in(string kind)
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
        var problem = new ValueProblem(Enum.Parse<ValueProblemKind>(kind), 7);

        var said = ValueWords.Say(problem);

        // The English is the catalog's fallback for the key, which another caller of the same key may have said first.
        Assert.False(string.IsNullOrWhiteSpace(said));
        Assert.DoesNotContain("{0}", said, StringComparison.Ordinal);
        Assert.Equal(string.Format(CultureInfo.InvariantCulture, problem.Template, 7), problem.English);
    }

    [Theory]
    [MemberData(nameof(EveryKind))]
    [RestoreCulture]
    public void Every_rule_is_said_to_a_hungarian_reader_with_its_limit_and_never_as_a_template(string kind)
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("hu-HU");
        var problem = new ValueProblem(Enum.Parse<ValueProblemKind>(kind), 7);

        var said = ValueWords.Say(problem);

        Assert.False(string.IsNullOrWhiteSpace(said));
        Assert.DoesNotContain("{0}", said, StringComparison.Ordinal);
        Assert.Equal(problem.Template.Contains("{0}", StringComparison.Ordinal), said.Contains('7', StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(EveryKind))]
    public void Every_rule_says_the_value_objects_own_words_when_it_declares_them(string kind)
    {
        var problem = new ValueProblem(Enum.Parse<ValueProblemKind>(kind), 7, "Saját szavak.");

        var said = (ValueWords.Say(problem), problem.English);

        Assert.Equal(("Saját szavak.", "Saját szavak."), said);
    }
}
