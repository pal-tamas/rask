using static Rask.Markup;

namespace Rask.Old;

/// <summary>
///     The confirmation the kit's own questions are drawn as, <see cref="UiConfirmLeave" /> and <see cref="UiConfirm" />:
///     a <see cref="UiDialog" /> shaped as Flux's confirmation example — the question, then No and Yes in a row.
/// </summary>
/// <remarks>
///     Rendered closed, with the question empty: the runtime writes it and opens the dialog (<c>rask-hooks/lib/ask.ts</c>). The
///     parts it looks for carry <c>data-{part}</c>: <c>message</c> where the question goes, <c>go</c> on the button that
///     says yes. Every other way the dialog closes is no.
/// </remarks>
internal static class UiConfirmation
{
    /// <summary>The dialog: <paramref name="question" />, an optional <paramref name="field" />, and the two buttons.</summary>
    internal static Component Dialog(string id, string part, Component question, Component? field, string no, string yes) =>
        Dialog(id, part, question, field, Ui.Button.Ghost[no], Go(Ui.Button.Danger, id, part)[yes]);

    /// <summary>As the other, with the buttons made by the caller: <paramref name="yes" /> is a <see cref="Go" />.</summary>
    internal static Component Dialog(string id, string part, Component question, Component? field, Component no, Component yes) =>
        // The width Flux's own confirmation writes. A modal hugs what it holds, there and here.
        Ui.Dialog.Name(id).Class("min-w-[22rem]")[
            Div.Class("space-y-6")[
                question,
                field,
                Div.Class("flex gap-2")[
                    Ui.Spacer,
                    Ui.DialogClose.Key("no")[no],
                    yes
                ]
            ]
        ];

    /// <summary>
    ///     <paramref name="button" /> as the button that says yes, with <paramref name="marks" /> of the caller's beside
    ///     what the runtime looks for. Flux's own: it stands in the row by itself, and closes the dialog.
    /// </summary>
    /// <remarks>
    ///     Flux's delete is a button that waits, so it holds the spinner and its words in a span (measured, Flux 2.22):
    ///     yes is drawn the same and never waits — it sends nothing, the action it lets go shows its own wait.
    /// </remarks>
    internal static UiButton Go(UiButton button, string id, string part, params (string Name, string? Value)[] marks) =>
        button.Loading(false).Key("yes").Data(part, "go").Attributes([.. UiDialogInvoker.Closes(id), .. marks]);

    // The question is empty in every render and filled in the browser, so it is kept out of the morph's hands: a
    // render that lands while the dialog is open would otherwise blank it.

    /// <summary>A short title, and the question as the sentence beneath it — Flux's "Delete project?" over its text.</summary>
    internal static Component Titled(string heading, string part, string? messageId = null) =>
        Div[
            Ui.Heading.Lg[heading],
            Message(part, messageId)
        ];

    /// <summary>
    ///     As <see cref="Titled" />, with a title the runtime writes too: the question's own where it brought one, else
    ///     <paramref name="heading" />, which the render keeps in <c>data-rask-confirm-default</c>.
    /// </summary>
    internal static Component Retitled(string heading, string part, string messageId) =>
        Div[
            Ui.Heading.Lg.Data(part, "heading").Attributes(("data-rask-confirm-default", heading), ("data-rask-opaque", null))[heading],
            Message(part, messageId)
        ];

    private static UiText Message(string part, string? messageId) =>
        Ui.Text.Id(messageId).Class("mt-2").Data(part, "message").Attributes(("data-rask-opaque", null));

    // Flux's heading keeps no room for the close button, because its examples keep a heading short: a whole
    // question may run under it, so this one keeps the room itself (measured by flux parity-modal).

    /// <summary>The question alone, as the title.</summary>
    internal static Component Untitled(string part) =>
        Ui.Heading.Level(2).Lg.Class("pe-8").Data(part, "message").Attributes(("data-rask-opaque", null));
}
