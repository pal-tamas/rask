using System.Globalization;
using Rask.Values;

namespace Rask.Core.Tests.Values;

public sealed partial record PartnerApiKey(string Value) : Secret;

/// <summary>A secret never shows what it holds — not to a log, an interpolation, an exception's text or the debugger.</summary>
public sealed class SecretTests
{
    [Fact]
    public void A_secret_prints_as_its_mask_wherever_it_is_formatted_and_reveals_what_it_holds()
    {
        var key = PartnerApiKey.Create("s3cr3t");

        var interpolated = string.Format(CultureInfo.InvariantCulture, "key={0}", key);
        var wrapped = new InvalidOperationException($"Refused with {key}");

        Assert.Equal("••••", key.ToString());
        Assert.Equal("key=••••", interpolated);
        Assert.DoesNotContain("s3cr3t", wrapped.Message, StringComparison.Ordinal);
        Assert.Equal("s3cr3t", key.Reveal());
    }

    [Fact]
    public void A_secret_is_trimmed_and_an_empty_one_is_refused()
    {
        var key = PartnerApiKey.Create("  abc  ");

        var accepted = PartnerApiKey.TryCreate("   ", out var empty, out var problems);

        Assert.Equal("abc", key.Reveal());
        Assert.False(accepted);
        Assert.Null(empty);
        Assert.Single(problems);
        Assert.Null(PartnerApiKey.CreateOptional(""));
        Assert.NotEmpty(PartnerApiKey.Check(null));
    }

    [Fact]
    public void Two_secrets_holding_the_same_value_are_equal()
    {
        var one = PartnerApiKey.Create("a");

        var same = PartnerApiKey.Create("a");

        Assert.Equal(one, same);
        Assert.NotEqual(one, PartnerApiKey.Create("b"));
    }

    [Fact]
    public void A_secret_tells_a_bound_input_it_is_a_password_never_filled_in()
    {
        var shape = PartnerApiKey.__Field;

        var input = shape.Input;

        Assert.Equal(InputType.Password, input);
        Assert.Equal("off", shape.AutoComplete);
    }
}
