using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     An edit form in a real browser: a number the browser accepts and the bound member cannot hold must not be
///     "saved" as the value the row already had. The field says so, keeps what was typed, the save does not run, a
///     correction saves.
/// </summary>
/// <remarks>
///     One journey, over the whole number. The decimal's text past its range is the same browser path, and what the
///     server makes of each over the socket is <c>UnreadValueSubmitTests</c>' (Rask.Server.Tests).
/// </remarks>
public sealed class EditFormUnreadValueTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task A_number_too_large_for_the_stored_field_is_refused_and_the_old_value_is_not_saved_in_its_place()
    {
        await using var session = await HookSession.OpenAsync<StoredYardPage>(playwright, journey: nameof(EditFormUnreadValueTests));
        var page = session.Page;

        await session.StepAsync("a number too large for the stored field is refused, kept in the field, and not saved", async () =>
        {
            await page.FillAsync("#weight", "99999999999");
            await page.ClickAsync("#save");

            await Expect(page.Locator("#weight-error")).ToHaveTextAsync("The number is out of range.");
            await Expect(page.Locator("#weight")).ToHaveValueAsync("99999999999");
            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=");
        });
        await session.StepAsync("a correction the field can hold saves it and takes the sentence away", async () =>
        {
            await page.FillAsync("#weight", "70");
            await page.ClickAsync("#save");

            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=70|27.5");
            await Expect(page.Locator("#weight-error")).ToBeHiddenAsync();
        });
    }
}

/// <summary>An edit form over a stored yard: both fields already hold a value.</summary>
public sealed partial class StoredYardPage : Component
{
    private readonly Yard _yard = new();
    private string _saved = "";

    protected override Component? HeadAssets => Markup.Title["edit yard"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("saved")[$"saved={_saved}"],
        Form.Model(_yard).OnSubmit(Save)[
            Ui.Field[Ui.FieldLabel["Weight"], Ui.Input.Bind(() => _yard.Weight).Id("weight")],
            Ui.Field[Ui.FieldLabel["Share"], Ui.Input.Bind(() => _yard.Share).Id("share")],
            Ui.Button.Submit.Id("save")["Save"]
        ]
    ];

    private void Save(Yard yard) => _saved = FormattableString.Invariant($"{yard.Weight}|{yard.Share}");

    private sealed class Yard
    {
        public int Weight { get; set; } = 6500;

        public decimal? Share { get; set; } = 27.5m;
    }
}
