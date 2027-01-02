using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Rask.Pdf.Tests;
using Rask.Server;
using Rask.Server.Authentication;

namespace Rask.Pdf.Tests.Host;

/// <summary>
/// A hand-wired Rask server — AddRask, MapRask, and Rask.Pdf found by AddRask itself — with its own web root, and a way to call
/// <c>Pdf.From</c> as a given user would from a handler of theirs.
/// </summary>
internal sealed class PrintHost : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly DirectoryInfo _webRoot;

    private PrintHost(WebApplication app, DirectoryInfo webRoot)
    {
        _app = app;
        _webRoot = webRoot;
    }

    /// <summary>The header the test middleware reads the request's user from.</summary>
    public const string UserHeader = "X-Test-User";

    public IServiceProvider Services => _app.Services;

    public HttpClient Http => _app.GetTestClient();

    /// <summary>Starts the host; <paramref name="files"/> are written into its web root first.</summary>
    /// <param name="files">Written into its web root first.</param>
    /// <param name="chromium">The browser; the test machine's unless set.</param>
    /// <param name="timeout"><c>Rask:Pdf:Timeout</c>; the default unless set.</param>
    /// <param name="settle"><c>Rask:Server:QuiescenceTimeout</c>, how long a page has to load; the default unless set.</param>
    /// <param name="gate">What the held pages wait on; a fresh one unless set.</param>
    public static async Task<PrintHost> Start(
        IReadOnlyDictionary<string, byte[]>? files = null, string? chromium = null, TimeSpan? timeout = null, TimeSpan? settle = null, PrintGate? gate = null)
    {
        var webRoot = Directory.CreateTempSubdirectory("rask-pdf-webroot-");
        foreach (var (path, body) in files ?? new Dictionary<string, byte[]>(StringComparer.Ordinal))
        {
            var target = Path.Combine(webRoot.FullName, path.TrimStart('/'));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await File.WriteAllBytesAsync(target, body);
        }

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { WebRootPath = webRoot.FullName });
        builder.WebHost.UseTestServer();
        builder.Configuration["Rask:Pdf:ChromiumPath"] = chromium ?? TestChromium.Installed ?? "/nowhere/chromium";
        builder.Configuration["Rask:Pdf:NoSandbox"] = TestChromium.NoSandbox.ToString(CultureInfo.InvariantCulture);
        if (timeout is { } limit)
        {
            builder.Configuration["Rask:Pdf:Timeout"] = limit.ToString("c", CultureInfo.InvariantCulture);
        }

        if (settle is { } budget)
        {
            builder.Configuration["Rask:Server:QuiescenceTimeout"] = budget.ToString("c", CultureInfo.InvariantCulture);
        }

        builder.Services.AddSingleton(gate ?? new PrintGate());
        builder.Services.AddAuthorization();
        builder.AddRask();

        var app = builder.Build();

        // The request's user, as an authentication handler would set it: named by a header, for the endpoint tests.
        app.Use((context, next) =>
        {
            if (context.Request.Headers.TryGetValue(UserHeader, out var name))
            {
                context.User = SignedIn(name.ToString());
            }

            return next(context);
        });

        // Pdf.From in a minimal-API endpoint, as a download button's endpoint would call it.
        app.MapGet("/download/shipping", async () => Results.File(await Pdf.From(Routes.ShippingReportPage()), Pdf.ContentType));
        app.MapGet("/download/mine", async () =>
        {
            try
            {
                return Results.File(await Pdf.From(Routes.MyReportPage()), Pdf.ContentType);
            }
            catch (UnauthorizedAccessException)
            {
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }
        });

        app.MapRask<PrintTestApp>();
        await app.StartAsync();
        return new PrintHost(app, webRoot);
    }

    /// <summary>Runs <paramref name="print"/> as a handler of <paramref name="user"/>'s session would.</summary>
    public async Task<byte[]> As(ClaimsPrincipal user, Func<Task<byte[]>> print)
    {
        var scope = _app.Services.CreateAsyncScope();
        await using (scope)
        {
            scope.ServiceProvider.GetRequiredService<SessionUserProvider>().Set(user);
            using (Ambient.Enter(scope.ServiceProvider))
            {
                return await print();
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
        _webRoot.Delete(recursive: true);
    }

    public static ClaimsPrincipal Anonymous { get; } = new(new ClaimsIdentity());

    public static ClaimsPrincipal SignedIn(string name, params string[] roles) => new(new ClaimsIdentity(
        [new Claim(ClaimTypes.Name, name), new Claim(ClaimTypes.NameIdentifier, name), .. roles.Select(role => new Claim(ClaimTypes.Role, role))],
        "Test"));
}
