using Rask.Values;

namespace Rask.Core.Tests.Values;

public sealed partial record MatchedPassword(string Value) : Password(Value, MaxLength: 64, New: true);

/// <summary>A password typed in answers <c>Matches</c> by comparing what was typed; it never shows what it holds.</summary>
public sealed class PasswordMatchesTests
{
    [Fact]
    public void A_typed_password_matches_only_itself()
    {
        var password = MatchedPassword.Create("correct horse");

        var same = password.Matches("correct horse");
        var other = password.Matches("Correct horse");

        Assert.True(same);
        Assert.False(other);
        Assert.Equal("••••", password.ToString());
    }
}
