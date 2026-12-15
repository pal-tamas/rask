using Microsoft.EntityFrameworkCore;
using Rask.Core;
using Rask.Data;
using Rendered = Rask.Testing.Rendered;

namespace Rask.UiTests.Components;

using static Rask.Markup;

/// <summary>
///     <c>IRules</c> on an entry's generated request given rules of its own (<c>Crew.CreateRequest</c>). Each problem lands under the bound member, as a field
///     is committed and on submit (commit is covered over Core's Form.Model in ModelRulesFormTests); a refused request is never stored, and the entry's own overload refuses it too.
/// </summary>
[Collection(AggregateEditorCollection.Name)]
public sealed class UiFormModelRulesTests : IDisposable
{
    private const string Create = "/ui-flyout/crew/create";

    private readonly InMemorySqlite _store = new();

    public void Dispose() => _store.Dispose();

    [Fact]
    public async Task A_requests_own_rule_refuses_its_submit_under_the_bound_member_and_nothing_is_stored()
    {
        await using var database = await StartAsync();
        var page = Rendered.Visit(Create);

        await page.On("#name").Change(Crew.Mutineer);
        await page.On("form").Submit();

        Assert.Equal(Crew.NoMutineers, page.TextOf("#name-error"));
        Assert.True(page.Exists("dialog"));
        Assert.Empty(await database.Context.Set<Crew>().ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_request_its_rules_keep_is_stored()
    {
        await using var database = await StartAsync();
        var page = Rendered.Visit(Create);

        await page.On("#name").Change("Grace");
        await page.On("form").Submit();

        Assert.False(page.Exists("dialog"));
        Assert.Equal(["Grace"], await database.Context.Set<Crew>().Select(c => c.Name).ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task The_entrys_own_overload_refuses_the_request_its_rules_refuse()
    {
        await using var database = await StartAsync();

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(
            () => Crew.Create(new Crew.CreateRequest { Name = Crew.Mutineer }, TestContext.Current.CancellationToken));

        Assert.Equal([Crew.NoMutineers], refused.Errors["Name"]);
        Assert.Empty(await database.Context.Set<Crew>().ToListAsync(TestContext.Current.CancellationToken));
    }

    private Task<TestDatabase> StartAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_store.ConnectionString), cancellationToken: TestContext.Current.CancellationToken);
}
