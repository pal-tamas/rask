using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Forms;
using Rask.Data;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Testing;
using Rask.Values;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     Text a reader typed that a field does not take, in a real browser: it stays on the screen, with its message under the
///     field, until it is taken or the reader changes it — whichever form the field is in, whatever it holds, and however the
///     reader went on: out of the field, with Enter, with a press.
/// </summary>
/// <remarks>
///     Only a browser shows it: what a page test reads is what the server renders, and what the reader has on the screen is
///     what the browser makes of that and of what was typed.
/// </remarks>
[Collection(OneDatabaseCollection.Name)]
public sealed class RefusedTextTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>, IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"rask-e2e-barges-{Guid.NewGuid():N}.db");
    private readonly ServiceProvider _data = new ServiceCollection().AddRaskData().BuildServiceProvider();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>The forms a field may be in.</summary>
    public static TheoryData<string> Forms => ["query", "new", "own"];

    /// <summary>A field, a text it does not take, one it does, and what the reader is told of the first.</summary>
    private static readonly (string Field, string Refused, string Taken, string? Said)[] Typed =
    [
        ("litres", "1.12345678901", "1.5", "Enter at most 9 decimal places."),
        ("litres", "-3", "2.5", "Enter 0 or more."),
        ("litres-kit", "-3", "2.5", "Enter 0 or more."), // it takes no tenth decimal at all: AmountTests (Rask.Ui.Tests)
        ("litres-text", "twelve", "12.5", "Enter a number."),
        ("crew", "1.5", "4", "Enter a whole number."),
        ("crew", "400", "5", "Enter 99 or less."),
        ("crew", "99999999999999", "6", "The number is out of range."),
        ("code", "ab", "QRS", "Enter 3 capital letters."),
        ("fee", "12.345", "12.34", "Enter at most 2 decimal places."),
        ("tax", "12345678", "12345676-2-41", null),
        ("note", "a note that is too long", "a note", "Enter at most 12 characters."), // whole, not cut at the twelfth
        ("remark", "a remark that is too long", "a remark", "Enter at most 12 characters."),
    ];

    // How a reader goes on from the field. Every way for the first text, and out of the field or with a press for the rest.
    private static readonly string[] Ways = ["tab", "enter", "press", "twice", "nothing", "filled"];

    public async ValueTask InitializeAsync()
    {
        await using var db = Open();
        await db.Database.EnsureCreatedAsync(Token);
        Db.Configure(Open);
    }

    public async ValueTask DisposeAsync()
    {
        Db.Reset();
        await _data.DisposeAsync();
        SqliteConnection.ClearAllPools();
        File.Delete(_file);
    }

    [Theory]
    [MemberData(nameof(Forms))]
    public async Task Text_a_field_does_not_take_stays_with_its_message_until_it_is_corrected(string form)
    {
        var barge = Barge.Moored();
        await barge.Save(cancellationToken: Token);
        await using var session = await HookSession.OpenAsync<RefusedTextPage>(
            playwright, services: services => services.AddSingleton(new RefusedTextShown(barge.Id, form)), journey: nameof(RefusedTextTests) + "-" + form);
        var page = session.Page;
        var wrong = new List<string>();

        foreach (var (id, refused, taken, said) in Typed)
        {
            foreach (var how in id is "litres" && refused is "1.12345678901" ? Ways : ["tab", "press"])
            {
                await session.StepAsync($"{form}: \"{refused}\" typed into {id}, then {how}", async () =>
                {
                    await page.GotoAsync(session.BaseUrl + "/");
                    await page.ClickAsync("#ready");
                    await Expect(page.Locator("#is-ready")).ToHaveTextAsync("ready");
                    var field = page.Locator("#" + id);
                    await Expect(field).ToBeVisibleAsync();

                    if (how is "filled")
                    {
                        await field.FillAsync(refused);
                    }
                    else
                    {
                        await TypeAsync(page, field, refused);
                    }

                    await GoOnAsync(page, how is "twice" ? "press" : how);
                    if (how is "twice")
                    {
                        await SettledAsync(page);
                        await GoOnAsync(page, "press");
                    }

                    await SettledAsync(page);
                    var shown = await field.InputValueAsync();
                    var message = (await page.Locator("#" + id + "-error").AllInnerTextsAsync()).FirstOrDefault()?.Trim() ?? "none";
                    var invalid = await field.GetAttributeAsync("aria-invalid");
                    var saves = await page.InnerTextAsync("#saves");
                    if (shown != refused || (said is null ? message is "none" or "" : message != said) || invalid != "true" || saves != "0")
                    {
                        wrong.Add($"{form} {id} \"{refused}\" {how}: shows \"{shown}\", says \"{message}\", aria-invalid={invalid}, saves={saves}, heard={await field.GetAttributeAsync("data-rask-heard")}, value={await field.GetAttributeAsync("value")}, type={await field.GetAttributeAsync("type")}");
                    }

                    await TypeAsync(page, field, taken);
                    await GoOnAsync(page, "press");
                    await SettledAsync(page);
                    var after = (Shown: await field.InputValueAsync(), Saves: await page.InnerTextAsync("#saves"));
                    // A tax number is kept as its value object writes it, not as it was typed.
                    if (after.Saves != "1" || (id is not "tax" && after.Shown != taken))
                    {
                        wrong.Add($"{form} {id} corrected to \"{taken}\" after {how}: shows \"{after.Shown}\", saves={after.Saves}, says {string.Join('|', await page.Locator("[data-slot=field-error]").AllInnerTextsAsync())}");
                    }
                });
            }
        }

        // A step of its own: only a step that fails keeps the journey's trace.
        await session.StepAsync($"{form}: every text was kept, told of and corrected", () =>
        {
            Assert.True(wrong.Count == 0, string.Join('\n', wrong));
            return Task.CompletedTask;
        });
    }

    // A date and a time are typed a part at a time, and the browser hands over nothing until every part is there.
    [Theory]
    [MemberData(nameof(Forms))]
    public async Task Half_a_date_and_half_a_time_stay_with_their_message_until_they_are_whole(string form)
    {
        var barge = Barge.Moored();
        await barge.Save(cancellationToken: Token);
        await using var session = await HookSession.OpenAsync<RefusedTextPage>(
            playwright, services: services => services.AddSingleton(new RefusedTextShown(barge.Id, form)), journey: nameof(RefusedTextTests) + "-half-" + form);
        var page = session.Page;
        var fourthOfMarch = await FourthOfMarchAsync(page);

        foreach (var (id, half, whole, value, said) in new[]
                 {
                     ("sailed", "12", fourthOfMarch, "2026-03-04", "Enter a valid date."),
                     ("at", "09", "0930AM", "09:30", "Enter a valid time."),
                 })
        {
            // A field of the page's own model waits for an action, and half a date says nothing of itself to one: the press on
            // Save, which the browser would refuse, is what asks it.
            foreach (var how in form is "own" ? ["press"] : new[] { "tab", "press", "nothing" })
            {
                await session.StepAsync($"{form}: half of {id} typed, then {how}, then the whole", async () =>
                {
                    // Nothing stored of either: a part typed over a whole date is another whole date.
                    await Barge.Load(barge.Id, new() { Litres = 100m, Spare = 100m, Hold = 100m, Fee = 10m, Crew = 3, Code = "ABC", Tax = null, Sailed = null, At = null, Note = null, Remark = null }, Token);
                    await page.GotoAsync(session.BaseUrl + "/");
                    await page.ClickAsync("#ready");
                    await Expect(page.Locator("#is-ready")).ToHaveTextAsync("ready");
                    var field = page.Locator("#" + id);
                    await Expect(field).ToHaveValueAsync("");

                    await field.FocusAsync();
                    await page.Keyboard.TypeAsync(half);
                    await GoOnAsync(page, how is "tab" ? "blur" : how);
                    await Expect(page.Locator("#" + id + "-error")).ToHaveTextAsync(said);
                    await SettledAsync(page);
                    Assert.True(await field.EvaluateAsync<bool>("field => field.validity.badInput"), "what was typed is gone");
                    await Expect(page.Locator("#saves")).ToHaveTextAsync("0");

                    await page.EvaluateAsync("() => document.activeElement.blur()");
                    await field.FocusAsync();
                    await page.Keyboard.TypeAsync(whole);
                    await GoOnAsync(page, "press");
                    await Expect(page.Locator("#saves")).ToHaveTextAsync("1");
                    await Expect(field).ToHaveValueAsync(value);
                });
            }
        }
    }

    // A browser orders the parts of a date as its machine writes one, whatever language it is told to speak.
    private static async Task<string> FourthOfMarchAsync(IPage page)
    {
        await page.EvaluateAsync("() => document.body.insertAdjacentHTML('beforeend', '<input id=order type=date>')");
        await page.Locator("#order").FocusAsync();
        await page.Keyboard.TypeAsync("01022003");
        var typed = await page.Locator("#order").InputValueAsync();
        await page.EvaluateAsync("() => document.getElementById('order').remove()");
        return typed switch
        {
            "2003-01-02" => "03042026",
            "2003-02-01" => "04032026",
            _ => "0020260304", // a year takes six digits
        };
    }

    private static async Task TypeAsync(IPage page, ILocator field, string text)
    {
        await field.ClickAsync();
        await page.Keyboard.PressAsync("ControlOrMeta+A");
        await page.Keyboard.TypeAsync(text);
    }

    private static Task GoOnAsync(IPage page, string how) => how switch
    {
        "tab" => page.Keyboard.PressAsync("Tab"),
        "enter" => page.Keyboard.PressAsync("Enter"),
        "filled" => page.Keyboard.PressAsync("Tab"),
        "nothing" => page.ClickAsync("#is-ready"),
        "blur" => page.EvaluateAsync("() => document.activeElement.blur()"),
        _ => page.ClickAsync("#save"),
    };

    // The page has answered what was sent: a press counted by the server after it, which is also the action a field of the
    // page's own model waits for. The submit of a form whose field the browser calls invalid is raised a task after the
    // press, and the page is busy until then (rask-input.ts), so it is waited for first.
    private static async Task SettledAsync(IPage page)
    {
        await page.WaitForRask();
        var before = await page.InnerTextAsync("#asked");
        await page.EvaluateAsync("() => document.getElementById('ask').click()");
        await Expect(page.Locator("#asked")).Not.ToHaveTextAsync(before);
    }

    private BargeDbContext Open() =>
        new(new DbContextOptionsBuilder<BargeDbContext>().UseSqlite($"Data Source={_file}")
            .AddInterceptors(_data.GetServices<ISaveChangesInterceptor>()).Options);
}

/// <summary>Litres of a load: nine places, never below nothing.</summary>
public sealed partial record BargeLitres(decimal Value) : Number(Value, Min: 0, Scale: 9);

/// <summary>What a load is charged: two places.</summary>
public sealed partial record BargeFee(decimal Value) : Number(Value, Scale: 2);

/// <summary>Whose it is, for the tax office.</summary>
public sealed partial record BargeTax(string Value) : TaxNumber(Value, Region: "HU");

/// <summary>How many sail it.</summary>
public sealed partial record BargeCrew(int Value) : Integer(Value, Min: 1, Max: 99);

/// <summary>What there is to say of a barge.</summary>
public sealed partial record BargeNote(string Value) : Text(Value, MaxLength: 12);

/// <summary>A barge's code.</summary>
public sealed partial record BargeCode(string Value) : Text(Value, MaxLength: 3)
{
    /// <inheritdoc />
    protected override IEnumerable<Problem> Rules()
    {
        if (Value.Length != 3 || !Value.All(char.IsAsciiLetterUpper))
        {
            yield return Problem.Whole("Enter 3 capital letters.");
        }
    }
}

/// <summary>A barge with a field of every kind, each held as its plain value.</summary>
public sealed partial class Barge : Aggregate<int>
{
    private Barge() { } // EF materialization

    /// <summary>What it carries.</summary>
    public decimal? Litres { get; private set; }

    /// <summary>What it carries besides.</summary>
    public decimal? Spare { get; private set; }

    /// <summary>What it carries in the hold.</summary>
    public decimal? Hold { get; private set; }

    /// <summary>What it is charged.</summary>
    public decimal? Fee { get; private set; }

    /// <summary>Who sails it.</summary>
    public int Crew { get; private set; }

    /// <summary>Its code.</summary>
    public string Code { get; private set; } = "";

    /// <summary>Its owner's tax number.</summary>
    public string? Tax { get; private set; }

    /// <summary>The day it sailed.</summary>
    public DateOnly? Sailed { get; private set; }

    /// <summary>The time it did.</summary>
    public TimeOnly? At { get; private set; }

    /// <summary>A word on it.</summary>
    public string? Note { get; private set; }

    /// <summary>Another, in a larger box.</summary>
    public string? Remark { get; private set; }

    /// <summary>A new one.</summary>
    /// <returns>The barge.</returns>
    public static Task<Barge> Launch(BargeLitres? litres, BargeLitres? spare, BargeLitres? hold, BargeFee? fee, BargeCrew crew, BargeCode code,
        BargeTax? tax, DateOnly? sailed, TimeOnly? at, BargeNote? note, BargeNote? remark) =>
        Create<Barge>(() =>
        {
            var barge = new Barge();
            barge.Load(litres, spare, hold, fee, crew, code, tax, sailed, at, note, remark);
            return barge;
        });

    /// <summary>Loads it anew.</summary>
    public void Load(BargeLitres? litres, BargeLitres? spare, BargeLitres? hold, BargeFee? fee, BargeCrew crew, BargeCode code,
        BargeTax? tax, DateOnly? sailed, TimeOnly? at, BargeNote? note, BargeNote? remark) =>
        (Litres, Spare, Hold, Fee, Crew, Code, Tax, Sailed, At, Note, Remark) =
        (litres?.Value, spare?.Value, hold?.Value, fee?.Value, crew.Value, code.Value, tax?.Value, sailed, at, note?.Value, remark?.Value);

    internal static Barge Moored() => new() { Litres = 100m, Spare = 100m, Hold = 100m, Fee = 10m, Crew = 3, Code = "ABC" };
}

/// <summary>The barges' database.</summary>
public sealed class BargeDbContext(DbContextOptions<BargeDbContext> options) : DbContext(options)
{
    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Barge>();
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>Which barge the page shows, in which form.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Form">The form.</param>
public sealed record RefusedTextShown(int Id, string Form);

/// <summary>The barge's fields in the form asked for.</summary>
public sealed partial class RefusedTextPage(RefusedTextShown shown) : Component
{
    private readonly Barge.LaunchRequest _new = new() { Litres = 100m, Spare = 100m, Hold = 100m, Fee = 10m, Crew = 3, Code = "ABC" };
    private readonly OwnBarge _own = new();
    private bool _ready;
    private int _saves;
    private int _asked;

    private Query<Barge.LoadRequest> Model => Query(() => Barge.LoadRequest.Of(shown.Id));

    protected override Component? HeadAssets => Markup.Title["refused text"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Div[
        P.Id("is-ready")[_ready ? "ready" : "loading"],
        Button.Id("ready").OnClick(() => _ready = true)["ready"],
        P.Id("saves")[_saves.ToString(CultureInfo.InvariantCulture)],
        P.Id("asked")[_asked.ToString(CultureInfo.InvariantCulture)],
        Button.Id("ask").OnClick(() => _asked++)["ask"],
        Asked()
    ];

    private Component Asked() => shown.Form switch
    {
        "query" => Form.Model(Model).OnSubmit(async r =>
        {
            await Barge.Load(shown.Id, r);
            _saves++;
        })[r => [Fields(() => r.Litres, () => r.Spare, () => r.Hold, () => r.Fee, () => r.Crew, () => r.Code, () => r.Tax, () => r.Sailed, () => r.At, () => r.Note, () => r.Remark)]],
        "new" => Form.Model(_new).OnSubmit(async r =>
        {
            await Barge.Launch(r);
            _saves++;
        })[r => [Fields(() => r.Litres, () => r.Spare, () => r.Hold, () => r.Fee, () => r.Crew, () => r.Code, () => r.Tax, () => r.Sailed, () => r.At, () => r.Note, () => r.Remark)]],
        _ => Form.Model(_own).OnSubmit(_ =>
        {
            _saves++;
            return Task.CompletedTask;
        })[m => [Fields(() => m.Litres, () => m.Spare, () => m.Hold, () => m.Fee, () => m.Crew, () => m.Code, () => m.Tax, () => m.Sailed, () => m.At, () => m.Note, () => m.Remark)]],
    };

    private static Component Fields<TLitres, TFee, TCrew, TCode, TTax, TNote>(
        System.Linq.Expressions.Expression<Func<TLitres>> litres, System.Linq.Expressions.Expression<Func<TLitres>> spare,
        System.Linq.Expressions.Expression<Func<TLitres>> hold, System.Linq.Expressions.Expression<Func<TFee>> fee,
        System.Linq.Expressions.Expression<Func<TCrew>> crew, System.Linq.Expressions.Expression<Func<TCode>> code,
        System.Linq.Expressions.Expression<Func<TTax>> tax, System.Linq.Expressions.Expression<Func<DateOnly?>> sailed,
        System.Linq.Expressions.Expression<Func<TimeOnly?>> at,
        System.Linq.Expressions.Expression<Func<TNote>> note, System.Linq.Expressions.Expression<Func<TNote>> remark) =>
    Div[
        // The browser's own input, in the kit's field with a message the app places.
        Ui.Field[Ui.FieldLabel["Litres"], Input.Bind(litres).Id("litres").Step("any"), Ui.FieldError],
        Ui.Field[Ui.FieldLabel["Spare"], Ui.Input.Bind(spare).Id("litres-kit")],
        Ui.Field[Ui.FieldLabel["Hold"], Ui.Input.Bind(hold).Id("litres-text").Type(InputType.Text)],
        Ui.Field[Ui.FieldLabel["Fee"], Input.Bind(fee).Id("fee")],
        Ui.Field[Ui.FieldLabel["Crew"], Ui.Input.Bind(crew).Id("crew")],
        Ui.Field[Ui.FieldLabel["Code"], Ui.Input.Bind(code).Id("code")],
        Ui.Field[Ui.FieldLabel["Tax number"], Ui.Input.Bind(tax).Id("tax")],
        Ui.Field[Ui.FieldLabel["Sailed"], Ui.Input.Bind(sailed).Id("sailed")],
        Ui.Field[Ui.FieldLabel["At"], Ui.Input.Bind(at).Id("at")],
        Ui.Field[Ui.FieldLabel["Note"], Ui.Input.Bind(note).Id("note")],
        Ui.Field[Ui.FieldLabel["Remark"], Ui.Textarea.Bind(remark).Id("remark")],
        Button.Type(ButtonType.Submit).Id("save")["save"]
    ];

    /// <summary>A model of the page's own: the value objects as they are.</summary>
    public sealed class OwnBarge
    {
        /// <summary>What it carries.</summary>
        public BargeLitres? Litres { get; set; } = BargeLitres.Create(100m);

        /// <summary>What it carries besides.</summary>
        public BargeLitres? Spare { get; set; } = BargeLitres.Create(100m);

        /// <summary>What it carries in the hold.</summary>
        public BargeLitres? Hold { get; set; } = BargeLitres.Create(100m);

        /// <summary>What it is charged.</summary>
        public BargeFee? Fee { get; set; } = BargeFee.Create(10m);

        /// <summary>Who sails it.</summary>
        public BargeCrew Crew { get; set; } = BargeCrew.Create(3);

        /// <summary>Its code.</summary>
        public BargeCode Code { get; set; } = BargeCode.Create("ABC");

        /// <summary>Its owner's tax number.</summary>
        public BargeTax? Tax { get; set; }

        /// <summary>A word on it.</summary>
        public BargeNote? Note { get; set; }

        /// <summary>Another, in a larger box.</summary>
        public BargeNote? Remark { get; set; }

        /// <summary>The day it sailed.</summary>
        public DateOnly? Sailed { get; set; }

        /// <summary>The time it did.</summary>
        public TimeOnly? At { get; set; }
    }
}
