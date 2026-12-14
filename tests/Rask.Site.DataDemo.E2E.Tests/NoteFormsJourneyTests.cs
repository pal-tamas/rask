using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;
using static Rask.Site.DataDemo.E2E.Tests.DemoJourney;

namespace Rask.Site.DataDemo.E2E.Tests;

/// <summary>
///     The data demo's forms over a note's operations: <c>Form.For(Note.Rename, id)</c>, <c>Form.For(Note.Update, id)</c>
///     and the editor dialog over the list, each saying what the domain refuses as it is typed.
/// </summary>
public sealed class NoteFormsJourneyTests(PlaywrightFixture playwright, DataDemoHost host)
    : IClassFixture<PlaywrightFixture>, IClassFixture<DataDemoHost>
{
    [Fact]
    public async Task A_note_is_renamed_given_a_checklist_edited_in_a_dialog_and_deleted_unless_its_rules_keep_it()
    {
        await using var journey = await StartAsync(playwright, host, nameof(NoteFormsJourneyTests));
        var page = journey.Page;
        var newest = page.Locator("#notes li .note-title").First;
        string[] items = [];

        await journey.StepAsync("the newest note is renamed through its operation, which refuses an empty title as it is left", async () =>
        {
            var title = page.Locator("#f-title");
            var seeded = await newest.InnerTextAsync();
            // Form.For(Note.Rename, id): the field is Rename's parameter, filled from the note it renames.
            await Expect(title).ToHaveValueAsync(seeded, new() { Timeout = 15_000 });

            // Emptied and left: the operation's dry run says what Rename's Refuse says, before any save is tried.
            await page.ClickAsync("#f-title");
            await page.Keyboard.PressAsync("ControlOrMeta+A");
            await page.Keyboard.PressAsync("Backspace");
            await page.Keyboard.PressAsync("Tab");
            await Expect(page.Locator("#f-title-error")).ToContainTextAsync("A note needs a title.", new() { Timeout = 15_000 });

            // Filled and submitted: saved through Note.Rename(id, version, title), and the list follows.
            await page.ClickAsync("#f-title");
            await page.Keyboard.TypeAsync("Renamed through its operation");
            await page.ClickAsync("#rename-note");
            await Expect(newest).ToHaveTextAsync("Renamed through its operation", Text);
        });

        await journey.StepAsync("the newest note's checklist takes rows added with the mouse and keeps them across a reload", async () =>
        {
            // Read fresh, so the checklist form holds the version the rename wrote.
            await KeepAndReloadAsync(page);
            await Expect(newest).ToHaveTextAsync("Renamed through its operation", new() { Timeout = 60_000 });
            await Expect(page.Locator("#add-item")).ToBeVisibleAsync(new() { Timeout = 15_000 });

            // Form.For(Note.Update, id): rows added with the mouse, typed into, saved through the generated Note.Update(id, version, …, items).
            await page.ClickAsync("#add-item");
            await page.ClickAsync("#item-0");
            await page.Keyboard.TypeAsync("Milk");
            await page.ClickAsync("#add-item");
            await page.ClickAsync("#item-1");
            await page.Keyboard.TypeAsync("Bread");
            await page.ClickAsync("#save-checklist");

            // The note's children now, read back as a row each after the database was kept and restored. The store
            // does not promise the order it loads children in, so they are read as a set.
            await KeepAndReloadAsync(page);
            await Expect(page.Locator("#item-1")).ToHaveCountAsync(1, Boot);
            items = [await page.InputValueAsync("#item-0"), await page.InputValueAsync("#item-1")];
            Assert.Equal(["Bread", "Milk"], items.Order(StringComparer.Ordinal));
        });

        await journey.StepAsync("a blank checklist row is refused under itself alone, and a removed row is gone after the save", async () =>
        {
            await page.ClickAsync("#item-1");
            await page.Keyboard.PressAsync("ControlOrMeta+A");
            await page.Keyboard.PressAsync("Backspace");
            await page.Keyboard.PressAsync("Tab");
            await page.ClickAsync("#save-checklist");
            await Expect(page.Locator("#item-1-error")).ToContainTextAsync("An item says something.", new() { Timeout = 15_000 });
            await Expect(page.Locator("#item-0-error")).ToBeHiddenAsync();

            await page.ClickAsync("#remove-item-1");
            await Expect(page.Locator("#item-1")).ToHaveCountAsync(0, Count);
            await page.ClickAsync("#save-checklist");
            await KeepAndReloadAsync(page);
            await Expect(page.Locator("#item-0")).ToHaveValueAsync(items[0], new() { Timeout = 60_000 });
            await Expect(page.Locator("#item-1")).ToHaveCountAsync(0, Count);
        });

        await journey.StepAsync("the welcome note's editor opens over the list and its Delete says why it stays", async () =>
        {
            var welcome = page.Locator("#notes li", new() { HasText = "Welcome to Rask" });
            await welcome.Locator(".note-edit").ClickAsync();
            await Expect(page.Locator("dialog h2")).ToHaveTextAsync("Edit note", Text);
            await page.ClickAsync("#editor-delete");
            await Expect(page.Locator("#editor-delete-refused")).ToHaveTextAsync("The welcome note stays.", Text);
            await page.Keyboard.PressAsync("Escape");
        });

        await journey.StepAsync("another note is renamed in the editor, which closes over the list that follows and says so", async () =>
        {
            var offline = page.Locator("#notes li", new() { HasText = "Offline first" });
            await offline.Locator(".note-edit").ClickAsync();
            await page.Locator("dialog[open] input").First.ClickAsync();
            await page.Keyboard.PressAsync("ControlOrMeta+A");
            await page.Keyboard.TypeAsync("Offline, always");
            await page.ClickAsync("#save-note");
            await Expect(page.Locator("#notes li .note-title", new() { HasText = "Offline, always" })).ToHaveCountAsync(1, Count);
            await Expect(page.GetByText("Note saved.")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        });

        await journey.StepAsync("a note deleted from its editor is asked about first under its name, then gone from the list, and said so", async () =>
        {
            await page.Locator("#notes li", new() { HasText = "Offline, always" }).Locator(".note-edit").ClickAsync();
            await page.ClickAsync("#editor-delete");
            await Expect(page.Locator("dialog[open] [data-rask-confirm-dialog=heading]")).ToHaveTextAsync("Delete note", Text);
            await page.GetByRole(AriaRole.Button, new() { Name = "Yes" }).ClickAsync();
            await Expect(page.Locator("#notes li")).ToHaveCountAsync(2, Count);
            await Expect(page.GetByText("Note deleted.")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        });
    }
}
