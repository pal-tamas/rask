using System.Reflection;
using System.Reflection.Emit;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Server.Tests.App;

/// <summary>
///     A <see cref="RaskApp"/> writes the document around the App — the charset and viewport, the dark-mode
///     script and the app's stylesheet — so an App is a title and a router.
/// </summary>
/// <remarks>
///     The dark-mode script is on every page, before the stylesheets, so a
///     page follows the reader's appearance from its first paint. Without it a scaffold's <c>dark:</c> utilities never
///     turn on.
/// </remarks>
[Collection(RaskAppCollection.Name)]
public sealed class RaskAppDocumentTests
{
    [Fact]
    public async Task An_App_that_writes_only_its_title_gets_the_document_around_it()
    {
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0")).Build<MinimalApp>();

        var html = await PageAsync(app);

        Assert.Contains("<html lang=\"en\">", html, StringComparison.Ordinal);
        var charset = html.IndexOf("charset=\"utf-8\"", StringComparison.Ordinal);
        var appearance = html.IndexOf("data-rask-appearance=\"", StringComparison.Ordinal);
        var title = html.IndexOf("rask-server-tests</title>", StringComparison.Ordinal);
        Assert.True(
            charset >= 0 && appearance > charset && title > appearance,
            $"expected charset, the appearance script, then title:\n{html}");
        Assert.Contains("name=\"viewport\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("rel=\"stylesheet\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_hand_wired_host_writes_the_same_document_around_its_App()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.AddRask();
        var app = builder.Build();
        app.UseRouting();
        app.MapRask<MinimalApp>();
        await app.StartAsync(TestContext.Current.CancellationToken);

        string html;
        try
        {
            html = await app.GetTestClient().GetStringAsync("/", TestContext.Current.CancellationToken);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }

        Assert.Contains("charset=\"utf-8\"", html, StringComparison.Ordinal);
        Assert.Contains("name=\"viewport\"", html, StringComparison.Ordinal);
        Assert.Contains("data-rask-appearance", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_app_that_writes_its_own_head_and_shell_still_gets_the_appearance_script()
    {
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0")).Build<OwnShellApp>();

        var html = await PageAsync(app);

        Assert.Single(Regex.Matches(html, "data-rask-appearance=\""));
        Assert.Contains("<html lang=\"hu\">", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_app_that_writes_its_own_appearance_script_gets_exactly_one_and_it_is_its_own()
    {
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0")).Build<OwnAppearanceApp>();

        var html = await PageAsync(app);

        var scripts = Regex.Matches(html, "data-rask-appearance=\"").Count;
        Assert.Equal(1, scripts);
        Assert.Contains("K='app.look'", html, StringComparison.Ordinal);
        Assert.True(
            html.IndexOf("data-rask-appearance", StringComparison.Ordinal) < html.IndexOf("</title>", StringComparison.Ordinal),
            $"the app's script took the host's place ahead of what the app writes:\n{html}");
    }

    [Fact]
    public void The_stylesheet_the_build_compiled_is_the_one_the_page_links()
    {
        var metadata = new CustomAttributeBuilder(
            typeof(AssemblyMetadataAttribute).GetConstructor([typeof(string), typeof(string)])!,
            [RaskDocument.StylesheetMetadata, "css/app.css"]);
        var assembly = AssemblyBuilder.DefineDynamicAssembly(
            new AssemblyName("StyledApp"), AssemblyBuilderAccess.Run, [metadata]);

        var styled = RaskDocument.For(assembly);
        var unstyled = RaskDocument.For(typeof(MinimalApp).Assembly);

        Assert.Equal("css/app.css", styled.AppStylesheet);
        Assert.Null(unstyled.AppStylesheet);
    }

    private static async Task<string> PageAsync(WebApplication app)
    {
        await app.StartAsync();
        try
        {
            var address = app.Services.GetRequiredService<IServer>()
                .Features.Get<IServerAddressesFeature>()!.Addresses.First();
            using var client = new HttpClient { BaseAddress = new Uri(address) };
            return await client.GetStringAsync("/");
        }
        finally
        {
            await app.StopAsync();
        }
    }
}
