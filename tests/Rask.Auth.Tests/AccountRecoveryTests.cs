using System.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rask.Wire;

namespace Rask.Auth.Tests;

/// <summary>Confirming an address, and resetting a password, end to end over a real database.</summary>
/// <remarks>
///     These drive <see cref="AccountService{TUser}" /> rather than the endpoints, because the properties
///     worth pinning are about the account store: what a token unlocks, what it does not, and what the
///     app is willing to say about an address it has never seen.
/// </remarks>
public sealed class AccountRecoveryTests
{
    private const string Password = "Password1";
    private const string NewPassword = "Password2longer";
    private const string Owner = "owner@example.com";

    [Fact]
    public async Task Registering_emails_a_confirmation_link()
    {
        await using var harness = await ClaimedAsync();

        var sent = harness.Mail!.LastTo(Owner);

        Assert.NotNull(sent);
        Assert.Contains("/confirm-email", sent.Link ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_confirmation_link_confirms_the_address()
    {
        await using var harness = await ClaimedAsync();
        var (userId, token) = Parse(harness.Mail!.LastTo(Owner)!.Link!);

        var result = await ConfirmAsync(harness, userId, token);

        Assert.True(result.Succeeded, $"confirm failed: {result.Error}");
        Assert.True(await IsConfirmedAsync(harness, Owner));
    }

    [Fact]
    public async Task A_tampered_confirmation_token_is_refused()
    {
        await using var harness = await ClaimedAsync();
        var (userId, token) = Parse(harness.Mail!.LastTo(Owner)!.Link!);

        var result = await ConfirmAsync(harness, userId, token + "x");

        Assert.False(result.Succeeded);
        Assert.Equal(AuthError.InvalidToken, result.Error);
        Assert.False(await IsConfirmedAsync(harness, Owner));
    }

    [Fact]
    public async Task A_confirmation_token_does_not_work_on_another_account()
    {
        await using var harness = await ClaimedAsync();
        await RegisterAsync(harness, "second@example.com");

        var (_, ownersToken) = Parse(harness.Mail!.LastTo(Owner)!.Link!);
        var (secondsId, _) = Parse(harness.Mail!.LastTo("second@example.com")!.Link!);

        // A token is bound to the user it was minted for. Worth pinning rather than assuming:
        // a token that travelled between accounts would let one registration confirm any address.
        var result = await ConfirmAsync(harness, secondsId, ownersToken);

        Assert.False(result.Succeeded);
        Assert.Equal(AuthError.InvalidToken, result.Error);
    }

    [Fact]
    public async Task A_reset_link_lets_the_new_password_in_and_keeps_the_old_one_out()
    {
        await using var harness = await ClaimedAsync();

        var sent = await RequestResetAsync(harness, Owner);
        var (userId, token) = Parse(sent!.Link!);

        var reset = await ResetAsync(harness, userId, token, NewPassword);
        Assert.True(reset.Succeeded, $"reset failed: {reset.Error} {reset.Message}");

        Assert.True((await SignInAsync(harness, Owner, NewPassword)).Succeeded);
        Assert.False((await SignInAsync(harness, Owner, Password)).Succeeded);
    }

    [Fact]
    public async Task A_reset_token_cannot_be_used_twice()
    {
        await using var harness = await ClaimedAsync();
        var (userId, token) = Parse((await RequestResetAsync(harness, Owner))!.Link!);

        await ResetAsync(harness, userId, token, NewPassword);
        var replay = await ResetAsync(harness, userId, token, "Password3longer");

        // The security stamp moved with the first reset, which is what invalidates the token. If this
        // ever passes, a leaked link stays live for as long as it has not expired.
        Assert.False(replay.Succeeded);
        Assert.Equal(AuthError.InvalidToken, replay.Error);
    }

    [Fact]
    public async Task A_reset_link_sent_to_an_address_the_account_has_left_is_refused()
    {
        await using var harness = await ClaimedAsync();
        var (userId, token) = Parse((await RequestResetAsync(harness, Owner))!.Link!);
        await using (var db = harness.NewContext())
        {
            var owner = AccountCredentials.NormalizeEmail(Owner);
            await db.Set<TestUser>()
                .Where(u => u.Email == owner)
                .ExecuteUpdateAsync(set => set.SetProperty(u => u.Email, "moved@example.com"), TestContext.Current.CancellationToken);
        }

        var result = await ResetAsync(harness, userId, token, NewPassword);

        Assert.Equal(AuthError.InvalidToken, result.Error);
    }

    [Fact]
    public async Task A_reset_below_the_password_policy_says_so_rather_than_blaming_the_link()
    {
        await using var harness = await ClaimedAsync();
        var (userId, token) = Parse((await RequestResetAsync(harness, Owner))!.Link!);

        var result = await ResetAsync(harness, userId, token, "Ab1");

        // A weak password and a dead link need different words: one means "pick a longer password", the
        // other "ask for a new link".
        Assert.Equal(AuthError.WeakPassword, result.Error);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
    }

    [Fact]
    public async Task A_completed_reset_also_confirms_the_address()
    {
        await using var harness = await ClaimedAsync();
        Assert.False(await IsConfirmedAsync(harness, Owner));

        var (userId, token) = Parse((await RequestResetAsync(harness, Owner))!.Link!);
        await ResetAsync(harness, userId, token, NewPassword);

        // Otherwise an account made before RequireConfirmedEmail was turned on can reset its password
        // and still not get in, with nothing in the UI to fix it.
        Assert.True(await IsConfirmedAsync(harness, Owner));
    }

    [Fact]
    public async Task An_unknown_address_is_answered_the_same_way_as_a_known_one()
    {
        await using var harness = await ClaimedAsync();

        var known = await SendResetAsync(harness, Owner);
        var unknown = await SendResetAsync(harness, "nobody@example.com");

        // The whole point of the endpoint's answer. A difference here is a membership oracle anybody
        // can walk a list of addresses through.
        Assert.Equal(known.Succeeded, unknown.Succeeded);
        Assert.Equal(known.Error, unknown.Error);
        Assert.True(known.Succeeded);

        // …and nothing was sent to the address that has no account.
        Assert.Null(harness.Mail!.LastTo("nobody@example.com"));
    }

    [Fact]
    public async Task Without_a_mail_battery_a_reset_reports_it_rather_than_pretending()
    {
        await using var harness = await ClaimedAsync(mail: false);

        var result = await SendResetAsync(harness, Owner);

        // A reset that queues nothing looks exactly like one that worked, and the person waiting for
        // the email cannot tell. This is the one case where saying nothing would be worse than the
        // (very small) fact that this app cannot send mail.
        Assert.False(result.Succeeded);
        Assert.Equal(AuthError.MailNotConfigured, result.Error);
    }

    [Fact]
    public async Task RequireConfirmedEmail_keeps_an_unconfirmed_account_out_until_it_confirms()
    {
        await using var harness = await ClaimedAsync(o => o.RequireConfirmedEmail = true);

        var before = await SignInAsync(harness, Owner, Password);
        Assert.False(before.Succeeded);
        Assert.Equal(AuthError.EmailNotConfirmed, before.Error);

        var (userId, token) = Parse(harness.Mail!.LastTo(Owner)!.Link!);
        await ConfirmAsync(harness, userId, token);

        Assert.True((await SignInAsync(harness, Owner, Password)).Succeeded);
    }

    [Fact]
    public async Task RequireConfirmedEmail_makes_registering_create_the_account_without_signing_anybody_in()
    {
        // Otherwise registering an address you do not own would hand you the session sign-in refuses.
        await using var harness = await ClaimedAsync(o => o.RequireConfirmedEmail = true);
        using var scope = harness.NewScope();

        var outcome = await scope.ServiceProvider.GetRequiredService<AccountService<TestUser, Guid>>()
            .RegisterAsync("someone@example.com", Password, firstRunToken: null, client: null, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(AuthError.EmailNotConfirmed, outcome.Result.Error);
        Assert.Null(outcome.Principal);
        Assert.NotNull(await harness.UserAsync("someone@example.com"));
    }

    [Fact]
    public async Task Behind_the_confirmation_gate_a_taken_address_is_answered_exactly_as_a_new_one()
    {
        // #1180: "that address is taken" tells anybody which addresses have an account. With the gate on a new
        // account is only asked to confirm, so a taken one can say the same — and its owner is told by mail.
        await using var harness = await ClaimedAsync(o => o.RequireConfirmedEmail = true);
        using var scope = harness.NewScope();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService<TestUser, Guid>>();

        var fresh = await accounts.RegisterAsync(
            "someone@example.com", Password, firstRunToken: null, client: null, cancellationToken: TestContext.Current.CancellationToken);
        var taken = await accounts.RegisterAsync(
            Owner, Password, firstRunToken: null, client: null, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(AuthError.EmailNotConfirmed, fresh.Result.Error);
        Assert.Equal(fresh.Result.Error, taken.Result.Error);
        Assert.Equal(fresh.Result.Message, taken.Result.Message);
        Assert.Null(taken.Principal);
        Assert.Equal("You already have an account", harness.Mail!.LastTo(Owner)?.Subject);
        Assert.Contains("/login", harness.Mail.LastTo(Owner)!.Html, StringComparison.Ordinal);
    }

    // The fields are told before anything is asked about the address, so a password the policy refuses says the same of
    // both, at the same cost, and tells the owner of a taken one nothing.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_refused_password_says_the_same_of_a_taken_address_and_of_a_new_one(bool gate)
    {
        await using var harness = await ClaimedAsync(o => o.RequireConfirmedEmail = gate);
        using var scope = harness.NewScope();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService<TestUser, Guid>>();
        var mailsBefore = harness.Mail!.LastTo(Owner);

        var fresh = await accounts.RegisterAsync("someone@example.com", "short", firstRunToken: null, client: null, cancellationToken: TestContext.Current.CancellationToken);
        var taken = await accounts.RegisterAsync(Owner, "short", firstRunToken: null, client: null, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(AuthError.WeakPassword, fresh.Result.Error);
        Assert.Equal((fresh.Result.Error, fresh.Result.Message), (taken.Result.Error, taken.Result.Message));
        Assert.Same(mailsBefore, harness.Mail.LastTo(Owner));
    }

    [Fact]
    public async Task Behind_the_confirmation_gate_taken_and_new_addresses_are_throttled_alike()
    {
        // Counted differently, the throttle itself would be the oracle: a taken address would start answering
        // "too many attempts" where a new one would not.
        await using var harness = await ClaimedAsync(o =>
        {
            o.RequireConfirmedEmail = true;
            o.SignInAttemptsPerMinute = 2;
        });
        using var scope = harness.NewScope();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService<TestUser, Guid>>();
        Task<AccountOutcome> Register(string email) => accounts.RegisterAsync(
            email, Password, firstRunToken: null, client: "203.0.113.7", cancellationToken: TestContext.Current.CancellationToken);

        await Register("new@example.com");
        await Register("new@example.com");
        var newAgain = await Register("new@example.com");
        await Register(Owner);
        await Register(Owner);
        var takenAgain = await Register(Owner);
        var someoneElse = await Register("colleague@example.com");

        // Per address and client: asking about one address is stopped the same whether it has an account…
        Assert.Equal(AuthError.TooManyAttempts, newAgain.Result.Error);
        Assert.Equal(AuthError.TooManyAttempts, takenAgain.Result.Error);

        // …and several people registering from behind one address are not.
        Assert.Equal(AuthError.EmailNotConfirmed, someoneElse.Result.Error);
    }

    [Fact]
    public async Task A_wrong_password_on_an_unconfirmed_account_still_reads_as_a_wrong_password()
    {
        await using var harness = await ClaimedAsync(o => o.RequireConfirmedEmail = true);

        var result = await SignInAsync(harness, Owner, "WrongPassword1");

        // Answering "confirm your email" here would tell anybody who asked that this address has an
        // account. The confirmation gate is checked after the password for exactly this reason.
        Assert.Equal(AuthError.InvalidCredentials, result.Error);
    }

    [Fact]
    public async Task The_emailed_link_points_at_the_configured_public_origin()
    {
        await using var harness = await ClaimedAsync(o => o.PublicOrigin = "https://app.example.com");

        var link = harness.Mail!.LastTo(Owner)!.Link;

        // Absolute, and on the origin the operator named — never a forwarded host header, which is
        // attacker-controlled and would send a working token to a domain of their choosing.
        Assert.StartsWith("https://app.example.com/confirm-email?", link, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Production", null)]
    [InlineData(null, null)]
    [InlineData("Development", "https://evil.example/")]
    public async Task Outside_development_a_reset_link_is_never_built_from_the_request_s_host(
        string? environment, string? expectedLinkStart)
    {
        // Host: evil.example on a reset request would mail the victim a working token on the attacker's domain.
        var request = new DefaultHttpContext();
        request.Request.Scheme = "https";
        request.Request.Host = new HostString("evil.example");
        await using var harness = new AuthHarness(
            o => o.PublicOrigin = null,
            mail: true,
            extraServices: s =>
            {
                // A host that never says which environment it runs in registers none, and is not in Development.
                if (environment is not null)
                {
                    s.AddSingleton<IHostEnvironment>(new Environment(environment));
                }

                s.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = request });
            });
        await harness.StartAsync();
        await RegisterAsync(harness, Owner, AuthHarness.FirstRunTokenValue);

        await SendResetAsync(harness, Owner);

        if (expectedLinkStart is null)
        {
            Assert.Empty(harness.Mail!.Sent);
        }
        else
        {
            Assert.StartsWith(expectedLinkStart, harness.Mail!.LastTo(Owner)!.Link, StringComparison.Ordinal);
        }
    }

    private sealed class Environment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "Rask.Auth.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
    }

    [Fact]
    public async Task A_token_survives_the_round_trip_through_the_query_string()
    {
        await using var harness = await ClaimedAsync();
        var link = harness.Mail!.LastTo(Owner)!.Link!;

        var (userId, token) = Parse(link);

        // A token is binary sealed by Data Protection; a '+' that reaches the query
        // unencoded arrives as a space and the token silently stops matching — which reads as "the link
        // expired" rather than as an encoding bug, so it is worth pinning that the link round-trips.
        Assert.True((await ConfirmAsync(harness, userId, token)).Succeeded, $"link did not round-trip: {link}");
    }

    /// <summary>A claimed instance with one account, registered and therefore emailed a confirmation.</summary>
    private static async Task<AuthHarness> ClaimedAsync(
        Action<AuthOptions>? configure = null, bool mail = true, TimeProvider? clock = null)
    {
        var harness = new AuthHarness(configure, mail: mail, clock: clock);
        await harness.StartAsync();

        var owner = await RegisterAsync(harness, Owner, AuthHarness.FirstRunTokenValue);

        // With RequireConfirmedEmail on, registering makes the account but signs nobody in to it.
        Assert.True(
            owner.Succeeded || owner.Error == AuthError.EmailNotConfirmed,
            $"harness setup failed: {owner.Error} {owner.Message}");

        return harness;
    }

    [Fact]
    public async Task A_failed_send_answers_exactly_as_an_unknown_address_does()
    {
        // #1011. The failure branch was only reachable for an address that EXISTS, so answering
        // differently there made the page a membership oracle: send two resets, and the one that errors
        // is the registered account. Needing a misconfigured app to reach it is not a defence —
        // misconfigured is a state an attacker can wait for, and enumeration is permanent once done.
        await using var harness = await ClaimedAsync();
        harness.Mail!.Throws = true;

        var known = await SendResetAsync(harness, Owner);
        var unknown = await SendResetAsync(harness, "nobody@example.com");

        Assert.Equal(known.Succeeded, unknown.Succeeded);
        Assert.Equal(known.Error, unknown.Error);
        Assert.True(known.Succeeded);
    }

    [Fact]
    public async Task An_app_with_no_mail_battery_is_still_told_plainly()
    {
        // The other side of that trade, kept. The probe fires BEFORE any address is looked up, so it is
        // uniform across addresses and still tells an app that cannot send mail at all — which is a fact
        // about the app, not about whether an account exists.
        await using var harness = await ClaimedAsync(mail: false);

        var known = await SendResetAsync(harness, Owner);
        var unknown = await SendResetAsync(harness, "nobody@example.com");

        Assert.Equal(AuthError.MailNotConfigured, known.Error);
        Assert.Equal(known.Error, unknown.Error);
    }

    [Fact]
    public async Task A_password_reset_ends_every_session_the_account_had()
    {
        // The reason for a reset is often that somebody else has the password. Their session ends here, not when
        // its cookie happens to expire.
        await using var harness = await ClaimedAsync();
        var owner = (await harness.UserAsync(Owner))!;
        var sessions = harness.Services.GetRequiredService<IAuthSessions>();
        var theirs = await sessions.StartAsync(owner.Id, "203.0.113.9", "someone else", persistent: true, cancellationToken: TestContext.Current.CancellationToken);
        var mine = await sessions.StartAsync(owner.Id, "10.0.0.1", "me", persistent: false, cancellationToken: TestContext.Current.CancellationToken);

        var sent = await RequestResetAsync(harness, Owner);
        var (userId, token) = Parse(sent!.Link!);
        Assert.True((await ResetAsync(harness, userId, token, NewPassword)).Succeeded);

        Assert.Null(await sessions.ResumeAsync(theirs, TestContext.Current.CancellationToken));
        Assert.Null(await sessions.ResumeAsync(mine, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Confirming_twice_says_so_rather_than_blaming_the_link()
    {
        // #1013. A confirmation token is single-use, so the second arrival — a reload, a Back, a link
        // opened twice — reported "that link did not work" about an address that is confirmed, and sent
        // the visitor to request another one, which does the same thing.
        await using var harness = await ClaimedAsync(o => o.RequireConfirmedEmail = true);
        var (userId, token) = Parse(harness.Mail!.LastTo(Owner)!.Link!);

        Assert.True((await ConfirmAsync(harness, userId, token)).Succeeded);

        var again = await ConfirmAsync(harness, userId, token);

        Assert.False(again.Succeeded);
        Assert.Equal(AuthError.EmailAlreadyConfirmed, again.Error);
        Assert.True(await IsConfirmedAsync(harness, Owner));
    }

    [Fact]
    public async Task A_confirmed_address_is_not_told_to_somebody_without_its_link()
    {
        await using var harness = await ClaimedAsync(o => o.RequireConfirmedEmail = true);
        var (userId, token) = Parse(harness.Mail!.LastTo(Owner)!.Link!);
        await ConfirmAsync(harness, userId, token);

        var guess = await ConfirmAsync(harness, userId, "not-the-link");

        Assert.Equal(AuthError.InvalidToken, guess.Error);
    }

    [Theory]
    [InlineData(Owner)]
    [InlineData("nobody@example.com")]
    public async Task With_no_sender_running_a_reset_request_takes_the_same_least_time_for_any_address(string email)
    {
        // The clock moves only by the delays the request asks for, so what it reads after is the wait the request chose:
        // the floor, whole, for an address with an account and one without, however long the machine took.
        var clock = new DelayOnlyClock();
        await using var harness = await ClaimedAsync(o => o.ResetAnswerFloor = TimeSpan.FromMilliseconds(200), clock: clock);
        harness.Services.GetRequiredService<PasswordResetQueue>().IsRunning = false;
        var started = clock.GetTimestamp();

        var result = await AskForResetAsync(harness, email);

        Assert.True(result.Succeeded);
        Assert.Equal(TimeSpan.FromMilliseconds(200), clock.GetElapsedTime(started));
    }

    [Theory]
    [InlineData(Owner)]
    [InlineData("nobody@example.com")]
    public async Task A_reset_request_answers_at_once_and_mails_in_the_background(string email)
    {
        await using var harness = await ClaimedAsync(o => o.ResetAnswerFloor = TimeSpan.FromSeconds(5));
        var started = System.Diagnostics.Stopwatch.GetTimestamp();

        var result = await AskForResetAsync(harness, email);
        var answeredIn = System.Diagnostics.Stopwatch.GetElapsedTime(started);
        await harness.Services.GetRequiredService<PasswordResetQueue>().WhenIdle();

        Assert.True(result.Succeeded);
        Assert.True(answeredIn < TimeSpan.FromSeconds(5), $"answered in {answeredIn}");
        Assert.Equal(email == Owner, harness.Mail!.LastTo(email) is not null);
    }

    private static async Task<AuthResult> RegisterAsync(
        AuthHarness harness, string email, string? firstRunToken = null)
    {
        using var scope = harness.NewScope();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService<TestUser, Guid>>();
        return (await accounts.RegisterAsync(email, Password, firstRunToken, client: null)).Result;
    }

    private static async Task<AuthResult> SignInAsync(AuthHarness harness, string email, string password)
    {
        using var scope = harness.NewScope();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService<TestUser, Guid>>();
        return (await accounts.ValidateAsync(email, password, client: null)).Result;
    }

    // Asks, and waits for the background sender to have worked it through, so the outbox can be read after.
    private static async Task<AuthResult> SendResetAsync(AuthHarness harness, string email)
    {
        var result = await AskForResetAsync(harness, email);
        await harness.Services.GetRequiredService<PasswordResetQueue>().WhenIdle();
        return result;
    }

    private static async Task<AuthResult> AskForResetAsync(AuthHarness harness, string email)
    {
        using var scope = harness.NewScope();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService<TestUser, Guid>>();
        return await accounts.SendPasswordResetAsync(email, client: null);
    }

    /// <summary>Asks for a reset and returns the message that went out.</summary>
    private static async Task<SentMail?> RequestResetAsync(AuthHarness harness, string email)
    {
        var result = await SendResetAsync(harness, email);
        Assert.True(result.Succeeded, $"reset request failed: {result.Error}");

        var sent = harness.Mail!.LastTo(email);
        Assert.NotNull(sent);
        Assert.Contains("/reset-password", sent.Link ?? "", StringComparison.Ordinal);

        return sent;
    }

    private static async Task<AuthResult> ResetAsync(
        AuthHarness harness, string userId, string token, string password)
    {
        using var scope = harness.NewScope();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService<TestUser, Guid>>();
        return await accounts.ResetPasswordAsync(userId, token, password);
    }

    private static async Task<AuthResult> ConfirmAsync(AuthHarness harness, string userId, string token)
    {
        using var scope = harness.NewScope();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService<TestUser, Guid>>();
        return await accounts.ConfirmEmailAsync(userId, token);
    }

    private static async Task<bool> IsConfirmedAsync(AuthHarness harness, string email) =>
        (await harness.UserAsync(email))?.IsEmailConfirmed == true;

    /// <summary>Reads the two values back out of a link, the way the landing page's query params do.</summary>
    private static (string UserId, string Token) Parse(string link)
    {
        var query = HttpUtility.ParseQueryString(new Uri(link).Query);
        return (query["userId"] ?? "", query["token"] ?? "");
    }
}
