using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     A list whose rows change while <c>.Confirm("…")</c> asks about one of them, every row asking the same words. The
///     yes acts on the row the question was asked about, as it was then, or the reader is told once and nothing runs —
///     never on the row that took its place.
/// </summary>
/// <remarks>
///     Only a browser has the dialog that stays open over a page drawn anew. Which handler a press asked about reaches is
///     <c>AskedPressTests</c>' in <c>Rask.Core.Tests</c>.
/// </remarks>
public sealed class ConfirmOnAChangingListTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Dialog = "#ui-confirm";
    private const string Yes = Dialog + " [data-rask-confirm-dialog=go]";
    private const string Toast = "[data-ui-toast] [data-ui-toast-dialog]";
    private const string Changed = "This changed meanwhile.";

    [Fact]
    public async Task A_yes_acts_on_the_row_the_question_was_asked_about_or_says_that_it_changed()
    {
        await using var session = await HookSession.OpenAsync<ConfirmChangingListPage>(
            playwright, journey: nameof(ConfirmOnAChangingListTests));
        var page = session.Page;

        await session.StepAsync("the row saved again while asked: the yes is about the row as it was asked about", async () =>
        {
            await AskAsync(session, "keyed");
            await ChangeAsync(session, "saved");
            await page.ClickAsync(Yes);

            await Expect(page.Locator("#deleted")).ToHaveTextAsync("deleted: Ada@1");
        });

        foreach (var list in new[] { "plain", "keyed", "lone" })
        {
            await session.StepAsync($"the {list} list's row gone while asked: nothing is deleted and the reader is told once", async () =>
            {
                await AskAsync(session, list);
                await ChangeAsync(session, "gone");
                await page.ClickAsync(Yes);

                await Expect(page.Locator(Toast)).ToContainTextAsync(Changed);
                await Expect(page.Locator(Toast)).ToHaveCountAsync(1);
                await Expect(page.Locator("#deleted")).ToHaveTextAsync("deleted:");
            });
        }

        await session.StepAsync("nothing of the row changed: the yes deletes it", async () =>
        {
            await AskAsync(session, "plain");
            await ChangeAsync(session, "read");
            await page.ClickAsync(Yes);

            await Expect(page.Locator("#deleted")).ToHaveTextAsync("deleted: Ada@1");
        });
    }

    // A fresh list, and the question about its first row open.
    private static async Task AskAsync(HookSession session, string list)
    {
        var page = session.Page;
        await page.GotoAsync(session.BaseUrl + "/");
        await session.HooksLoadedAsync();
        await Expect(page.Locator("#beats")).ToHaveTextAsync("beats=0");
        await page.Locator($"#{list} button").First.ClickAsync();
        await Expect(page.Locator(Dialog)).ToBeVisibleAsync();
    }

    // What somebody else did meanwhile, drawn before the reader answers.
    private static async Task ChangeAsync(HookSession session, string change)
    {
        ConfirmListPulse.Beat(change);
        await Expect(session.Page.Locator("#beats")).ToHaveTextAsync("beats=1");
    }
}

/// <summary>A change a test makes to the open list from outside it. Only <see cref="ConfirmOnAChangingListTests" /> uses it.</summary>
public static class ConfirmListPulse
{
    public static event EventHandler<string>? Beats;

    public static void Beat(string change) => Beats?.Invoke(null, change);
}

/// <summary>A row as a list reads it: a new object with every read.</summary>
public sealed record ConfirmPerson(int Id, string Name, int Version);

/// <summary>The same rows as a plain list, a keyed one, and one keyed row alone, each delete asking the same words.</summary>
public sealed partial class ConfirmChangingListPage : Component
{
    private List<ConfirmPerson> _people = [new(1, "Ada", 1), new(2, "Grace", 1)];
    private readonly List<string> _deleted = [];
    private int _beats;

    protected override Component? HeadAssets => Markup.Title["confirm on a changing list"];

    protected override string? HtmlLang => "en";

    protected override Task OnMount()
    {
        ConfirmListPulse.Beats += Beat;
        return Task.CompletedTask;
    }

    protected override Task OnUnmount()
    {
        ConfirmListPulse.Beats -= Beat;
        return Task.CompletedTask;
    }

    protected override Component? Render() => Div[
        P.Id("beats")[$"beats={_beats}"],
        P.Id("deleted")["deleted:" + string.Concat(_deleted.Select(name => " " + name))],
#pragma warning disable RASK022 // a list whose rows only their place tells apart is the case under test
        Ul.Id("plain")[_people.Select(person => Li[person.Name, Delete(person)])],
#pragma warning restore RASK022
        Ul.Id("keyed")[_people.Select(person => Li.Key(person.Id)[person.Name, Delete(person)])],
        Ul.Id("lone")[_people.Take(1).Select(person => Li.Key(person.Id)[person.Name, Delete(person)])],
        Ui.Confirm,
        Ui.Toast
    ];

    private Component Delete(ConfirmPerson person) =>
        Button.OnClick(() => _deleted.Add($"{person.Name}@{person.Version}")).Confirm("Are you sure?")["Delete"];

    private void Beat(object? sender, string change)
    {
        _beats++;
        _people = change switch
        {
            "gone" => [.. _people.Skip(1)],
            "saved" => [.. _people.Select(person => person with { Version = person.Version + 1 })],
            _ => [.. _people.Select(person => person with { })],
        };
        StateHasChanged();
    }
}
