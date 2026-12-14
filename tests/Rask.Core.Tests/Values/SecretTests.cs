using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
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

    [Fact]
    public void A_secret_is_written_to_json_as_the_mask_alone_or_inside_an_object_and_a_list()
    {
        var key = PartnerApiKey.Create("s3cr3t");

        var written = new[]
        {
            JsonSerializer.Serialize(key),
            JsonSerializer.Serialize(new { Key = key }),
            JsonSerializer.Serialize(new[] { key, null }),
        };

        Assert.Equal(["\"••••\"", """{"Key":"••••"}""", """["••••",null]"""], written);
        Assert.DoesNotContain(written, s => s.Contains("s3cr3t", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("\"s3cr3t\"")]
    [InlineData("\"••••\"")]
    [InlineData("""{"Value":"s3cr3t"}""")]
    public void Json_is_never_read_into_a_secret_and_the_refusal_names_how_to_make_one(string json)
    {
        var refused = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PartnerApiKey>(json));

        var inside = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<string, PartnerApiKey>>("{\"k\":" + json + "}"));

        Assert.Contains("PartnerApiKey.Create", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("s3cr3t", refused.Message, StringComparison.Ordinal);
        Assert.Contains("PartnerApiKey.Create", inside.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_null_secret_is_written_and_read_as_null()
    {
        PartnerApiKey? none = null;

        var written = JsonSerializer.Serialize(none);

        Assert.Equal("null", written);
        Assert.Null(JsonSerializer.Deserialize<PartnerApiKey?>("null"));
    }

    [Fact]
    public void The_debugger_shows_one_mask_and_expands_a_secret_into_the_mask_alone()
    {
        var key = PartnerApiKey.Create("s3cr3t");

        var displays = typeof(PartnerApiKey).GetCustomAttributes<DebuggerDisplayAttribute>(inherit: true).Select(static a => a.Value).ToList();
        var proxy = typeof(PartnerApiKey).GetCustomAttribute<DebuggerTypeProxyAttribute>(inherit: true)!;
        var view = Activator.CreateInstance(Type.GetType(proxy.ProxyTypeName, throwOnError: true)!, key)!;

        Assert.Equal(["••••"], displays);
        Assert.Equal("••••", view.GetType().GetProperty("Value")!.GetValue(view));
    }
}
