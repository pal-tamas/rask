using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Rask.Auth.Tests;

/// <summary>
///     <see cref="SecretToken" />: a random token handed out once as URL-safe text, kept as its SHA-256, found again by the
///     hash of what is presented, and never shown.
/// </summary>
public sealed class SecretTokenTests
{
    [Fact]
    public void A_new_token_is_url_safe_text_and_what_is_stored_is_the_hex_sha256_of_it()
    {
        var (token, stored) = SecretToken.Create();

        var expected = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

        Assert.Equal(43, token.Length);
        Assert.Matches("^[A-Za-z0-9_-]+$", token);
        Assert.Equal(expected, stored.Hash);
        Assert.Equal(64, stored.Hash.Length);
    }

    [Fact]
    public void The_presented_token_hashes_to_the_stored_one_and_any_other_does_not()
    {
        var (token, stored) = SecretToken.Create();

        var presented = SecretToken.Of(token);
        var other = SecretToken.Of(token[..^1] + (token[^1] == 'A' ? 'B' : 'A'));

        Assert.Equal(stored, presented);
        Assert.True(stored == presented);
        Assert.Equal(stored.GetHashCode(), presented.GetHashCode());
        Assert.NotEqual(stored, other);
        Assert.True(stored != other);
        Assert.False(stored.Equals(null));
    }

    [Fact]
    public void Every_token_is_new_and_its_size_is_the_bytes_asked_for()
    {
        var first = SecretToken.Create();

        var second = SecretToken.Create();
        var longer = SecretToken.Create(bytes: 64);

        Assert.NotEqual(first.Token, second.Token);
        Assert.NotEqual(first.Stored, second.Stored);
        Assert.Equal(86, longer.Token.Length);
        Assert.Throws<ArgumentOutOfRangeException>(() => SecretToken.Create(bytes: 15));
        Assert.Throws<ArgumentOutOfRangeException>(() => SecretToken.Create(bytes: 1025));
    }

    [Fact]
    public void The_hash_never_shows_in_text_json_or_a_log_line()
    {
        var (_, stored) = SecretToken.Create();
        var logged = new LineLogger();

        var text = $"{stored}";
        var json = JsonSerializer.Serialize(new { Token = stored });
        Microsoft.Extensions.Logging.LoggerExtensions.LogInformation(logged, "Issued {Token}", stored);

        Assert.Equal("••••", text);
        Assert.Equal("{\"Token\":\"\\u2022\\u2022\\u2022\\u2022\"}", json);
        Assert.Equal("Issued ••••", logged.Line);
        Assert.DoesNotContain(stored.Hash, json + text + logged.Line, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("tok_plain", false)]
    [InlineData("", false)]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", true)]
    [InlineData("0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF", false)]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcde", false)]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdeg", false)]
    public void The_hash_data_step_takes_only_64_lowercase_hex_characters_for_a_stored_hash(string stored, bool isHash)
    {
        var told = IsStoredHash<SecretToken>(stored);

        var hashed = HashOf<SecretToken>(stored);

        Assert.Equal(isHash, told);
        Assert.Equal(SecretToken.Of(stored).Hash, hashed);
        Assert.True(IsStoredHash<SecretToken>(hashed));
    }

    private static bool IsStoredHash<T>(string stored)
        where T : Rask.Data.IStoredHash => T.IsStoredHash(stored);

    private static string HashOf<T>(string plain)
        where T : Rask.Data.IStoredHash => T.HashOf(plain);
}
