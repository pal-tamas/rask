using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Rask.Auth.Tests;

/// <summary>
///     <see cref="PasswordHash" />: a password kept as its hash on an aggregate of the app's own, hashed and checked by the
///     sign-in's own hasher, and never shown.
/// </summary>
public sealed class PasswordHashTests
{
    private const string Password = "correct horse battery staple";

    // The flow's hasher, at a cost a test can afford; the constructor runs in the flow the test does.
    public PasswordHashTests() => PasswordHashers.UseInFlow(new PasswordHasher(iterations: 1_000));

    [Fact]
    public void A_hash_accepts_its_password_and_refuses_any_other()
    {
        var hash = PasswordHash.Of(Password);

        var right = hash.Accepts(Password);
        var wrong = hash.Accepts(Password + "!");
        var empty = hash.Accepts("");

        Assert.True(right);
        Assert.False(wrong);
        Assert.False(empty);
        Assert.False(hash.NeedsRehash);
        Assert.StartsWith("$rask$pbkdf2-sha256$1000$", hash.Encoded, StringComparison.Ordinal);
    }

    [Fact]
    public void The_same_password_hashes_under_a_new_salt_each_time()
    {
        var first = PasswordHash.Of(Password);

        var second = PasswordHash.Of(Password);

        Assert.NotEqual(first, second);
        Assert.Equal(first, PasswordHash.Stored(first.Encoded));
        Assert.True(first == PasswordHash.Stored(first.Encoded));
    }

    [Theory]
    [InlineData("$2a$")]
    [InlineData("$2b$")]
    [InlineData("$2y$")]
    public void A_carried_over_bcrypt_hash_is_accepted_asks_for_a_rehash_and_is_renewed_on_sign_in(string revision)
    {
        var bcrypt = revision + BCrypt.Net.BCrypt.HashPassword(Password, 4)[4..];
        var member = Carried(bcrypt);

        var refused = member.SignsInWith(Password + "!");
        var stillOld = member.Password.NeedsRehash;
        var signedIn = member.SignsInWith(Password);

        Assert.False(refused);
        Assert.True(stillOld);
        Assert.True(signedIn);
        Assert.False(member.Password.NeedsRehash);
        Assert.StartsWith("$rask$pbkdf2-sha256$", member.Password.Encoded, StringComparison.Ordinal);
        Assert.True(member.SignsInWith(Password));
    }

    [Fact]
    public void A_hash_under_fewer_iterations_than_configured_asks_for_a_rehash()
    {
        var weaker = PasswordHash.Stored(new PasswordHasher(iterations: 500).Hash(Password));

        var needs = weaker.NeedsRehash;

        Assert.True(needs);
        Assert.True(weaker.Accepts(Password));
    }

    [Fact]
    public void Under_bcrypt_a_hash_is_made_at_the_configured_cost_and_a_cheaper_one_asks_for_a_rehash()
    {
        PasswordHashers.UseInFlow(new PasswordHasher(PasswordHashing.Bcrypt, bcryptWorkFactor: 5, iterations: 1_000));

        var made = PasswordHash.Of(Password);
        var cheaper = PasswordHash.Stored(BCrypt.Net.BCrypt.HashPassword(Password, 4));

        Assert.StartsWith("$2", made.Encoded, StringComparison.Ordinal);
        Assert.Equal("05", made.Encoded[4..6]);
        Assert.False(made.NeedsRehash);
        Assert.True(cheaper.NeedsRehash);
        Assert.Throws<ArgumentException>(() => PasswordHash.Of(new string('a', 73)));
    }

    [Fact]
    public void An_unreadable_stored_hash_accepts_nothing_rather_than_throwing()
    {
        var stored = PasswordHash.Stored("not a hash");

        var accepted = stored.Accepts(Password);

        Assert.False(accepted);
        Assert.True(stored.NeedsRehash);
    }

    [Fact]
    public void The_hash_never_shows_in_text_json_or_a_log_line()
    {
        var hash = PasswordHash.Of(Password);
        var logged = new LineLogger();

        var text = $"{hash}";
        var json = JsonSerializer.Serialize(new { Password = hash });
        logged.LogInformation("Stored {Hash}", hash);

        Assert.Equal("••••", text);
        Assert.Equal("{\"Password\":\"\\u2022\\u2022\\u2022\\u2022\"}", json);
        Assert.Equal("Stored ••••", logged.Line);
        Assert.DoesNotContain("pbkdf2", json + text + logged.Line, StringComparison.Ordinal);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PasswordHash>("\"$rask$pbkdf2-sha256$1$AA==$AA==\""));
    }

    private static Member Carried(string encoded) => Member.CarriedOver("kovacs", PasswordHash.Stored(encoded));
}

/// <summary>A logger that keeps the last line as it would be written.</summary>
internal sealed class LineLogger : ILogger
{
    public string Line { get; private set; } = "";

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        Line = formatter(state, exception);
}
