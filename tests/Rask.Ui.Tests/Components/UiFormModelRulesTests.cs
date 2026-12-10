using Microsoft.EntityFrameworkCore;
using Rask.Core;
using Rask.Data;
using Rask.Values;
using Page = Rask.Testing.Page;

namespace Rask.UiTests.Components;

using static Rask.UiTests.Markup;

/// <summary>
///     <c>IRules</c> under <c>Ui.Form.Model</c>: over an entry's generated request given rules of its own
///     (<c>Crew.CreateRequest</c>) and over a model written by hand. Each problem lands under the bound member, as a field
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
        var page = Page.Visit(Create);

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
        var page = Page.Visit(Create);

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

    [Fact]
    public async Task A_hand_written_model_under_Ui_Form_Model_says_a_member_problem_under_its_field_and_a_whole_one_in_the_summary()
    {
        var window = new Window { From = 5, To = 1 };
        var saved = 0;
        var page = Page.Render(() => Ui.Form.Model(window).OnSubmit(_ => { saved++; return Task.CompletedTask; })[w => [
            Validation.Summary,
            Ui.Input.Bind(() => w.From).Label("From").Id("from"),
            Ui.Input.Bind(() => w.To).Label("To").Id("to"),
            Ui.Button.Submit["Save"]
        ]]);

        await page.On("form").Submit();

        Assert.Equal(Window.Backwards, page.TextOf("#to-error"));
        page.Shows(Window.Whole);
        Assert.Equal(0, saved);
    }

    private Task<TestDatabase> StartAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_store.ConnectionString), cancellationToken: TestContext.Current.CancellationToken);

    private sealed class Window : IRules
    {
        public const string Backwards = "To comes after From.";
        public const string Whole = "Pick a window.";

        public int From { get; set; }

        public int To { get; set; }

        public async IAsyncEnumerable<Problem> Rules()
        {
            if (To < From)
            {
                yield return Problem.At(To, Backwards);
                yield return Problem.Whole(Whole);
            }
        }
    }
}
