// No token is passed: Rask.Testing's hook makes the test's own the ambient one, which every call here uses.
#pragma warning disable xUnit1051
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Testing.Fixture.Stands;

namespace Rask.Testing.Database.Tests;

/// <summary>A list that reads its rows by a query of its own.</summary>
[Route("/firm-tests")]
public sealed partial class FirmsPage : Component
{
    private Query<List<string>> Names => Query(() => Company.OrderBy(c => c.Name).Select(c => c.Name));

    protected override Component? Render() =>
    [
        P[$"Firms: {string.Join(", ", Names.Data ?? [])}."],
        Button.Id("found").OnClick(() => Company.Named("Founded").Save())["Found"]
    ];
}

/// <summary>A form over the list, its text read from the database as it is made.</summary>
[Route("/firm-tests/{Id}/rename"), Over<FirmsPage>]
public sealed partial class FirmRename : Component
{
    private string? _saved;

    public string Id { get; set; } = "";

    private string? Typed { get; set; }

    protected override Task OnMount()
    {
        Typed = Id;
        return Task.CompletedTask;
    }

    protected override Component? Render() =>
    [
        Input.Bind(() => Typed).Id("typed").AriaLabel("Name"),
        Button.Id("draw").OnClick(static () => { })["Draw"],
        Button.Id("save").OnClick(() => _saved = Typed)["Save"],
        P[$"Saved: {_saved}."]
    ];
}

// What is typed into a page over a list is the reader's until they save it, whatever anybody saves meanwhile.
public sealed partial class PagesOverListTests : ComponentTest
{
    [Fact]
    public async Task What_was_typed_over_a_list_is_saved_after_the_list_has_been_read_again()
    {
        await using var database = await TestDatabase.Start<StandsContext>();
        await Company.Named("Acme").Save();
        var page = Open("/firm-tests/Acme/rename");
        await page.Settled();
        await page.On("#typed").Change("Acme and Sons");
        await page.On("#draw").Click();
        await page.Settled();

        for (var i = 0; i < 3; i++)
        {
            await Company.Named($"Birch {i}").Save();
            await page.Settled();
        }

        await page.On("#save").Click();
        await page.Settled();
        Assert.Contains("Firms: Acme, Birch 0, Birch 1, Birch 2.", page.Html);
        Assert.Contains("Saved: Acme and Sons.", page.Html);
    }

    [Fact]
    public async Task What_was_typed_over_a_list_is_saved_after_another_reader_has_added_to_it()
    {
        await using var database = await TestDatabase.Start<StandsContext>();
        await Company.Named("Acme").Save();
        var page = Open("/firm-tests/Acme/rename");
        var another = Open("/firm-tests");
        await page.Settled();
        await another.Settled();
        await page.On("#typed").Change("Acme and Sons");
        await page.On("#draw").Click();
        await page.Settled();

        await another.On("#found").Click();
        await another.Settled();
        await page.Settled();

        await page.On("#save").Click();
        await page.Settled();
        Assert.Contains("Firms: Acme, Founded.", page.Html);
        Assert.Contains("Saved: Acme and Sons.", page.Html);
    }

    // Over the test's database, which the reads and the saves here are bound to: the project's own app is another matter.
    private static Rendered Open(string url) => Visit(url, new ServiceCollection().AddLogging().BuildServiceProvider());
}
