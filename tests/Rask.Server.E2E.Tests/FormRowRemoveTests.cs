using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Forms;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A form over a request that takes rows, in a real browser: two rows typed into and the first taken away, the
///     row that stays still shows what was typed into it, not what the removed one held.
/// </summary>
/// <remarks>
///     An app's own suite checked this of its form after the input left behind showed the removed row's text. The rows
///     are keyed by their place, as a form's rows are written, and by an identity of their own.
///     <para>
///         One journey: a step for each way of keying the rows, the second over the page reloaded with its rows keyed
///         by identity.
///     </para>
/// </remarks>
public sealed class FormRowRemoveTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    // By its place, as a form keys its rows, and by an identity of its own.
    private static readonly string[] Keyings = ["place", "identity"];

    [Fact]
    public async Task Removing_the_first_of_two_typed_rows_leaves_the_second_rows_text_in_the_input_that_stays()
    {
        FormRowRemovePage.Keyed = "place";
        await using var session = await HookSession.OpenAsync<FormRowRemovePage>(playwright, journey: nameof(FormRowRemoveTests));
        var page = session.Page;

        foreach (var keyed in Keyings)
        {
            await session.StepAsync($"rows keyed by {keyed}: the row that stays keeps its own text", async () =>
            {
                if (!string.Equals(keyed, FormRowRemovePage.Keyed, StringComparison.Ordinal))
                {
                    FormRowRemovePage.Keyed = keyed;
                    await page.ReloadAsync();
                }

                var plates = page.Locator("input.plate");
                await page.ClickAsync("#add-truck");
                await Expect(plates).ToHaveCountAsync(1);
                await page.ClickAsync("#add-truck");
                await Expect(plates).ToHaveCountAsync(2);
                await plates.Nth(0).FillAsync("AAA-111");
                await plates.Nth(1).FillAsync("BBB-222");
                await page.Keyboard.PressAsync("Tab");

                await page.Locator("[data-remove]").First.ClickAsync();

                await Expect(page.Locator("#said")).ToHaveTextAsync("BBB-222");
                await Expect(plates).ToHaveCountAsync(1);
                await Expect(plates.First).ToHaveValueAsync("BBB-222");
                Assert.Empty(session.PageErrors);
            });
        }
    }
}

/// <summary>A form over a request that holds a list of rows, each row a plate, added and removed in the form.</summary>
public sealed partial class FormRowRemovePage : Component
{
    private static volatile string _keyed = "place";

    /// <summary>"place" to key a row by its index, "identity" by an id of its own.</summary>
    public static string Keyed
    {
        get => _keyed;
        set => _keyed = value;
    }

    private readonly TrucksRequest _fleet = new();

    protected override Component? HeadAssets => Markup.Title["form rows"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Main[
        Form.Model(_fleet)[f => [
            P.Id("said")[string.Join(',', f.Trucks.Select(static t => t.Plate))],
            Ui.Table[
                Ui.TableHeader[Ui.TableRow[Ui.TableHead["Plate"], Ui.TableHead[""]]],
                Ui.TableBody[f.Trucks.Select((row, i) => Ui.TableRow.Key(Keyed == "place" ? i.ToString(System.Globalization.CultureInfo.InvariantCulture) : row.Id)[
                    Ui.TableCell[Ui.Field[Ui.Input.Bind(() => row.Plate).Id("plate-" + i).Class("plate")]],
                    Ui.TableCell[Ui.Button.Ghost.Sm.Data("remove", "").OnClick(() => f.Trucks.Remove(row))["Remove"]]
                ])]
            ],
            Ui.Button.Id("add-truck").OnClick(() => f.Trucks.Add(new()))["Add a truck"],
        ]]
    ];

    /// <summary>What an entry's generated request is to a form: one list of rows.</summary>
    public sealed class TrucksRequest : IUnsetMembers
    {
        bool IUnsetMembers.IsUnset(string member) => false;

        /// <summary>The rows.</summary>
        public List<TruckLine> Trucks { get; set; } = [];
    }

    /// <summary>One row.</summary>
    public sealed class TruckLine
    {
        /// <summary>The row's own identity, for a key that follows it.</summary>
        public string Id { get; set; } = Guid.NewGuid().ToString("N");

        /// <summary>The truck's plate.</summary>
        public string Plate { get; set; } = "";
    }
}
