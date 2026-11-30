namespace Rask.UiTests.Components;

/// <summary>
///     <c>choices.Name(id)</c> and <c>choices.Names(ids)</c>: the words of the rows a select or a pillbox offers, by
///     their values — what TA's and Eszaf's <c>Picker</c> wrote of their own.
/// </summary>
public sealed class UiChoiceNamesTests
{
    private static readonly Ui.Choice<int>[] Companies = [new(3, "Walther"), new(1, "Bergmann"), new(2, "Ábel Kft.")];

    private static readonly Ui.Choice<string>[] Codes = [new("b", "Bravo"), new("a", "Alpha")];

    [Fact]
    public void Name_is_the_words_of_the_row_that_holds_the_id()
    {
        int? id = 1;

        var name = Companies.Name(id);

        Assert.Equal("Bergmann", name);
    }

    [Fact]
    public void Name_of_no_id_or_an_unknown_one_is_null()
    {
        int? none = null;

        var (nothing, unknown) = (Companies.Name(none), Companies.Name(9));

        Assert.Null(nothing);
        Assert.Null(unknown);
    }

    [Fact]
    public void Name_reads_rows_of_a_reference_type_too()
    {
        string? none = null;

        var (alpha, nothing, unknown) = (Codes.Name("a"), Codes.Name(none), Codes.Name("z"));

        Assert.Equal("Alpha", alpha);
        Assert.Null(nothing);
        Assert.Null(unknown);
    }

    [Fact]
    public void Names_are_in_the_order_of_the_ids_with_a_question_mark_for_an_unknown_one()
    {
        int[] ids = [2, 9, 3];

        var names = Companies.Names(ids);

        Assert.Equal(["Ábel Kft.", "?", "Walther"], names);
    }

    [Fact]
    public void Names_of_no_ids_are_none()
    {
        IEnumerable<int>? none = null;

        var (ofNull, ofEmpty) = (Companies.Names(none), Companies.Names([]));

        Assert.Empty(ofNull);
        Assert.Empty(ofEmpty);
    }

    [Fact]
    public void Names_of_text_ids_name_each_row_once_it_is_asked_for_again()
    {
        string[] ids = ["b", "z", "b"];

        var names = Codes.Names(ids);

        Assert.Equal(["Bravo", "?", "Bravo"], names);
    }
}
