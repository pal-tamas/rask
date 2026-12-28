using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Forms;
using Rask.Data;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Values;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A form over an operation, in a real browser over the real socket, whose record somebody else saves while the reader
///     types: the first press is refused in a toast and what was typed stays in the field, the second press saves it.
/// </summary>
/// <remarks>
///     What is refused, tried again and told is <c>OperationFormStaleTests</c>' and, over the databases,
///     <c>StaleFormParityTests</c>'. Here is what only a browser has: the field the reader typed into, and the toast over it.
/// </remarks>
public sealed class FormSavedElsewhereTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string ToastDialog = "[data-ui-toast] [data-ui-toast-dialog]";
    private const string Refused = "Someone changed this meanwhile. We reloaded it — review it and try again.";

    [Fact]
    public async Task A_press_refused_over_somebody_elses_save_keeps_what_was_typed_and_the_next_press_saves_it()
    {
        var record = new SavedElsewhereRecord();
        await using var session = await HookSession.OpenAsync<SavedElsewherePage>(
            playwright, services: services => services.AddSingleton(record), journey: nameof(FormSavedElsewhereTests));
        var page = session.Page;
        await page.ClickAsync("#ready");
        await Expect(page.Locator("#is-ready")).ToHaveTextAsync("ready");

        await session.StepAsync("a press over somebody else's save is refused, and what was typed stays", async () =>
        {
            await page.Locator("#name").FillAsync("Mine");
            record.Save("Theirs");
            await page.ClickAsync("#save");

            await Expect(page.Locator(ToastDialog)).ToContainTextAsync(Refused);
            await Expect(page.Locator("#name")).ToHaveValueAsync("Mine");
            Assert.Equal("Theirs", record.Name);
        });

        await session.StepAsync("the next press saves it", async () =>
        {
            await page.ClickAsync("#save");

            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved");
            await Expect(page.Locator("#name")).ToHaveValueAsync("Mine");
            Assert.Equal("Mine", record.Name);
        });
    }
}

/// <summary>The one record, saved by the page and, meanwhile, by the test.</summary>
public sealed class SavedElsewhereRecord
{
    private readonly Lock _gate = new();
    private (string Name, int Version) _stored = ("Stored", 1);

    /// <summary>The name as stored now.</summary>
    public string Name => Read().Name;

    /// <summary>The name and the version it is at.</summary>
    public (string Name, int Version) Read()
    {
        lock (_gate)
        {
            return _stored;
        }
    }

    /// <summary>Saves <paramref name="name" />, refused as an entry refuses it when <paramref name="at" /> is not the version stored.</summary>
    /// <param name="name">The name.</param>
    /// <param name="at">The version the caller read; null saves over whatever is stored.</param>
    public void Save(string name, RowVersion? at = null)
    {
        lock (_gate)
        {
            if (at is { } read && read.Value != _stored.Version)
            {
                throw StaleWrite.Refusal();
            }

            _stored = (name, _stored.Version + 1);
        }
    }
}

/// <summary>The form's model as the generator writes one.</summary>
[FormOver(typeof(SavedElsewhereRecord))]
public sealed class SavedElsewhereInput(RowVersion version) : IStoredFields
{
    private RowVersion _version = version;

    /// <summary>The version it is saved at.</summary>
    public RowVersion Version => _version;

    /// <summary>The name.</summary>
    public string Name { get; set; } = "";

    RowVersion IStoredFields.Version { get => _version; set => _version = value; }

    void IStoredFields.Tell(ICollection<object?> shown, ICollection<object?> unread) => shown.Add(Name);
}

/// <summary>The page: the form, and the toasts.</summary>
public sealed partial class SavedElsewherePage(SavedElsewhereRecord record) : Component
{
    private bool _ready;
    private bool _saved;

    protected override Component? HeadAssets => Markup.Title["saved elsewhere"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Div[
        P.Id("is-ready")[_ready ? "ready" : "loading"],
        Button.Id("ready").OnClick(() => _ready = true)["ready"],
        P.Id("saved")[_saved ? "saved" : "not saved"],
        OperationForms.Of<SavedElsewhereInput>(1, _ => Task.FromResult(Read()), Save, static () => true)
            .OnSaved(() =>
            {
                _saved = true;
                return Task.CompletedTask;
            })[f => [
                Input.Bind(() => f.Name).Id("name"),
                Button.Type(ButtonType.Submit).Id("save")["save"]
            ]],
        Ui.Toast
    ];

    private SavedElsewhereInput? Read()
    {
        var (name, version) = record.Read();
        return new SavedElsewhereInput(new RowVersion(version)) { Name = name };
    }

    private Task Save(SavedElsewhereInput input, CancellationToken cancellationToken)
    {
        record.Save(input.Name, input.Version);
        return Task.CompletedTask;
    }
}
