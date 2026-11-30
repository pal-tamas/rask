using Rask.Batteries.Generators;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     The RASK194 quick-fix: a partial <c>BelongsTo</c> — the retired form — or one with no setter becomes
///     <c>{ get; private set; }</c>.
/// </summary>
public class ReferenceSetterCodeFixTests
{
    private const string Casino = """
        using System;
        using Rask.Data;
        namespace Casino;
        public sealed class Dealer : Aggregate<Guid>;

        """;

    [Theory]
    [InlineData("public partial BelongsTo<Dealer>? Dealer { get; }", "public sealed partial class Shift : Aggregate<Guid>")]
    [InlineData("public BelongsTo<Dealer>? Dealer { get; }", "public sealed class Shift : Aggregate<Guid>")]
    public async Task The_RASK194_fix_declares_the_reference_with_a_private_setter(string member, string shift)
    {
        var source = Casino + shift + "\n{\n    " + member + "\n}\n";

        var fixed_ = await CodeFixHarness.ApplyGeneratorFixAsync(new BelongsToGenerator(), new ReferenceSetterCodeFixProvider(), "RASK194", source, "Rask.Data");

        Assert.Contains("public BelongsTo<Dealer>? Dealer { get; private set; }", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("partial BelongsTo", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK194_fix_is_withheld_where_the_setter_is_there_and_something_else_is_refused()
    {
        var source = Casino + """
            public sealed class Shift : Aggregate<Guid>
            {
                public BelongsTo<Dealer>? Dealer { get; private set; }
                public Guid DealerId { get; private set; }
            }
            """;

        var offered = await CodeFixHarness.IsGeneratorFixOfferedAsync(new BelongsToGenerator(), new ReferenceSetterCodeFixProvider(), "RASK194", source, "Rask.Data");

        Assert.False(offered);
    }
}
