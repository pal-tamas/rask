using System.Globalization;
using Rask.Core;
using Rask.Core.Routing;

#pragma warning disable RASK019 // a one-form test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A form that stays on its page as it saves, so a second save would show: a save that is over at once, takes a few
///     seconds or lasts until the test lets it finish, and a name the form's own rule may refuse. Linked into the WebAssembly fixture too.
/// </summary>
[Route("/submit-once")]
public sealed partial class SubmitOncePage : Component
{
    /// <summary>How long the slow save takes.</summary>
    public const int SlowMilliseconds = 8000;

    /// <summary>What a held save waits for: one release finishes one. The server host's tests, which run in its process.</summary>
    public static readonly SemaphoreSlim Finish = new(0);

    private static int _savesInAll;

    /// <summary>How many saves have ended in this process, on whichever host and page they ran.</summary>
    public static int SavesInAll => Volatile.Read(ref _savesInAll);

    private readonly SubmitOnceModel _model = new();
    private int _saves;
    private int _turns;
    private string _mode = "fast";

    /// <inheritdoc />
    protected override string? HtmlLang => "en";

    /// <inheritdoc />
    protected override Component? Render() => Div[
        P.Id("saves")[$"saves={_saves.ToString(CultureInfo.InvariantCulture)}"],
        P.Id("mode")[_mode],
        P.Id("turns")[_turns.ToString(CultureInfo.InvariantCulture)],
        Button.Type(ButtonType.Button).Id("turn").OnClick(() => _turns++)["turn"],
        Button.Type(ButtonType.Button).Id("slow").OnClick(() => _mode = "slow")["slow"],
        Button.Type(ButtonType.Button).Id("held").OnClick(() => _mode = "held")["held"],
        Form.Model(_model).OnSubmit(Save)[
            Input.Bind(() => _model.Name).Id("name").Validate(static name => name.Length == 0 ? ["A name, please."] : []),
            Validation.Message.Template(messages => P.Id("name-error")[messages[0]]).For(() => _model.Name),
            Button.Type(ButtonType.Submit).Id("save")["save"]
        ]
    ];

    private async Task Save(SubmitOnceModel model)
    {
        if (_mode == "slow")
        {
            await Task.Delay(SlowMilliseconds);
        }
        else if (_mode == "held")
        {
            await Finish.WaitAsync();
        }

        Interlocked.Increment(ref _savesInAll);
        _saves++;
    }
}

/// <summary>What the form edits.</summary>
public sealed class SubmitOnceModel
{
    /// <summary>A name it must have.</summary>
    public string Name { get; set; } = "North";
}
