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
public sealed class RefusedTextTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>, IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"rask-e2e-barges-{Guid.NewGuid():N}.db");
    private readonly ServiceProvider _data = new ServiceCollection().AddRaskData().BuildServiceProvider();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>The forms a field may be in.</summary>
    public static TheoryData<string> Forms => ["query", "new", "own", "operation"];

    /// <summary>A field, a text it does not take, one it does, and what the reader is told of the first.</summary>
    private static readonly (string Field, string Refused, string Taken, string Said)[] Typed =
    [
        ("litres", "1.12345678901", "1.5", "Enter at most 9 decimal places."),
        ("litres-kit", "1.12345678901", "1.5", "Enter at most 9 decimal places."),
        ("litres", "-3", "2.5", "Enter 0 or more."),
        ("litres-text", "twelve", "12.5", "Enter a number."),
        ("crew", "1.5", "4", "Enter a whole number."),
        ("crew", "400", "5", "Enter 99 or less."),
        ("crew", "99999999999999", "6", "The number is out of range."),
        ("code", "ab", "QRS", "Enter 3 capital letters."),
        ("fee", "12.345", "12.34", "Enter at most 2 decimal places."),
    ];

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
            foreach (var how in new[] { "tab", "enter", "press", "twice" })
            {
                await session.StepAsync($"{form}: \"{refused}\" typed into {id}, then {how}", async () =>
                {
                    await page.GotoAsync(session.BaseUrl + "/");
                    await page.ClickAsync("#ready");
                    await Expect(page.Locator("#is-ready")).ToHaveTextAsync("ready");
                    var field = page.Locator("#" + id);
                    await Expect(field).ToBeVisibleAsync();

                    await TypeAsync(page, field, refused);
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
                    if (shown != refused || message != said || invalid != "true" || saves != "0")
                    {
                        wrong.Add($"{form} {id} \"{refused}\" {how}: shows \"{shown}\", says \"{message}\", aria-invalid={invalid}, saves={saves}, heard={await field.GetAttributeAsync("data-rask-heard")}, value={await field.GetAttributeAsync("value")}, type={await field.GetAttributeAsync("type")}");
                    }

                    await TypeAsync(page, field, taken);
                    await GoOnAsync(page, "press");
                    await SettledAsync(page);
                    var after = (Shown: await field.InputValueAsync(), Saves: await page.InnerTextAsync("#saves"));
                    if (after != (taken, "1"))
                    {
                        wrong.Add($"{form} {id} corrected to \"{taken}\" after {how}: shows \"{after.Shown}\", saves={after.Saves}, says {string.Join('|', await page.Locator("[data-ui-error]").AllInnerTextsAsync())}");
                    }
                });
            }
        }

        Assert.True(wrong.Count == 0, string.Join('\n', wrong));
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
        _ => page.ClickAsync("#save"),
    };

    // The page has answered what was sent: a press counted by the server after it.
    private static async Task SettledAsync(IPage page)
    {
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

/// <summary>How many sail it.</summary>
public sealed partial record BargeCrew(int Value) : Integer(Value, Min: 1, Max: 99);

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

/// <summary>A barge with a field of every kind.</summary>
public sealed partial class Barge : Aggregate<int>
{
    private Barge() { } // EF materialization

    /// <summary>What it carries.</summary>
    public BargeLitres? Litres { get; private set; }

    /// <summary>What it carries besides.</summary>
    public BargeLitres? Spare { get; private set; }

    /// <summary>What it carries in the hold.</summary>
    public BargeLitres? Hold { get; private set; }

    /// <summary>What it is charged.</summary>
    public BargeFee? Fee { get; private set; }

    /// <summary>Who sails it.</summary>
    public BargeCrew Crew { get; private set; } = null!;

    /// <summary>Its code.</summary>
    public BargeCode Code { get; private set; } = null!;

    /// <summary>A new one.</summary>
    /// <returns>The barge.</returns>
    public static Task<Barge> Launch(BargeLitres? litres, BargeLitres? spare, BargeLitres? hold, BargeFee? fee, BargeCrew crew, BargeCode code) =>
        Create<Barge>(() => new Barge { Litres = litres, Spare = spare, Hold = hold, Fee = fee, Crew = crew, Code = code });

    /// <summary>Loads it anew.</summary>
    public void Load(BargeLitres? litres, BargeLitres? spare, BargeLitres? hold, BargeFee? fee, BargeCrew crew, BargeCode code) =>
        (Litres, Spare, Hold, Fee, Crew, Code) = (litres, spare, hold, fee, crew, code);

    internal static Barge Moored() => new()
    {
        Litres = BargeLitres.Create(100m), Spare = BargeLitres.Create(100m), Hold = BargeLitres.Create(100m), Fee = BargeFee.Create(10m),
        Crew = BargeCrew.Create(3), Code = BargeCode.Create("ABC"),
    };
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
        "query" => Ui.Form.Model(Model).OnSubmit(async r =>
        {
            await Barge.Load(shown.Id, r);
            _saves++;
        })[r => Fields(() => r.Litres, () => r.Spare, () => r.Hold, () => r.Fee, () => r.Crew, () => r.Code)],
        "new" => Ui.Form.Model(_new).OnSubmit(async r =>
        {
            await Barge.Launch(r);
            _saves++;
        })[r => Fields(() => r.Litres, () => r.Spare, () => r.Hold, () => r.Fee, () => r.Crew, () => r.Code)],
        "own" => Ui.Form.Model(_own).OnSubmit(_ =>
        {
            _saves++;
            return Task.CompletedTask;
        })[m => Fields(() => m.Litres, () => m.Spare, () => m.Hold, () => m.Fee, () => m.Crew, () => m.Code)],
        _ => Form.For(Barge.Load, shown.Id).OnSaved(() =>
        {
            _saves++;
            return Task.CompletedTask;
        })[f => [Fields(() => f.Litres, () => f.Spare, () => f.Hold, () => f.Fee, () => f.Crew, () => f.Code)]],
    };

    private static Component Fields<TLitres, TFee, TCrew, TCode>(
        System.Linq.Expressions.Expression<Func<TLitres>> litres, System.Linq.Expressions.Expression<Func<TLitres>> spare,
        System.Linq.Expressions.Expression<Func<TLitres>> hold, System.Linq.Expressions.Expression<Func<TFee>> fee,
        System.Linq.Expressions.Expression<Func<TCrew>> crew, System.Linq.Expressions.Expression<Func<TCode>> code) =>
    Div[
        // As an app writes a number of its own label and message (Eszaf's supplies).
        Ui.Field[Ui.Label["Litres"], Ui.Input.Bind(litres).Id("litres").Step("any").ShowValidation(false), Ui.Error],
        Ui.Input.Bind(spare).Id("litres-kit").Label("Spare"),
        Ui.Input.Bind(hold).Id("litres-text").Type(InputType.Text).Label("Hold"),
        Ui.Input.Bind(fee).Id("fee").Label("Fee"),
        Ui.Input.Bind(crew).Id("crew").Label("Crew"),
        Ui.Input.Bind(code).Id("code").Label("Code"),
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
    }
}
