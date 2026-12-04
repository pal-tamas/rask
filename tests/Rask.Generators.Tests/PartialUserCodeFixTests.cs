using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>The RASK240 quick-fix: the app's user gains the partial its generated sign-in members need.</summary>
public class PartialUserCodeFixTests
{
    private static Task<string> Fix(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAsync(
            new PartialUserAnalyzer(), new PartialUserCodeFixProvider(), "RASK240", source, "Rask.Data", "Rask.Cqrs", "Rask.Auth.Api");

    [Theory]
    [InlineData("public sealed class User", "public sealed partial class User")]
    [InlineData("public class User", "public partial class User")]
    [InlineData("class User", "partial class User")]
    public async Task The_RASK240_fix_makes_the_user_partial(string declared, string expected)
    {
        var source = $$"""
            using System;
            using Rask.Data;
            namespace Shop;
            {{declared}} : Aggregate<Guid>, IUser
            {
                public string DisplayName { get; private set; } = "";
            }
            """;

        var fixed_ = await Fix(source);

        Assert.Contains(expected + " : Aggregate<Guid>, IUser", fixed_, StringComparison.Ordinal);
    }
}
