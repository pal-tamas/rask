using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Rask.Testing.Fixture.App;

namespace Rask.Testing.Host.Tests;

/// <summary>What the tests of a real app left untouched, its endpoints among them. After the others: the record is the process's.</summary>
[Collection(AfterAll.Name)]
public sealed class PressedTests
{
    // No other test here asks for the file, nor for who is signed in.
    [Fact]
    public async Task An_endpoint_is_listed_until_a_test_asks_for_it()
    {
        Assert.Contains("GET /guests.txt", Listed());
        Assert.Contains("GET /api/auth/me", Listed());

        // The app's own mapping on a server of the test's, as a test of an endpoint alone does it.
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<Guestbook>();
        await using var app = builder.Build();
        GuestList.Map(app);
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.GetTestClient();
        using var answer = await client.GetAsync(new Uri("/guests.txt", UriKind.Relative), TestContext.Current.CancellationToken);
        answer.EnsureSuccessStatusCode();

        Assert.DoesNotContain("GET /guests.txt", Listed());
        Assert.Contains("GET /api/auth/me", Listed());
    }

    // The framework maps its own (the live socket, the scripts): no test of the app's owes them anything.
    [Fact]
    public void Only_the_apps_own_endpoints_are_listed() =>
        Assert.All(
            Listed().Where(line => line.Contains(" /", StringComparison.Ordinal)),
            line => Assert.Contains(line, new[] { "GET /guests.txt", "GET /api/auth/me", "POST /api/auth/logout", "GET /fixture/sign-in/{name}" }));

    [Fact]
    public async Task A_page_visited_in_the_booted_app_lists_what_it_drew_by_its_file()
    {
        var page = Rendered.Visit("/roster");
        Assert.Contains(Listed(), line => line.StartsWith("Pages.cs:", StringComparison.Ordinal) && line.EndsWith(" RosterPage.Reload", StringComparison.Ordinal));

        await page.Click("Reload");

        Assert.DoesNotContain(Listed(), line => line.EndsWith(" RosterPage.Reload", StringComparison.Ordinal));
    }

    private static IReadOnlyList<string> Listed() => Pressed.Never(typeof(App).Assembly);
}

/// <summary>Tests that ask what the run did, after every test that runs beside others.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class AfterAll
{
    public const string Name = "After all";
}
