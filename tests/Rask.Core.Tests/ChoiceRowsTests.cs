namespace Rask.Core.Tests;

/// <summary><c>rows.Name(id)</c>: what a list offered, said beside it.</summary>
public sealed class ChoiceRowsTests
{
    private static readonly ChoiceRow<int>[] Companies = [new(3, "Walther"), new(1, "Bergmann")];

    private static readonly ChoiceRow<string>[] Codes = [new("b", "Bravo"), new("a", "Alpha")];

    [Fact]
    public void A_row_is_named_by_its_id()
    {
        int? held = 1;

        Assert.Equal("Bergmann", Companies.Name(held));
        Assert.Equal("Walther", Companies.Name(3));
        Assert.Equal("Alpha", Codes.Name("a"));
    }

    [Fact]
    public void No_id_and_one_no_row_holds_have_no_name()
    {
        int? none = null;
        string? nothing = null;

        Assert.Null(Companies.Name(none));
        Assert.Null(Companies.Name(9));
        Assert.Null(Codes.Name(nothing));
        Assert.Null(Codes.Name("z"));
    }
}
