using System.Diagnostics;
using Rask.Core;
using Rask.Core.Live;
using Rask.Core.Messaging;
using Rask.Core.Routing;
using Rask.Values;
using Rask.Wire;

#pragma warning disable RASK019 // a small test app; its <head> is not what is under test

namespace Rask.Server.Tests.Infrastructure;

/// <summary>What <see cref="PostedApp" />'s pages read and write: one for each host of a test.</summary>
public sealed class PostedStore
{
    public List<string> Saved { get; } = [];

    /// <summary>The version of the row the page is over, and of one beside it, moved by "somebody else".</summary>
    public int Version { get; set; } = 1;

    public int Beside { get; set; } = 1;

    public string Heading { get; set; } = "An order";

    /// <summary>Held by a handler until the test lets it go.</summary>
    public TaskCompletionSource? Gate { get; set; }

    public TaskCompletionSource Entered { get; } = new();

    /// <summary>What the handler does once it has saved.</summary>
    public Func<PostedStore, Task>? Then { get; set; }

    public bool HasForm { get; set; } = true;

    public bool LocksNote { get; set; }

    public int Drawn;
}

/// <summary>A page with one form of every kind of field a browser posts by itself, and a second form beside it.</summary>
public sealed partial class PostedApp(PostedStore store) : Component
{
    private readonly Order _order = new() { Id = 42, Name = "Lamp", Amount = 3, Due = new DateOnly(2027, 1, 5), Colour = "red", Size = "m", Note = "first\nsecond" };
    private readonly object _search = new();
    private string _said = "";

    public static readonly Type Row = typeof(Order);

    protected override Component? HeadAssets => Markup.Title["posted"];

    protected override string? HtmlLang => null;

    protected override Task OnMount()
    {
        Interlocked.Increment(ref store.Drawn);
        ShownVersions.Note(this, new ShownNote(typeof(Order), 42, new RowVersion(store.Version), Stopwatch.GetTimestamp()));
        ShownVersions.Note(this, new ShownNote(typeof(Order), 7, new RowVersion(store.Beside), Stopwatch.GetTimestamp()));
        return Task.CompletedTask;
    }

    protected override Component? Render() =>
        Main[
            H1[store.Heading],
            store.HasForm
                ? Form.Model(_order).OnSubmit(Save).Id("order")[
                    Input.Bind(() => _order.Name).Validate(static name => name?.Length > 0 ? [] : ["A name is needed."]),
                    Validation.Message.Template(static messages => P[messages[0]]).For(() => _order.Name),
                    Input.Bind(() => _order.Amount),
                    Validation.Message.Template(static messages => P[messages[0]]).For(() => _order.Amount),
                    Input.Bind(() => _order.Due),
                    Input.Bind(() => _order.Urgent),
                    Input.Value("red").Type(InputType.Radio).Name("Colour").Checked(_order.Colour == "red").OnChange(colour => _order.Colour = colour),
                    Input.Value("blue").Type(InputType.Radio).Name("Colour").Checked(_order.Colour == "blue").OnChange(colour => _order.Colour = colour),
                    Select.Bind(() => _order.Size)[Option.Value("s")["Small"], Option.Value("m")["Medium"], Option.Value("l")["Large"]],
                    Textarea.Bind(() => _order.Note).Disabled(store.LocksNote),
                    Input.Bind(() => _order.Secret).Type(InputType.Password),
                    Button.Type(ButtonType.Submit)["Save"]]
                : null,
            Form.Model(_search).OnAnySubmit(posted => store.Saved.Add("search:" + string.Join(',', posted.Keys))).Id("search")[
                Input.Value("").Name("q"), Button.Type(ButtonType.Submit)["Find"]],
            P.Id("said")[_said]];

    private async Task Save(Order order)
    {
        store.Entered.TrySetResult();
        if (store.Gate is { } gate)
        {
            await gate.Task;
        }

        store.Saved.Add(FormattableString.Invariant($"{order.Name}|{order.Amount}|{order.Due:yyyy-MM-dd}|{order.Urgent}|{order.Colour}|{order.Size}|{order.Note?.Replace("\n", "/", StringComparison.Ordinal)}|{order.Secret}"));
        _said = "saved";
        if (store.Then is { } then)
        {
            await then(store);
        }
    }

    public sealed class Order
    {
        public int Id { get; set; }

        public string? Name { get; set; }

        public int Amount { get; set; }

        public DateOnly Due { get; set; }

        public bool Urgent { get; set; }

        public string? Colour { get; set; }

        public string? Size { get; set; }

        public string? Note { get; set; }

        public string? Secret { get; set; }

        /// <summary>Not drawn by the page.</summary>
        public bool IsPaid { get; set; }
    }
}
