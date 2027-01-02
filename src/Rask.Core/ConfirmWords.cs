using System.Runtime.InteropServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Rask.Core.Live;

namespace Rask.Core;

/// <summary>What a question from code says beside itself, until <see cref="Ask" /> or <see cref="Require" /> asks it: <c>Confirm.Heading("Km").Yes("Igen")</c>.</summary>
[StructLayout(LayoutKind.Auto)]
public readonly record struct ConfirmWords
{
    private readonly string? _heading;
    private readonly string? _no;
    private readonly string? _yes;
    private readonly bool? _primary;

    private ConfirmWords(string? heading, string? no, string? yes, bool? primary) => (_heading, _no, _yes, _primary) = (heading, no, yes, primary);

    /// <summary>The short title over the question.</summary>
    /// <param name="heading">The title.</param>
    /// <returns>The words with it.</returns>
    public ConfirmWords Heading(string heading) => new(heading, _no, _yes, _primary);

    /// <summary>What the button that calls it off says.</summary>
    /// <param name="no">The word.</param>
    /// <returns>The words with it.</returns>
    public ConfirmWords No(string no) => new(_heading, no, _yes, _primary);

    /// <summary>What the button that says yes says.</summary>
    /// <param name="yes">The word.</param>
    /// <returns>The words with it.</returns>
    public ConfirmWords Yes(string yes) => new(_heading, _no, yes, _primary);

    /// <summary>Yes as the main button instead of the dangerous one, for a question that is not about losing something.</summary>
    /// <param name="primary">Whether it is.</param>
    /// <returns>The words with it.</returns>
    public ConfirmWords Primary(bool primary = true) => new(_heading, _no, _yes, primary);

    /// <summary>Asks, and answers whether the reader said yes: no, Escape, and a page or a component that is gone are all false.</summary>
    /// <param name="question">The sentence asked.</param>
    /// <returns>Whether the reader said yes.</returns>
    /// <exception cref="InvalidOperationException">Called outside an event handler or a lifecycle hook, or the page has no dialog to ask in.</exception>
    public async Task<bool> Ask(string question)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(question);
        var js = Ambient.Services?.GetService<IJSRuntime>() ?? throw new InvalidOperationException(
            "A question was asked outside an event handler or a lifecycle hook, so there is no page to ask it on. Ask from the handler of the press that needs the answer.");
        bool? answer;
        try
        {
            answer = await js.InvokeAsync<bool?>("__raskConfirm.ask", Ambient.CancellationToken, question, _heading, _no, _yes, _primary switch { true => "primary", false => "danger", null => null })
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException || PageGone.Ended(ex))
        {
            // The work that asked is over, or the page is: nobody is left to answer.
            return false;
        }

        return answer ?? throw new InvalidOperationException(
            "The page has no dialog to ask in. Put one in the layout, beside its Outlet: a Ui.AlertDialog.Open(false) whose description says .Data(\"rask-confirm-dialog\", \"message\") "
            + "and whose yes says .Data(\"rask-confirm-dialog\", \"go\").");
    }

    /// <summary>
    ///     Asks, and goes on only with yes: any other answer ends the handler where it stands, whichever method of it asked. A form stays open as typed
    ///     and unsaved, nothing is said and nothing is logged.
    /// </summary>
    /// <param name="question">The sentence asked.</param>
    /// <returns>A task that completes once the reader said yes.</returns>
    /// <exception cref="OperationCanceledException">The reader said anything but yes, or nobody is left to answer.</exception>
    /// <exception cref="InvalidOperationException">Called outside an event handler or a lifecycle hook, or the page has no dialog to ask in.</exception>
    public async Task Require(string question)
    {
        if (!await Ask(question).ConfigureAwait(false))
        {
            throw new OperationCanceledException($"The reader did not say yes to: {question}");
        }
    }
}
