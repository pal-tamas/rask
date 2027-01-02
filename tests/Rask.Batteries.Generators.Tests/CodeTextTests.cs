using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Tests;

/// <summary>The one C# string literal every generator writes author text with.</summary>
public class CodeTextTests
{
    [Fact]
    public void A_literal_escapes_the_quote_backslash_and_line_break_that_would_end_it()
    {
        const string text = "say \"hi\"\\\nbye";

        var literal = CodeText.LiteralOrNull(text);

        Assert.Equal("\"say \\\"hi\\\"\\\\\\nbye\"", literal);
    }

    [Fact]
    public void No_value_is_written_as_null()
    {
        var literal = CodeText.LiteralOrNull(null);

        Assert.Equal("null", literal);
    }
}
