using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Rask.Core.Forms;
using Rask.Cqrs;
using Rask.Values;

namespace Rask.Core.Tests.Values;

public sealed partial record PartnerKey : Secret
{
    protected override IEnumerable<Problem> Rules(string text)
    {
        if (text.Contains(' ', StringComparison.Ordinal))
        {
            yield return Problem.Whole("A key holds no spaces.");
        }
    }
}

public sealed partial record AccessKey : SecretHash;

public sealed partial record PrefixedKey : SecretHash
{
    protected override IEnumerable<Problem> Rules(string text)
    {
        if (!text.StartsWith("ta_", StringComparison.Ordinal))
        {
            yield return Problem.Whole("A key starts with ta_.");
        }
    }
}

/// <summary>
///     A secret value object holds what it was made from and shows it nowhere but <c>Reveal()</c>; a hashed one keeps only
///     the hash of a key and answers whether a presented key is it, in constant time.
/// </summary>
public sealed class SecretTests
{
    private const string Key = "pk_live_0123456789abcdef0123456789abcdef";

    [Fact]
    public void A_secret_is_revealed_only_when_asked_and_prints_as_its_mask_everywhere_else()
    {
        var key = PartnerKey.Create("  s3cr3t-key  ");

        var shown = new[]
        {
            key.ToString(),
            $"{key}",
            string.Format(CultureInfo.InvariantCulture, "key={0}", key),
            Convert.ToString(key, CultureInfo.InvariantCulture),
            JsonSerializer.Serialize(new { Key = key }),
        };

        Assert.Equal("s3cr3t-key", key.Reveal());
        Assert.Equal(["••••", "••••", "key=••••", "••••", """{"Key":"••••"}"""], shown);
        Assert.DoesNotContain(shown, s => s!.Contains("s3cr3t", StringComparison.Ordinal));
    }

    [Fact]
    public void The_debugger_shows_a_secret_and_a_hashed_key_as_the_mask()
    {
        var types = new[] { typeof(PartnerKey), typeof(AccessKey) };

        var shown = types.Select(static t => t.GetCustomAttribute<DebuggerDisplayAttribute>()?.Value).ToList();

        Assert.Equal(["••••", "••••"], shown);
    }

    [Fact]
    public void Json_is_never_read_into_a_secret_or_a_hashed_key()
    {
        const string Json = "\"s3cr3t\"";

        var secret = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PartnerKey>(Json));
        var hashed = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<AccessKey>(Json));

        Assert.Contains("PartnerKey.Create", secret.Message, StringComparison.Ordinal);
        Assert.Contains("AccessKey.Create", hashed.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_secret_is_refused_blank_or_by_its_own_rules_and_the_refusal_never_holds_it()
    {
        var blank = PartnerKey.TryCreate("   ", out var none, out var blankProblems);
        var spaced = Assert.Throws<RaskValidationException>(() => PartnerKey.Create("has a space", "ApiKey"));

        var optional = PartnerKey.CreateOptional(" ", "ApiKey");

        Assert.False(blank);
        Assert.Null(none);
        Assert.Single(blankProblems);
        Assert.Null(optional);
        Assert.Equal("A key holds no spaces.", Assert.Single(spaced.Failures).Message);
        Assert.DoesNotContain("has a space", spaced.Message, StringComparison.Ordinal);
        Assert.Equal(["A key holds no spaces."], PartnerKey.Check("a b"));
    }

    [Fact]
    public void Two_secrets_are_equal_when_they_hold_the_same_text()
    {
        var one = PartnerKey.Create("same");

        var same = PartnerKey.Create("same");
        var other = PartnerKey.Create("other");

        Assert.Equal(one, same);
        Assert.Equal(one.GetHashCode(), same.GetHashCode());
        Assert.NotEqual(one, other);
    }

    [Fact]
    public void A_secret_is_typed_into_a_password_field_the_browser_fills_with_nothing()
    {
        var field = PartnerKey.__Field;

        var hashed = AccessKey.__Field;

        Assert.Equal((FieldKind.Text, InputType.Password, "off"), (field.Kind, field.Input, field.AutoComplete));
        Assert.Equal(field, hashed);
    }

    [Fact]
    public void A_change_to_a_secret_keeps_it_when_empty_replaces_it_when_typed_and_clears_it()
    {
        var stored = PartnerKey.Create("old");

        var kept = Change<PartnerKey?>.Keep.Applied(stored);
        var replaced = Change<PartnerKey?>.Set(PartnerKey.Create("new")).Applied(stored);
        var cleared = Change<PartnerKey?>.Clear.Applied(stored);

        Assert.Same(stored, kept);
        Assert.Equal("new", replaced!.Reveal());
        Assert.Null(cleared);
    }

    [Fact]
    public void A_hashed_key_matches_the_key_it_was_made_from_and_nothing_else()
    {
        var stored = AccessKey.Create(Key);

        var matches = (stored.Matches(Key), stored.Matches(" " + Key + " "), stored.Matches(Key + "x"), stored.Matches(""), stored.Matches(null));

        Assert.Equal((true, true, false, false, false), matches);
        Assert.Equal("••••", stored.ToString());
        Assert.Equal("••••", JsonSerializer.Serialize(stored).Trim('"'));
    }

    [Fact]
    public void A_hashed_key_is_stored_as_the_sha256_of_its_text_in_lowercase_hex()
    {
        var stored = AccessKey.Create(Key);

        var expected = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Key)));

        Assert.Equal(expected, stored.Hash);
        Assert.Equal(64, stored.Hash.Length);
    }

    [Fact]
    public void A_hashed_key_is_refused_shorter_than_32_characters_or_by_its_own_rules()
    {
        var shortKey = AccessKey.TryCreate("too-short", out _, out var tooShort);

        var unprefixed = PrefixedKey.TryCreate(Key, out _, out var refused);
        var prefixed = PrefixedKey.TryCreate("ta_" + Key, out var made, out _);

        Assert.False(shortKey);
        Assert.Single(tooShort);
        Assert.False(unprefixed);
        Assert.Equal("A key starts with ta_.", Assert.Single(refused).Message);
        Assert.True(prefixed);
        Assert.True(made!.Matches("ta_" + Key));
    }

    [Fact]
    public void A_presented_key_finds_its_hash_whatever_its_rules_say()
    {
        var stored = PrefixedKey.Create("ta_" + Key);

        var found = PrefixedKey.Of("ta_" + Key);
        var stranger = PrefixedKey.Of("x");

        Assert.Equal(stored, found);
        Assert.NotEqual(stored, stranger);
    }

    [Fact]
    public void A_new_key_is_handed_out_once_beside_the_hash_that_matches_it()
    {
        var (key, stored) = PrefixedKey.New("ta_");

        var (other, _) = PrefixedKey.New("ta_");

        Assert.StartsWith("ta_", key, StringComparison.Ordinal);
        Assert.Equal(3 + 43, key.Length);
        Assert.True(stored.Matches(key));
        Assert.NotEqual(key, other);
    }
}
