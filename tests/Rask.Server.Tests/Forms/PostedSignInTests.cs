using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Rask.Auth;
using Rask.Core;
using Rask.Core.Authentication;
using Rask.Data;
using Rask.Mailing;
using Rask.Server.Tests.App;
using Rask.Server.Tests.Infrastructure;
using Rask.Server.Tests.WebSockets;
using Rask.Wire;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.Tests.Forms;

/// <summary>
///     A guesser is slowed down alike whether a form reaches the server over the live connection or is sent by a browser without script: both are counted together, by the
///     address they come from and the account they name.
/// </summary>
public sealed class PostedSignInTests : IDisposable
{
    private const string Ada = "ada@example.org";
    private const string Right = "correct-horse-1";

    private readonly AccountTries _tries = new();
    private readonly InMemorySqlite _database = new();
    private readonly RaskTestHost _host;

    public PostedSignInTests()
    {
        _host = RaskTestHost.Create<AccountPage>(
            configureServices: services =>
            {
                services.AddSingleton(_tries);
                services.AddRaskData();
                services.AddDbContextFactory<PostedAccountsDb>((sp, o) => o.UseSqlite(_database.ConnectionString).AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));
                services.AddSingleton(new PasswordHasher(iterations: 1_000));
                services.AddSingleton<IMail, NoPost>();
                services.AddRaskAuth<PostedAccountsDb>(static o =>
                {
                    o.FirstRunToken = "first";
                    o.PublicOrigin = "https://rask.test";
                    o.SignInAttemptsPerMinute = 3;
                });
            },
            // Both ways come from one address, but where a test says another.
            configureMiddleware: static app => app.Use(static (context, next) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Parse(context.Request.Headers["reader"] == "elsewhere" ? "10.0.0.2" : "10.0.0.1");
                return next(context);
            }));
        using var db = _host.Services.GetRequiredService<IDbContextFactory<PostedAccountsDb>>().CreateDbContext();
        db.Database.EnsureCreated();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _host.Dispose();
        _database.Dispose();
    }

    [Theory]
    [InlineData(AccountFlow.SignIn)]
    [InlineData(AccountFlow.Register)]
    [InlineData(AccountFlow.Reset)]
    public async Task Tries_over_the_connection_and_by_post_are_counted_together(AccountFlow flow)
    {
        await RegisteredAsync();
        _tries.Flow = flow;

        await PressAsync(Ada, "wrong-horse-1");
        await PostAsync(Ada, "wrong-horse-1");
        await PressAsync(Ada, "wrong-horse-1");
        Assert.DoesNotContain(AuthError.TooManyAttempts, _tries.Said);

        // The fourth, whichever way it comes, and with the right password too.
        Assert.Equal(AuthError.TooManyAttempts, await PostAsync(Ada, Right));
        Assert.Equal(AuthError.TooManyAttempts, await PressAsync(Ada, Right));
        Assert.NotEqual(AuthError.TooManyAttempts, await PostAsync(Ada, Right, from: "elsewhere"));
    }

    [Theory]
    [InlineData(AccountFlow.SignIn)]
    [InlineData(AccountFlow.Reset)]
    public async Task Another_account_from_the_same_address_is_not_held(AccountFlow flow)
    {
        await RegisteredAsync();
        _tries.Flow = flow;
        for (var i = 0; i < 3; i++)
        {
            await PostAsync(Ada, "wrong-horse-1");
        }

        Assert.Equal(AuthError.TooManyAttempts, await PostAsync(Ada, Right));
        Assert.NotEqual(AuthError.TooManyAttempts, await PostAsync("grace@example.org", Right));
    }

    private async Task RegisteredAsync()
    {
        await using var scope = _host.Services.CreateAsyncScope();
        var made = await scope.ServiceProvider.GetRequiredService<IAccountFlows>().RegisterAsync(Ada, Right, "first", client: null, Token);
        Assert.True(made.Result.Succeeded, $"{made.Result.Error} {made.Result.Message}");
    }

    private async Task<AuthError?> PostAsync(string email, string password, string? from = null)
    {
        var before = _tries.Said.Count;
        var form = (await ServedPage.OpenAsync(_host, "/", from))["account"].Set("Email", email).Set("Password", password);
        using var answer = await ServedPage.SendAsync(_host, "/", form, from);
        Assert.NotEqual(HttpStatusCode.Conflict, answer.StatusCode);
        Assert.Equal(before + 1, _tries.Said.Count); // one post counts once
        return _tries.Said.Last();
    }

    private async Task<AuthError?> PressAsync(string email, string password)
    {
        var before = _tries.Said.Count;
        var (html, sessionId) = await HeardFieldTests.StartAsync(_host);
        await using var connection = await LiveTestConnection.OpenAsync(_host, LiveTransportKind.WebSocket, sessionId);
        await connection.SendRawAsync(HeardFieldTests.Batch(
            HeardFieldTests.Change(html, "email", email), HeardFieldTests.Change(html, "password", password),
            $$$"""{"id":"{{{HeardFieldTests.Submit(html)}}}","type":"submit","form":{},"v":0}"""));
        await connection.SettledAsync();
        Assert.Equal(before + 1, _tries.Said.Count);
        return _tries.Said.Last();
    }

    // Takes every mail and sends none.
    private sealed class NoPost : IMail
    {
        public Task Add(Mail.Message email, DateTimeOffset? at, TimeSpan? after, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}

/// <summary>What a reader asks of an account.</summary>
public enum AccountFlow
{
    /// <summary>To sign in.</summary>
    SignIn,

    /// <summary>To make one.</summary>
    Register,

    /// <summary>To be sent a link that sets a new password.</summary>
    Reset,
}

/// <summary>What the page asks, and what it was told each time.</summary>
public sealed class AccountTries
{
    public AccountFlow Flow { get; set; }

    public ConcurrentQueue<AuthError?> Said { get; } = new();
}

/// <summary>The accounts' database.</summary>
public sealed class PostedAccountsDb(DbContextOptions<PostedAccountsDb> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.AddRaskAuth();
        modelBuilder.ApplyRaskConventions();
    }
}

/// <summary>An e-mail and a password, for whatever the test asks of the account.</summary>
public sealed partial class AccountPage(AccountTries tries, IAuth auth) : Component
{
    private readonly Credentials _typed = new();

    protected override Component? HeadAssets => Markup.Title["account"];

    protected override string? HtmlLang => null;

    protected override Component? Render() =>
        Form.Model(_typed).OnSubmit(Ask).Id("account")[
            Input.Bind(() => _typed.Email).Id("email"),
            Input.Bind(() => _typed.Password).Type(InputType.Password).Id("password"),
            Button.Type(ButtonType.Submit)["Go"]];

    private async Task Ask(Credentials typed)
    {
        var told = tries.Flow switch
        {
            AccountFlow.Register => await auth.Register(typed.Email, typed.Password),
            AccountFlow.Reset => await auth.SendPasswordReset(typed.Email),
            _ => await auth.SignIn(typed.Email, typed.Password),
        };
        tries.Said.Enqueue(told.Error);
    }

    private sealed class Credentials
    {
        public string Email { get; set; } = "";

        public string Password { get; set; } = "";
    }
}
