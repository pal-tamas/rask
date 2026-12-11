using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;

namespace Rask.Spa.Hosting.Tests.Infrastructure;

/// <summary>
///     A host running <see cref="RaskSpaEndpointExtensions.MapRaskSpa" />.
/// </summary>
/// <remarks>
///     Deliberately not in a shared xUnit collection. This package writes no process-wide state — a
///     consequence of it taking no dependency on <c>Rask.Core</c> — and what it does change on the host
///     (the web root's file provider) belongs to that host alone, so these tests run in parallel.
/// </remarks>
internal sealed class SpaTestServer : IAsyncDisposable
{
    private readonly WebApplication _app;

    private SpaTestServer(WebApplication app)
    {
        _app = app;
        Http = app.GetTestServer().CreateClient();
    }

    public HttpClient Http { get; }

    public IServiceProvider Services => _app.Services;

    public async ValueTask DisposeAsync()
    {
        Http.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    public static async Task<SpaTestServer> CreateAsync(
        string? distPath,
        string environment = "Production",
        string pathBase = "",
        bool withCompression = false,
        bool withApi = false,
        Action<SpaHostingOptions>? configure = null,
        string? contentRoot = null,
        Dictionary<string, string?>? settings = null,
        bool withDashboard = false)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = environment,
            // Pinned to a directory with no wwwroot unless a test asks otherwise, so the
            // published-app resolution step is exercised only when it is the thing under test.
            ContentRootPath = contentRoot ?? Path.GetTempPath(),
        });
        builder.WebHost.UseTestServer();

        if (settings is not null)
        {
            // What appsettings.json would carry; MapRaskSpa reads Rask:Spa from it while mapping.
            builder.Configuration.AddInMemoryCollection(settings);
        }

        if (withCompression)
        {
            builder.Services.AddRaskSpaHost();
        }

        var app = builder.Build();
        app.UseRouting();

        if (withApi)
        {
            // Mapped before MapRaskSpa, which is the documented contract.
            app.MapGet("/external/api/ping", () => Results.Text("pong"));
        }

        if (withDashboard)
        {
            // The operator dashboard's catch-all, which sends whatever it is handed under /_rask to sign in.
            app.MapGet("/_rask/{**path}", () => Results.Redirect("/login"));
        }

        app.MapRaskSpa(distPath, pathBase, configure);

        await app.StartAsync();
        return new SpaTestServer(app);
    }
}
