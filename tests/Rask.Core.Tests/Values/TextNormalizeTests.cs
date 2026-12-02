using System.Text.Json;
using Rask.Cqrs;
using Rask.Values;
using Text = Rask.Values.Text;

namespace Rask.Core.Tests.Values;

/// <summary>A card number as a fuel card file writes it: quotes and an equals sign around it, kept in capitals.</summary>
public sealed partial record TidyCard(string Value) : Text(Value, MaxLength: 4, Pattern: "^[A-Z0-9]+$", Upper: true)
{
    protected override string Normalize(string text) => text.Replace("=", "").Replace("\"", "").Replace("'", "");
}

/// <summary>A note that may be left empty, tidied of its quotes.</summary>
public sealed partial record TidyNote(string Value) : Text(Value, MaxLength: 20, Required: false)
{
    protected override string Normalize(string text) => text.Trim('\'');
}

/// <summary>Drops every small x: run before the capitals, so a capital X it never saw is kept.</summary>
public sealed partial record TidyMark(string Value) : Text(Value, Upper: true)
{
    protected override string Normalize(string text) => text.Replace("x", "");
}

/// <summary>An address kept in small letters.</summary>
public sealed partial record LowerContact(string Value) : Email(Value, Lower: true);

/// <summary>A code in small letters, its pattern written for them.</summary>
public sealed partial record LowerCode(string Value) : Text(Value, MaxLength: 5, Pattern: "^[a-z]+$", Lower: true);

/// <summary>A person's name, single-spaced as it is made, and refused when it is one word: its own Creating() sees it tidied.</summary>
public sealed partial record SpacedName(string Value) : Text(Value, MaxLength: 9, SingleSpaced: true)
{
    protected override IEnumerable<Problem> Creating()
    {
        if (!Value.Contains(' ', StringComparison.Ordinal))
        {
            yield return Problem.Whole("Enter the family and the given name.");
        }
    }
}

/// <summary>Asked to keep both cases: a declaration that cannot be.</summary>
public sealed partial record BothCases(string Value) : Text(Value, Upper: true, Lower: true);

// A text value object tidies itself (Normalize) and keeps one case (Upper or Lower) as it is made: trim, tidy, case,
// then the lengths and the pattern — through Create, TryCreate, CreateOptional and a JSON read alike.
public sealed class TextNormalizeTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [Fact]
    public void A_text_declared_single_spaced_keeps_each_run_of_blanks_inside_it_as_one_space()
    {
        var name = SpacedName.Create("  Kiss \t\n  Anna  ");
        var plain = SpacedName.Create("Kiss Anna");

        Assert.Equal("Kiss Anna", name.Value);
        Assert.Equal("Kiss Anna", plain.Value);
    }

    [Fact]
    public void A_value_objects_Creating_is_asked_of_the_text_as_it_is_kept()
    {
        var accepted = SpacedName.TryCreate("Kiss      Anna", out var name, out _);
        var refused = SpacedName.TryCreate("  Kiss  ", out _, out var problems);

        Assert.True(accepted);
        Assert.Equal("Kiss Anna", name!.Value);
        Assert.False(refused);
        Assert.Equal(["Enter the family and the given name."], GeneratedValueRules.Messages(problems));
    }

    [Fact]
    public void A_text_declared_lower_is_kept_in_small_letters_after_it_is_trimmed()
    {
        var contact = LowerContact.Create("  Ada@Example.COM ");
        var code = LowerCode.Create(" ABCDE ");

        Assert.Equal("ada@example.com", contact.Value);
        Assert.Equal("abcde", code.Value);
    }

    [Fact]
    public void A_text_declared_lower_is_checked_as_it_is_kept()
    {
        var accepted = LowerCode.TryCreate("ABC", out var code, out var problems);

        Assert.True(accepted);
        Assert.Empty(problems);
        Assert.Equal("abc", code!.Value);
    }

    [Fact]
    public void A_text_declared_both_upper_and_lower_is_refused_as_it_is_made()
    {
        var refused = Assert.Throws<ArgumentOutOfRangeException>(() => BothCases.Create("x"));

        Assert.Contains("Upper: true or Lower: true", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_text_is_trimmed_then_tidied_then_put_in_capitals_then_checked()
    {
        var card = TidyCard.Create(" ='ab12' ");
        var mark = TidyMark.Create(" axbX ");
        var note = TidyNote.Create("  'ok'  ");

        Assert.Equal("AB12", card.Value);
        Assert.Equal("ABX", mark.Value);
        Assert.Equal("ok", note.Value);
    }

    [Fact]
    public void The_lengths_and_the_pattern_see_the_tidied_text()
    {
        var tooLong = TidyCard.TryCreate("'ab123'", out _, out var problems);
        var fits = TidyCard.TryCreate("\"=ab12=\"", out var card, out var none);

        Assert.False(tooLong);
        Assert.Equal(["Enter at most 4 characters."], GeneratedValueRules.Messages(problems));
        Assert.True(fits);
        Assert.Empty(none);
        Assert.Equal("AB12", card!.Value);
    }

    [Fact]
    public void A_text_tidied_to_nothing_is_no_text()
    {
        var optional = TidyCard.CreateOptional(" '' ");
        var optionalNote = TidyNote.CreateOptional("''");
        var required = Assert.Throws<RaskValidationException>(() => TidyCard.Create("='\"", "Card"));
        var emptyNote = TidyNote.Create("''");

        Assert.Null(optional);
        Assert.Null(optionalNote);
        Assert.Equal(["Card"], required.Failures.SelectMany(f => f.Fields));
        Assert.Equal("", emptyNote.Value);
    }

    [Fact]
    public void A_text_tidies_itself_as_it_is_read_from_json_and_is_written_as_it_is_kept()
    {
        var read = JsonSerializer.Deserialize<TidyCard>("\" ='ab12' \"", Web);

        var written = JsonSerializer.Serialize(read, Web);

        Assert.Equal(TidyCard.Create("AB12"), read);
        Assert.Equal("\"AB12\"", written);
    }

    [Fact]
    public void A_tidying_text_tells_its_field_how_it_is_kept_and_no_pattern_the_browser_would_misread()
    {
        var card = TidyCard.__Field;
        var lower = LowerCode.__Field;

        Assert.Equal("AB12", card.Normalize!(" 'ab12' "));
        Assert.Equal("ABCDEF", card.Normalize!("abcdef"));
        Assert.Null(card.Pattern);
        Assert.True(lower.Lower);
        Assert.Null(lower.Normalize);
        Assert.Null(lower.Pattern);
    }
}
