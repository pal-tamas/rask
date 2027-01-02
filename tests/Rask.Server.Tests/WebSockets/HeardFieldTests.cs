using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Live;
using Rask.Server.Tests.Infrastructure;

#pragma warning disable RASK019 // small test pages; their <head> is not what is under test

namespace Rask.Server.Tests.WebSockets;

// #1245: a field that waits for the next action and is emptied by the submit it went with. The last render had it
// empty too, so the diff alone says nothing and the browser kept what was typed. The render that answers the
// submit says what it heard beside the field (data-rask-heard), which is how the browser tells it apart.
public class HeardFieldTests
{
    [Theory]
    [MemberData(nameof(LiveTestConnection.Transports), MemberType = typeof(LiveTestConnection))]
    public async Task The_render_that_answers_a_submit_says_what_it_heard_beside_each_field_it_emptied(LiveTransportKind transport)
    {
        using var host = RaskTestHost.Create<ChatBoxApp>(diffMode: LiveDiffMode.DisabledFull);
        var (html, sessionId) = await StartAsync(host);
        await using var connection = await LiveTestConnection.OpenAsync(host, transport, sessionId);

        await connection.SendRawAsync(Batch(
            Change(html, "message", "hello"), Change(html, "notes", "two lines"), $$$"""{"id":"{{{Submit(html)}}}","type":"submit","form":{}}"""));
        var answer = HtmlOf(await connection.ReceiveUntilAsync(frame => frame.Contains("sent=hello|two lines", StringComparison.Ordinal), "the submit's render"));

        Assert.Matches("<input[^>]*id=\"message\"[^>]*value=\"\"[^>]*data-rask-heard=\"1:hello\"|<input[^>]*id=\"message\"[^>]*data-rask-heard=\"1:hello\"[^>]*value=\"\"", answer);
        Assert.Matches("<textarea[^>]*id=\"notes\"[^>]*data-rask-heard=\"1:two lines\"[^>]*></textarea>", answer);
    }

    [Theory]
    [MemberData(nameof(LiveTestConnection.Transports), MemberType = typeof(LiveTestConnection))]
    public async Task The_same_message_sent_again_is_a_new_word_and_the_next_event_does_not_take_it_back(LiveTransportKind transport)
    {
        using var host = RaskTestHost.Create<ChatBoxApp>(diffMode: LiveDiffMode.DisabledFull);
        var (html, sessionId) = await StartAsync(host);
        await using var connection = await LiveTestConnection.OpenAsync(host, transport, sessionId);
        var submit = $$$"""{"id":"{{{Submit(html)}}}","type":"submit","form":{}}""";
        await connection.SendRawAsync(Batch(Change(html, "message", "hello"), submit));
        var first = HtmlOf(await connection.ReceiveUntilAsync(frame => frame.Contains("sent=hello|", StringComparison.Ordinal), "the first submit's render"));

        await connection.SendJsonAsync(new { id = Attr(first, "tick", "data-rask-on-click"), type = "click" });
        var between = HtmlOf(await connection.ReceiveUntilAsync(frame => frame.Contains("ticks=1", StringComparison.Ordinal), "the tick's render"));
        await connection.SendRawAsync(Batch(Change(first, "message", "hello"), submit));
        var again = HtmlOf(await connection.ReceiveUntilAsync(frame => frame.Contains("2:hello", StringComparison.Ordinal), "the second submit's render"));

        Assert.Contains("data-rask-heard=\"1:hello\"", first, StringComparison.Ordinal);
        Assert.Contains("data-rask-heard=\"1:hello\"", between, StringComparison.Ordinal);
        Assert.Contains("data-rask-heard=\"2:hello\"", again, StringComparison.Ordinal);
    }

    // The message under the first field takes a handler's id, so every id behind it moves by one, and the note stands where the password did.
    [Fact]
    public async Task A_message_that_appears_ahead_of_a_password_does_not_write_it_beside_the_field_before_it()
    {
        using var host = RaskTestHost.Create<SecretBehindNoteApp>(diffMode: LiveDiffMode.DisabledFull);
        var (html, sessionId) = await StartAsync(host);
        await using var connection = await LiveTestConnection.OpenAsync(host, LiveTransportKind.WebSocket, sessionId);

        await connection.SendRawAsync(Batch(
            Change(html, "name", ""), Change(html, "note", "two lines"), Change(html, "password", "correct-horse"), $$$"""{"id":"{{{Submit(html)}}}","type":"submit","form":{},"v":0}"""));
        var answer = HtmlOf(await connection.ReceiveUntilAsync(static frame => frame.Contains("data-rask-refused", StringComparison.Ordinal), "the refused submit's render"));

        Assert.DoesNotContain("correct-horse", answer, StringComparison.Ordinal);
        // The word of each is beside it, wherever its handler is by now; and the password's says only that one came.
        Assert.Matches("<textarea[^>]*data-rask-heard=\"1:two lines\"", answer);
        Assert.Matches("<input[^>]*id=\"password\"[^>]*data-rask-heard=\"1\"", answer);
    }

    // Every shape a password stands in, sent wrong and then right, so that messages come and go around it.
    public static TheoryData<SecretShape, LiveDiffMode> Secrets
    {
        get
        {
            var all = new TheoryData<SecretShape, LiveDiffMode>();
            foreach (var shape in Enum.GetValues<SecretShape>())
            {
                all.Add(shape, LiveDiffMode.DisabledFull);
                all.Add(shape, LiveDiffMode.Auto);
            }

            return all;
        }
    }

    [Theory]
    [MemberData(nameof(Secrets))]
    public async Task The_text_of_a_password_is_in_no_frame(SecretShape shape, LiveDiffMode mode)
    {
        const string Secret = "correct-horse";
        SecretShapesApp.Draws.Value = shape;
        using var host = RaskTestHost.Create<SecretShapesApp>(diffMode: mode);
        var (html, sessionId) = await StartAsync(host);
        await using var connection = await LiveTestConnection.OpenAsync(host, LiveTransportKind.WebSocket, sessionId);
        List<string> frames = [html];
        // From the page as it was served, as a browser that holds it sends them: each event says so ("v":0).
        string Typed(string id, string value) => Change(html, id, value);
        var submit = $$$"""{"id":"{{{Submit(html)}}}","type":"submit","form":{"password":"{{{Secret}}}"},"v":0}""";
        string[] behind = html.Contains("id=\"behind\"", StringComparison.Ordinal) ? [Typed("behind", "phone")] : [];

        await connection.SendRawAsync(Batch([Typed("email", ""), Typed("password", Secret), .. behind, submit]));
        frames.AddRange(await connection.SettledAsync());
        await connection.SendRawAsync(Batch([Typed("email", "ada@example.org"), Typed("password", Secret), .. behind, submit]));
        frames.AddRange(await connection.SettledAsync());

        Assert.True(frames.Count > 1);
        Assert.Contains(frames, static frame => frame.Contains("An e-mail is needed.", StringComparison.Ordinal));
        Assert.All(frames, static frame => Assert.DoesNotContain(Secret, frame, StringComparison.Ordinal));
    }

    internal static async Task<(string Html, string SessionId)> StartAsync(RaskTestHost host)
    {
        var html = await (await host.Http.GetAsync("/start", TestContext.Current.CancellationToken)).Content
            .ReadAsStringAsync(TestContext.Current.CancellationToken);
        return (html, MarkupAssert.SessionId(html));
    }

    internal static string Batch(params string[] events) => $$"""{"type":"batch","events":[{{string.Join(',', events)}}]}""";

    internal static string Change(string html, string id, string value) =>
        $$"""{"id":"{{Attr(html, id, "data-rask-on-change")}}","type":"change","value":"{{value}}","v":0}""";

    internal static string Submit(string html) => Regex.Match(html, "data-rask-on-submit=\"(h\\d+)\"").Groups[1].Value;

    // The value of `attribute` on the element whose id is `id`.
    internal static string Attr(string html, string id, string attribute)
    {
        var tag = Regex.Match(html, $"<[a-z]+[^>]*id=\"{id}\"[^>]*>").Value;
        var match = Regex.Match(tag, $"{attribute}=\"([^\"]+)\"");
        Assert.True(match.Success, $"{attribute} on #{id} not found in {tag}");
        return match.Groups[1].Value;
    }

    internal static string HtmlOf(string frame)
    {
        using var doc = JsonDocument.Parse(frame);
        return doc.RootElement.GetProperty("html").GetString()!;
    }
}

/// <summary>A chat box: what is typed goes with the submit, which empties it.</summary>
public sealed partial class ChatBoxApp : Component
{
    private readonly Draft _draft = new();
    private string _sent = "";
    private string _tab = "";
    private int _ticks;

    protected override Component? HeadAssets => Markup.Title["chat"];

    protected override string? HtmlLang => null;

    protected override Component? Render() =>
    [
        Markup.P[$"sent={_sent};ticks={_ticks};tab={_tab}"],
        Button.Id("tick").OnClick(() => _ticks++)["tick"],
        Button.Id("look").OnClick(Look)["look"],
        Form.Model(_draft).OnSubmit(Send).NoValidate(true)[
            Input.Bind(() => _draft.Message).Id("message"),
            Textarea.Bind(() => _draft.Notes).Id("notes")
        ]
    ];

    private void Look()
    {
        var visibility = AmbientServices.Current!.GetRequiredService<PageVisibility>();
        _tab = visibility.Shown(CancellationToken.None).IsCompleted ? "shown" : "hidden";
    }

    private void Send(Draft draft)
    {
        _sent = $"{draft.Message}|{draft.Notes}";
        draft.Message = "";
        draft.Notes = "";
    }

    private sealed class Draft
    {
        public string Message { get; set; } = "";

        public string Notes { get; set; } = "";
    }
}

/// <summary>A name that is refused when it is empty, and behind it a note and a password.</summary>
public sealed partial class SecretBehindNoteApp : Component
{
    private readonly Account _account = new() { Name = "Ada" };

    protected override Component? HeadAssets => Markup.Title["secret"];

    protected override string? HtmlLang => null;

    protected override Component? Render() =>
        Form.Model(_account).OnSubmit(static _ => { })[
            Input.Bind(() => _account.Name).Id("name").Validate(static name => name.Length > 0 ? [] : ["A name is needed."]),
            Validation.Message.Template(static messages => Markup.P[messages[0]]).For(() => _account.Name),
            Textarea.Bind(() => _account.Note).Id("note"),
            Input.Bind(() => _account.Password).Type(InputType.Password).Id("password")];

    private sealed class Account
    {
        public string Name { get; set; } = "";

        public string Note { get; set; } = "";

        public string Password { get; set; } = "";
    }
}

/// <summary>Where a password stands in a form, and what it does as it is typed.</summary>
public enum SecretShape
{
    /// <summary>A sign-in page: an e-mail with its message, and the password.</summary>
    SignIn,

    /// <summary>The same with a field behind the password.</summary>
    FieldBehind,

    /// <summary>A note between the e-mail and the password.</summary>
    FieldBetween,

    /// <summary>The password is written at every key.</summary>
    EveryKey,

    /// <summary>The app keeps the password itself.</summary>
    OwnHandler,

    /// <summary>A code sent to the reader, in a text field.</summary>
    Code,
}

/// <summary>A sign-in form in each <see cref="SecretShape" />.</summary>
public sealed partial class SecretShapesApp : Component
{
    /// <summary>What the host a test builds draws: in the test's own flow, which its host's work runs in.</summary>
    public static readonly AsyncLocal<SecretShape> Draws = new();

    private readonly SecretShape _shape = Draws.Value;
    private readonly Account _account = new();

    protected override Component? HeadAssets => Markup.Title["sign in"];

    protected override string? HtmlLang => null;

    protected override Component? Render() =>
        Form.Model(_account).OnSubmit(static _ => { })[
            Input.Bind(() => _account.Email).Id("email").Validate(static email => email.Length > 0 ? [] : ["An e-mail is needed."]),
            Validation.Message.Template(static messages => Markup.P[messages[0]]).For(() => _account.Email),
            _shape == SecretShape.FieldBetween ? Textarea.Bind(() => _account.Other).Id("behind") : null,
            _shape switch
            {
                SecretShape.EveryKey => Input.Bind(() => _account.Password).Type(InputType.Password).Id("password").Debounce(TimeSpan.Zero),
                SecretShape.OwnHandler => Input.Value("").Type(InputType.Password).Id("password").OnChange(typed => _account.Password = typed),
                SecretShape.Code => Input.Bind(() => _account.Password).Autocomplete("one-time-code").Id("password"),
                _ => Input.Bind(() => _account.Password).Type(InputType.Password).Id("password"),
            },
            _shape == SecretShape.FieldBehind ? Input.Bind(() => _account.Other).Id("behind") : null];

    private sealed class Account
    {
        public string Email { get; set; } = "";

        public string Password { get; set; } = "";

        public string Other { get; set; } = "";
    }
}
