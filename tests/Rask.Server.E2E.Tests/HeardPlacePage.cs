using System.Globalization;
using Rask.Core;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>A chat box under the messages it sent, each with a button of its own, behind a field with a message; and a list of rows, all drawn by one component: what moves one field's handler moves the next one's.</summary>
public sealed partial class HeardPlacePage : Component
{
    private readonly Talk _talk = new();
    private readonly List<Line> _lines = [new("A"), new("B"), new("C")];
    private readonly List<string> _sent = [];

    /// <summary>Whether a row is keyed by where it stands, or by what it is.</summary>
    public static bool KeyedByPlace { get; set; }

    /// <summary>Puts a row before the others, as somebody else's save would: no press of this reader's.</summary>
    public static event Action? RowCame;

    /// <summary>Raises <see cref="RowCame" />.</summary>
    public static void Bring() => RowCame?.Invoke();

    /// <inheritdoc />
    protected override Component? HeadAssets => Markup.Title["heard"];

    /// <inheritdoc />
    protected override string? HtmlLang => "en";

    /// <inheritdoc />
    protected override Task OnMount()
    {
        RowCame += Came;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override Task OnUnmount()
    {
        RowCame -= Came;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override Component? Render() => Main[
        Ul.Id("sent")[_sent.Select((said, i) => Li.Key(i)[Span[said], Button.Type(ButtonType.Button).OnClick(() => _sent.Remove(said))["Delete"]])],
        Form.Model(_talk).OnSubmit(Send).NoValidate(true)[
            Input.Bind(() => _talk.Name).Id("name").Validate(static name => name.Length > 0 ? [] : ["A name is needed."]),
            Validation.Message.Template(static messages => P.Id("name-error")[messages[0]]).For(() => _talk.Name),
            Input.Bind(() => _talk.Words).Id("words"),
            Input.Bind(() => _talk.Word).Type(InputType.Password).Id("word"),
            Button.Type(ButtonType.Submit).Id("send")["Send"]],
        Form.Model(_lines).OnSubmit(static _ => { })[
            _lines.Select((line, i) => Div.Key(KeyedByPlace ? i.ToString(CultureInfo.InvariantCulture) : line.Id)[Input.Bind(() => line.Text).Name("line-" + i).Class("line")])],
        Button.Type(ButtonType.Button).Id("insert").OnClick(Insert)["Insert"],
        Button.Type(ButtonType.Button).Id("remove").OnClick(() => _lines.RemoveAt(0))["Remove"],
        Button.Type(ButtonType.Button).Id("move").OnClick(Move)["Move"],
        P.Id("held")[string.Join(',', _lines.Select(static line => line.Text))]
    ];

    private void Send(Talk talk)
    {
        _sent.Add(talk.Words);
        (talk.Words, talk.Word) = ("", "");
    }

    private void Insert() => _lines.Insert(0, new Line("new"));

    private void Move()
    {
        var last = _lines[^1];
        _lines.RemoveAt(_lines.Count - 1);
        _lines.Insert(0, last);
    }

    private void Came()
    {
        Insert();
        StateHasChanged();
    }

    private sealed class Talk
    {
        public string Name { get; set; } = "";

        public string Words { get; set; } = "";

        public string Word { get; set; } = "";
    }

    private sealed class Line(string text)
    {
        public string Id { get; } = Guid.NewGuid().ToString("N");

        public string Text { get; set; } = text;
    }
}
