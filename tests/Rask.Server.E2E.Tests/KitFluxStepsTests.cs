using System.Globalization;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     Four of Flux's steps in a real browser: an amount grouped as it is typed and read back as a number
///     (<c>.Money()</c>), the OTP form's message centred with no icon, a code that sends its form once it is whole
///     (<c>.Submit(Ui.OtpSubmit.Auto)</c>), and a listbox whose rows are checkboxes.
/// </summary>
/// <remarks>
///     One journey: every step on one load, each on a control of its own, then a load of its own for the code whose
///     replies are held, as the resend step before it has already sent that code. The page's socket is wrapped for the
///     whole journey (<see cref="HeldReplies" />, <see cref="SentFrames.Keep" />); neither holds anything until asked.
///     That the code's message carries no icon and its label is said to a screen reader only is the kit's markup,
///     proven in <c>UiOtpTests</c>.
/// </remarks>
public sealed class KitFluxStepsTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private static async Task ReadyAsync(HookSession session)
    {
        await session.HooksLoadedAsync();
        await session.Page.ClickAsync("#ready");
        await Expect(session.Page.Locator("#is-ready")).ToHaveTextAsync("ready");
    }

    [Fact]
    public async Task Amounts_codes_and_a_checkbox_listbox_take_what_a_reader_types_and_presses()
    {
        await using var session = await HookSession.OpenAsync<KitFluxStepsPage>(playwright, beforeLoad: async page =>
        {
            await HeldReplies.Install(page);
            await SentFrames.Keep(page);
        }, journey: nameof(KitFluxStepsTests));
        var page = session.Page;
        await ReadyAsync(session);

        await session.StepAsync("an amount is grouped as it is typed and the bound decimal receives the number", async () =>
        {
            await page.Locator("#amount").FillAsync("");
            await page.Locator("#amount").PressSequentiallyAsync("1234567");
            await Expect(page.Locator("#amount")).ToHaveValueAsync("1,234,567");
            await page.ClickAsync("#save");

            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=1234567|1234.56");
        });

        await session.StepAsync("an amount with marks of its own is shown and read back with them", async () =>
        {
            var shown = await page.Locator("#local").InputValueAsync();

            await page.Locator("#local").FillAsync("");
            await page.Locator("#local").PressSequentiallyAsync("98765,4");
            await Expect(page.Locator("#local")).ToHaveValueAsync("98 765,4");
            await page.ClickAsync("#save");

            Assert.Equal("1 234,56", shown);
            // The amount saved by the step before goes with it.
            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=1234567|98765.4");
        });

        await session.StepAsync("the code's message is centred under the cells", async () =>
        {
            await page.ClickAsync("#verify");

            var error = page.Locator("#otp [data-ui-error]");
            await Expect(error).ToBeVisibleAsync();
            await Expect(error).ToHaveCSSAsync("text-align", "center");
        });

        await session.StepAsync("a code typed and not yet written is emptied by a handler that empties the property", async () =>
        {
            var cells = page.Locator("#resend-otp input[data-ui-otp-input]");

            await cells.Nth(0).ClickAsync();
            await page.Keyboard.TypeAsync("4321");
            // The bound field, not the cell: the browser shows the last digit in its cell before the runtime has
            // written the code into the field that goes with the click, and a click in between sends "432".
            await Expect(page.Locator("#resend-otp input[type=hidden]")).ToHaveValueAsync("4321");
            await page.ClickAsync("#resend");

            await Expect(page.Locator("#resent")).ToHaveTextAsync("resent=4321");
            await Expect(cells.Nth(0)).ToHaveValueAsync(string.Empty);
            await Expect(cells.Nth(3)).ToHaveValueAsync(string.Empty);
        });

        await session.StepAsync("a code whose last cell is filled sends its form once", async () =>
        {
            var cells = page.Locator("#auto-otp input[data-ui-otp-input]");
            await cells.Nth(0).ClickAsync();
            await page.Keyboard.TypeAsync("12345");
            await Expect(page.Locator("#auto-otp input[type=hidden]")).ToHaveValueAsync("12345");
            // A round trip of its own: five cells sent nothing.
            await page.ClickAsync("#ready");
            await Expect(page.Locator("#sent")).ToHaveTextAsync("sent=0|");

            await cells.Nth(5).ClickAsync();
            await page.Keyboard.TypeAsync("6");
            await Expect(page.Locator("#sent")).ToHaveTextAsync("sent=1|123456");
            await page.ClickAsync("#ready");

            await Expect(page.Locator("#sent")).ToHaveTextAsync("sent=1|123456");
        });

        await session.StepAsync("two rows picked in a checkbox listbox tick both boxes", async () =>
        {
            await page.ClickAsync("#industries [data-ui-select-button]");
            await Expect(page.Locator("#industries [popover]")).ToBeVisibleAsync();
            await page.Locator("#industries [data-ui-option]").Filter(new() { HasText = "Photography" }).ClickAsync();
            await page.Locator("#industries [data-ui-option]").Filter(new() { HasText = "Legal services" }).ClickAsync();

            var ticked = page.Locator("#industries [data-ui-option][data-selected]");
            await Expect(ticked).ToHaveCountAsync(2);
            await Expect(ticked.Locator("svg")).ToHaveCountAsync(2);
            await Expect(ticked.Nth(0).Locator("svg")).ToBeVisibleAsync();
            await Expect(ticked.Nth(1).Locator("svg")).ToBeVisibleAsync();
            await Expect(page.Locator("#industries [data-ui-option]:not([data-selected]) svg").First).ToBeHiddenAsync();
        });

        await session.StepAsync("a code whose last digit left from a page three renders old reaches the click whole", async () =>
        {
            await page.GotoAsync(session.BaseUrl + "/");
            await ReadyAsync(session);
            await page.Locator("#resend-otp input[data-ui-otp-input]").Nth(0).ClickAsync();
            await HeldReplies.HoldAsync(page);

            // Each digit leaves in a frame of its own while the browser keeps the page it had: the server draws a
            // page per digit, so the last one is read from a page three renders older than the server's.
            foreach (var code in new[] { "4", "43", "432", "4321" })
            {
                await page.Keyboard.TypeAsync(code[^1..]);
                await SentFrames.UntilSentAsync(page, $"\"value\":\"{code}\"");
            }

            await page.ClickAsync("#resend");
            await HeldReplies.ReleaseAsync(page);

            await Expect(page.Locator("#resent")).ToHaveTextAsync("resent=4321");
        });
    }
}

/// <summary>The amounts, the code and the listbox, bound to the properties of one model.</summary>
public sealed partial class KitFluxStepsPage : Component
{
    private readonly Payment _payment = new();
    private readonly Verification _verification = new();
    private readonly AutoVerification _autoVerification = new();
    private int _sent;
    private string _sentCode = "";
    private string _saved = "";
    private bool _ready;
    private string _resent = "";

    /// <summary>The code the page itself holds, as a Livewire component's property: Flux's <c>wire:model="code"</c>.</summary>
    public string Code { get; set; } = "";

    protected override Component? HeadAssets => [Markup.Title["kit flux steps"], Markup.Style[Raw.Value(UiStylesheet.Css)]];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        Markup.Button.Id("ready").OnClick(() => _ready = true)["Ready"],
        P.Id("is-ready")[_ready ? "ready" : "waiting"],
        P.Id("saved")[$"saved={_saved}"],
        Form.Model(_payment).OnSubmit(Save)[
            Ui.Input.Bind(() => _payment.Amount).Label("Amount").Id("amount").Money(),
            Ui.Input.Bind(() => _payment.Local).Label("Local").Id("local").Money(decimals: ",", thousands: " "),
            Ui.Button.Submit.Id("save")["Save"]
        ],
        Div.Id("otp")[
            Form.Model(_verification)[
                Ui.Otp.Bind(() => _verification.Code).Length(6).Validate(static code => string.IsNullOrEmpty(code) ? [Rules.Required] : []).Label("OTP Code").LabelSrOnly().ErrorIcon(false).ErrorClass("text-center").Class("mx-auto"),
                Ui.Button.Submit.Id("verify")["Verify"]
            ]
        ],
        Div.Id("resend-otp")[
            Ui.Otp.Bind(() => Code).Length(6).Label("Resend code"),
            Markup.Button.Id("resend").OnClick(() => { _resent = Code; Code = ""; })["Resend"],
            P.Id("resent")[$"resent={_resent}"]
        ],
        Div.Id("auto-otp")[
            Form.Model(_autoVerification).OnSubmit(_ => { _sent++; _sentCode = _autoVerification.Code; })[
                Ui.Otp.Bind(() => _autoVerification.Code).Length(6).Submit(Ui.OtpSubmit.Auto)
            ],
            P.Id("sent")[string.Create(CultureInfo.InvariantCulture, $"sent={_sent}|{_sentCode}")]
        ],
        Div.Id("industries")[
            Ui.Select.Bind(() => _payment.Industries).Listbox.Checkbox.Multiple().Placeholder("Choose industries...")[
                Ui.SelectOption["Photography"], Ui.SelectOption["Design services"], Ui.SelectOption["Legal services"]
            ]
        ]
    ];

    private void Save(Payment payment) =>
        _saved = string.Create(CultureInfo.InvariantCulture, $"{payment.Amount}|{payment.Local}");

    private sealed class Payment
    {
        public decimal Amount { get; set; }

        public decimal Local { get; set; } = 1234.56m;

        public List<string> Industries { get; set; } = [];
    }

    private sealed class AutoVerification
    {
        public string Code { get; set; } = "";
    }

    private sealed class Verification
    {
        public string Code { get; set; } = "";
    }
}
