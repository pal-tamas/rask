using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A password the reader typed stays in their browser: the server hears it with the next action and never
///     sends it back, though it changes the model, and a clear still empties the field.
/// </summary>
/// <remarks>
///     One journey: the field keeps what was typed through a change the server made, then a clear empties it. That
///     neither the typed nor the chosen password is in any frame the server sends is <c>PasswordNeverEchoedTests</c>'
///     in Rask.Server.Tests, over both transports.
/// </remarks>
public sealed class PasswordNeverEchoedTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Typed = "typed-secret-1";
    private const string Chosen = "server-chosen-2";

    [Fact]
    public async Task A_password_the_server_changes_leaves_what_was_typed_and_one_it_clears_empties_the_field()
    {
        await using var session = await HookSession.OpenAsync<PasswordPage>(playwright, journey: nameof(PasswordNeverEchoedTests));
        var page = session.Page;

        await session.StepAsync("a password the server changes leaves the field holding what was typed", async () =>
        {
            await page.ClickAsync("#ready");
            await Expect(page.Locator("#is-ready")).ToHaveTextAsync("ready");

            await page.Locator("#pw").PressSequentiallyAsync(Typed);
            await page.ClickAsync("#set");
            await Expect(page.Locator("#len")).ToHaveTextAsync($"len={Chosen.Length}");

            Assert.Equal(Typed, await page.Locator("#pw").InputValueAsync());
        });
        await session.StepAsync("a password the server clears empties the field", async () =>
        {
            await page.ClickAsync("#clear");

            await Expect(page.Locator("#pw")).ToHaveValueAsync("");
        });
    }
}

public sealed partial class PasswordPage : Component
{
    private readonly Model _m = new();
    private bool _ready;

    protected override Component? HeadAssets => Markup.Title["password"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("is-ready")[_ready ? "ready" : "loading"],
        P.Id("len")[$"len={_m.Password.Length}"],
        Button.Id("ready").OnClick(() => _ready = true)["ready"],
        Button.Id("set").OnClick(() => _m.Password = "server-chosen-2")["set"],
        Button.Id("clear").OnClick(() => _m.Password = "")["clear"],
        Form.Model(_m)[Input.Bind(() => _m.Password).Type(InputType.Password).Id("pw")]
    ];

    private sealed class Model
    {
        public string Password { get; set; } = "";
    }
}
