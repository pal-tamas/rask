using Rask.Core;
using Rask.Core.Forms;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Wire;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     The first change of a control that shows and hides other fields, after a save was refused, in a real
///     browser over a store that answers each commit: diffs answer it, and the page never follows them.
/// </summary>
/// <remarks>
///     A store's answer arms the form's own timer, which asks for one more render a moment later. That render
///     drew nothing new, but wrote the invalid field's two ARIA attributes in the other order, and the page was
///     sent for it, onto whatever the reader had typed since.
///     <para>
///         One journey: a step for each kind that brings fields of its own, each over a page reloaded so the kind it
///         chooses is the first change after the refused save.
///     </para>
/// </remarks>
public sealed class KindChosenAfterRefusedSaveTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    // The form's timer asks for its render 200 ms after the store has answered.
    private const int TimerAndAFewFramesMs = 1000;

    // The kind chosen, and a label only the fields it asks for carry.
    private static readonly (string Kind, string Appears)[] Choices = [("Quarterly", "Quarter"), ("Periodic", "From")];

    [Fact]
    public async Task The_first_kind_chosen_after_a_refused_save_is_answered_with_diffs_and_no_page()
    {
        SocketFrames? frames = null;
        await using var session = await HookSession.OpenAsync<KindFormPage>(
            playwright, environment: "Development", journey: nameof(KindChosenAfterRefusedSaveTests), beforeLoad: page =>
            {
                frames = SocketFrames.Of(page);
                return Task.CompletedTask;
            });
        var page = session.Page;

        for (var i = 0; i < Choices.Length; i++)
        {
            var (kind, appears) = Choices[i];
            var reload = i > 0;
            await session.StepAsync($"{kind}, chosen first after a refused save, is answered with diffs and no page", async () =>
            {
                if (reload)
                {
                    await page.ReloadAsync();
                }

                await page.ClickAsync("#save");
                await Expect(page.Locator("#name-error")).ToBeVisibleAsync();
                frames!.Clear();

                await page.Locator("label", new() { HasTextString = kind }).First.ClickAsync();
                await Expect(page.GetByText(appears, new() { Exact = true })).ToBeVisibleAsync();
                await Task.Delay(TimerAndAFewFramesMs, TestContext.Current.CancellationToken);

                Assert.Empty(frames.FullPages);
                Assert.NotEmpty(frames.Replies());
            });
        }
    }
}

/// <summary>A unique index the store keeps, which holds for every name: it answers a moment after each commit.</summary>
internal sealed class FreeStore : IStoreRules
{
    internal static readonly FreeStore Instance = new();

    public async ValueTask<IReadOnlyList<FieldFailure>> Check(object model, string? field, CancellationToken cancellationToken)
    {
        await Task.Delay(20, cancellationToken);

        return [];
    }
}

/// <summary>A required name, a kind chosen as it is clicked, and the fields that kind asks for beneath it.</summary>
public sealed partial class KindFormPage : Component
{
    private readonly Refund _model = new();

    static KindFormPage() => RaskValidation.RegisterStoreRules(typeof(Refund), _ => FreeStore.Instance);

    protected override Component? HeadAssets => Markup.Title["kind-form"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
        Main[
            Form.Model(_model).OnSubmit(Save)[
                Ui.Field[Ui.FieldLabel["Name"], Ui.Input.Bind(() => _model.Name).Validate(name => string.IsNullOrWhiteSpace(name) ? [Rules.Required] : []), Ui.FieldError.Id("name-error")],
                Ui.Field[Ui.FieldLabel["Kind"], Ui.RadioGroup.Bind(() => _model.Kind)],
                Fields(),
                Ui.Button.Submit.Id("save")["Save"]
            ]
        ];

    private Component Fields() => _model.Kind == Kinds.Periodic
        ? Div.Key("days")[Ui.Field.Key("from")[Ui.FieldLabel["From"], Ui.Calendar.Bind(() => _model.From), Ui.FieldError]]
        : Div.Key("calendar")[
            Ui.Field.Key("year")[Ui.FieldLabel["Year"], Ui.Input.Bind(() => _model.Year), Ui.FieldError],
            _model.Kind == Kinds.Quarterly
                ? Ui.Field.Key("quarter")[Ui.FieldLabel["Quarter"], Ui.Input.Bind(() => _model.Quarter), Ui.FieldError]
                : null
        ];

    private static Task Save(Refund model) => Task.CompletedTask;

    public enum Kinds
    {
        Yearly,
        Quarterly,
        Periodic,
    }

    public sealed class Refund
    {
        public string? Name { get; set; }

        public Kinds? Kind { get; set; } = Kinds.Yearly;

        public int? Year { get; set; }

        public int? Quarter { get; set; }

        public DateOnly? From { get; set; }
    }
}
