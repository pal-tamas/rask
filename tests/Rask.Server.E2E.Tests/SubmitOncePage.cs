using System.Globalization;
using Rask.Core;
using Rask.Core.Routing;

#pragma warning disable RASK019 // a one-form test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A form that stays on its page as it saves, so a second save would show: a save that is over at once or takes a few
///     seconds, and a name the form's own rule may refuse. Linked into the WebAssembly fixture too.
/// </summary>
[Route("/submit-once")]
public sealed partial class SubmitOncePage : Component
{
    /// <summary>How long the slow save takes.</summary>
    public const int SlowMilliseconds = 8000;

    private readonly SubmitOnceModel _model = new();
    private int _saves;
    private int _turns;
    private bool _slow;

    /// <inheritdoc />
    protected override string? HtmlLang => "en";

    /// <inheritdoc />
    protected override Component? Render() => Div[
        P.Id("saves")[$"saves={_saves.ToString(CultureInfo.InvariantCulture)}"],
        P.Id("mode")[_slow ? "slow" : "fast"],
        P.Id("turns")[_turns.ToString(CultureInfo.InvariantCulture)],
        Button.Type(ButtonType.Button).Id("turn").OnClick(() => _turns++)["turn"],
        Button.Type(ButtonType.Button).Id("slow").OnClick(() => _slow = true)["slow"],
        Form.Model(_model).OnSubmit(Save)[
            Input.Bind(() => _model.Name).Id("name").Validate(static name => name.Length == 0 ? ["A name, please."] : []),
            Validation.Message.Template(messages => P.Id("name-error")[messages[0]]).For(() => _model.Name),
            Button.Type(ButtonType.Submit).Id("save")["save"]
        ]
    ];

    private async Task Save(SubmitOnceModel model)
    {
        if (_slow)
        {
            await Task.Delay(SlowMilliseconds);
        }

        _saves++;
    }
}

/// <summary>What the form edits.</summary>
public sealed class SubmitOnceModel
{
    /// <summary>A name it must have.</summary>
    public string Name { get; set; } = "North";
}
