using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A field whose event was sent says <c>data-loading</c> until that event's answer — Livewire puts it on any element
///     that triggered a request, a <c>wire:model.live</c> input included — and nothing else about it changes.
/// </summary>
/// <remarks>
///     One journey over one page: a live field marked and cleared, a field that waits, a field that opts out, and a
///     second value sent before the first was answered. The handler waits long enough to be looked at. The
///     WebAssembly host marks from the same module with its dispatch promise: <c>FieldBusyMarkWasmTests</c> in
///     <c>Rask.Site.E2E.Tests</c>.
/// </remarks>
public sealed class FieldBusyMarkTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private static TaskCompletionSource Unanswered() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static readonly Regex Any = new(".*", RegexOptions.None, TimeSpan.FromSeconds(1));

    [Fact]
    public async Task A_field_is_marked_while_the_value_it_sent_is_being_answered_and_only_then()
    {
        FieldBusyPage.Answered = Unanswered();
        await using var session = await HookSession.OpenAsync<FieldBusyPage>(playwright, journey: nameof(FieldBusyMarkTests));
        var page = session.Page;

        await session.StepAsync("a live field is marked while its value is being answered and clear after it", async () =>
        {
            await page.FillAsync("#live", "ada");

            await Expect(page.Locator("#live")).ToHaveAttributeAsync("data-loading", "");
            await Expect(page.Locator("#live")).Not.ToHaveAttributeAsync("aria-busy", Any);
            FieldBusyPage.Answered.SetResult();
            await Expect(page.Locator("#heard")).ToHaveTextAsync("heard=ada", new() { Timeout = 10_000 });
            await Expect(page.Locator("#live")).Not.ToHaveAttributeAsync("data-loading", Any);
        });
        await session.StepAsync("a field that waits for the next action is not marked by typing", async () =>
        {
            await page.FillAsync("#waits", "ada");
            await page.WaitForTimeoutAsync(500);

            Assert.Null(await page.Locator("#waits").GetAttributeAsync("data-loading"));
        });
        await session.StepAsync("a field that opts out is not marked", async () =>
        {
            // Another value than the live field's, so the answer waited for is this field's own.
            await page.FillAsync("#quiet", "bea");
            await Expect(page.Locator("#heard")).ToHaveTextAsync("heard=bea", new() { Timeout = 10_000 });

            Assert.Null(await page.Locator("#quiet").GetAttributeAsync("data-loading"));
        });
        await session.StepAsync("a second value sent before the first is answered keeps the mark until the last", async () =>
        {
            FieldBusyPage.Answered = Unanswered();
            await page.FillAsync("#live", "a");
            await Expect(page.Locator("#live")).ToHaveAttributeAsync("data-loading", "");
            await page.FillAsync("#live", "ab");
            await Expect(page.Locator("#live")).ToHaveAttributeAsync("data-loading", "");
            FieldBusyPage.Answered.SetResult();

            await Expect(page.Locator("#heard")).ToHaveTextAsync("heard=ab", new() { Timeout = 15_000 });
            await Expect(page.Locator("#live")).Not.ToHaveAttributeAsync("data-loading", Any);
        });
    }
}

internal sealed class FieldBusyModel
{
    public string Live { get; set; } = "";

    public string Waits { get; set; } = "";

    public string Quiet { get; set; } = "";
}

/// <summary>A live field with a slow handler, a field that waits for the next action, and a live one that opts out.</summary>
public sealed partial class FieldBusyPage : Component
{
    private readonly FieldBusyModel _model = new();

    /// <summary>What the live field's answer waits for: the test says when, no clock.</summary>
    internal static TaskCompletionSource Answered { get; set; } = new();

    private string _heard = "";

    protected override Component? HeadAssets => Markup.Title["field busy"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("heard")[$"heard={_heard}"],
        Input.Bind(() => _model.Live).Live().AfterBind(async v => { await Answered.Task; _heard = v; }).Id("live"),
        Input.Bind(() => _model.Waits).Id("waits"),
        Input.Bind(() => _model.Quiet).Live().Data("rask-loading", "off").AfterBind(async v => { await Task.Delay(900); _heard = v; }).Id("quiet")
    ];
}
