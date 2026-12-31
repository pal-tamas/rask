using Rask.Core.Forms;
using Rask.Core.Messaging;
using Rask.Wire;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Core.Tests.Components;

using static Rask.Markup;

/// <summary><c>.Saved("…")</c>: a toast for a save that went through, and for nothing else, on a form over a model and on one over a query.</summary>
public sealed partial class FormSavedTests
{
    private const string Words = "The draft is saved.";

    public static TheoryData<string> Kinds => ["model", "query"];

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task A_save_that_went_through_says_it_once_each_time(string kind)
    {
        var page = await Page(kind, _ => Task.CompletedTask);
        using var toasts = Toast.Fake();

        await page.On("form").Submit();
        toasts.Shown(Words).Once();
        toasts.Shown(Words).As(ToastLevel.Success);
        await page.On("form").Submit();

        Assert.Equal(2, toasts.Shown(Words).Count);
    }

    [Theory]
    [InlineData("model", "refused")]
    [InlineData("model", "changed")]
    [InlineData("model", "thrown")]
    [InlineData("model", "called off")]
    [InlineData("query", "refused")]
    [InlineData("query", "changed")]
    [InlineData("query", "thrown")]
    [InlineData("query", "called off")]
    public async Task A_save_that_did_not_says_nothing_of_it(string kind, string how)
    {
        var page = await Page(kind, async _ =>
        {
            await Task.Yield();
            throw how switch
            {
                "refused" => new FieldsSaid(new FieldFailure("Taken.", ["Title"])),
                "changed" => new Stale("Someone changed this meanwhile."),
                "called off" => new OperationCanceledException(),
                _ => new InvalidOperationException("The disk is full."),
            };
        });
        using var toasts = Toast.Fake();

        await page.On("form").Submit();

        toasts.Shown(Words).Never();
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task A_form_its_rules_refuse_says_nothing_of_a_save(string kind)
    {
        var saves = 0;
        var page = await Page(kind, _ => Task.FromResult(saves++), title: "");
        using var toasts = Toast.Fake();

        await page.On("form").Submit();

        Assert.Equal(0, saves);
        toasts.Shown(Words).Never();
    }

    [Fact]
    public async Task It_is_said_after_what_the_handler_says_and_not_before_the_save_is_done()
    {
        var gate = new TaskCompletionSource();
        var page = await Page("model", _ => gate.Task);
        using var toasts = Toast.Fake();

        var saving = page.On("form").Submit();
        toasts.Shown(Words).Never();
        gate.SetResult();
        await saving;
        await page.Settled();

        toasts.Shown(Words).Once();
    }

    private static async Task<Rendered> Page(string kind, Func<Draft, Task> save, string title = "Notes")
    {
        var page = Rendered.Render(new SavedPage(kind, save, title));
        await page.Settled();
        return page;
    }

    private sealed class FieldsSaid(params FieldFailure[] failures) : Exception("refused"), IFieldFailures
    {
        public IReadOnlyList<FieldFailure> Failures => failures;
    }

    private sealed class SavedPage(string kind, Func<Draft, Task> save, string title) : Component
    {
        private readonly Draft _draft = new() { Title = title };

        private Query<Draft> Read => Query(() => Task.FromResult(new Draft { Title = title }));

        protected override Component? Render() => kind switch
        {
            "model" => Form.Model(_draft).OnSubmit(save).Saved(Words)[Input.Bind(() => _draft.Title)],
            _ => Form.Model(Read).OnSubmit(save).Saved(Words)[d => [Input.Bind(() => d.Title)]],
        };
    }
}
