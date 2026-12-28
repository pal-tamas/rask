using Microsoft.EntityFrameworkCore;
using Rask.Core;
using Rask.Data;
using Rendered = Rask.Testing.Rendered;

namespace Rask.UiTests.Components;

using static Rask.Markup;

/// <summary>
///     <c>Ui.Form.Model(query)</c> over <c>Crew.UpdateRequest.Of(id)</c>, submitted by the page's own handler: the version
///     the request was read at is checked and nothing is submitted again unasked, since the handler is the app's and may do
///     more than the one entry. What <c>Form.For(Crew.Update, id)</c> does instead is <see cref="UiAggregateEditorTests" />'.
/// </summary>
public sealed class UiRequestFormSavedElsewhereTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly InMemorySqlite _store = new();

    public void Dispose() => _store.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_record_saved_meanwhile_is_not_overwritten_and_what_was_typed_stays_even_when_no_field_differs()
    {
        await using var database = await TestDatabase.Start(o => o.UseSqlite(_store.ConnectionString), cancellationToken: Token);
        using var toasts = Toast.Fake();
        var ada = await Crew.Create("Ada", Token);
        var page = await OpenedAsync(ada.Id);
        await page.On("#name").Change("Ada Lovelace");
        await Crew.Update(ada.Id, "Grace", Token);
        await Crew.Update(ada.Id, "Ada", Token);

        await page.On("form").Submit();

        Assert.Equal("Ada", (await Crew.Find(ada.Id, Token)).Name);
        Assert.Equal("Ada Lovelace", page.Find("#name").Attribute("value"));
        toasts.Shown("Someone else changed this in the meantime. Reload it and try again.").Once();
    }

    // The form once its query has answered, as a live session draws it once the read lands.
    private static async Task<Rendered> OpenedAsync(int id)
    {
        var page = Rendered.Render(new CrewRequestPage(id));
        var deadline = DateTimeOffset.UtcNow + Patience;
        while (!page.Exists("#name"))
        {
            Assert.True(DateTimeOffset.UtcNow < deadline, "The form never showed what it read: " + page.Html);
            await Task.Delay(20, Token);
            page.Render();
        }

        return page;
    }

    private sealed class CrewRequestPage(int id) : Component
    {
        private Query<Crew.UpdateRequest> Model => Query(() => Crew.UpdateRequest.Of(id));

        protected override Component? Render() =>
            Ui.Form.Model(Model).OnSubmit(r => Crew.Update(id, r))[r => [Input.Bind(() => r.Name).Id("name"), Button["Save"]]];
    }
}
