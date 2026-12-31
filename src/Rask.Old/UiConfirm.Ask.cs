namespace Rask.Old;

public sealed partial class UiConfirm
{
    /// <summary>
    ///     Asks <paramref name="question" /> in the page's <c>Ui.Confirm</c> dialog from code — an event handler, after a
    ///     check on the server — and completes with the answer: true for Yes; false for No, Escape, the close button and
    ///     a press outside.
    /// </summary>
    /// <remarks>
    ///     <code>
    ///     var tellDriver = await Ui.Confirm.Ask("Tell the driver too?");
    ///     if (await Ui.Confirm.Heading("Km").No("Nem").Yes("Igen").Primary().Ask("Rögzíti a km-t?")) …
    ///     </code>
    ///     <para>
    ///     For a question whose No is the end of the work, <see cref="Require" />: a form's handler that returns has saved.
    ///     </para>
    ///     <para>
    ///     The words and the tone set on this chain are this question's alone; what it leaves unset is the layout's
    ///     dialog's. Asked while the dialog is already asking, the question waits its turn and opens once the one
    ///     before it is answered. Focus moves into the dialog, and back to where it was once it closes.
    ///     </para>
    ///     <para>
    ///     Completes false, unanswered, once the work that asked is cancelled — its component leaves the page, the
    ///     session ends, a configured handler timeout runs out — or once the page is gone.
    ///     </para>
    /// </remarks>
    /// <param name="question">The sentence asked beneath the heading.</param>
    /// <returns>Whether the reader said yes.</returns>
    /// <exception cref="InvalidOperationException">
    ///     Called outside an event handler or a lifecycle hook, or the page has no <c>Ui.Confirm</c> to ask in.
    /// </exception>
    public Task<bool> Ask(string question) => Words.Ask(question);

    /// <summary>
    ///     Asks <paramref name="question" /> as <see cref="Ask" /> does, and goes on only with Yes: any other answer calls the
    ///     work off where it stands. A form stays open as typed and unsaved, nothing is said and nothing is logged.
    /// </summary>
    /// <remarks>
    ///     <code>
    ///     if (await Periods.Overlapping(period))
    ///     {
    ///         await Ui.Confirm.Require("The period overlaps another. Save it anyway?");
    ///     }
    ///
    ///     await Periods.Save(period);
    ///     </code>
    ///     <para>
    ///     The words and the tone are set as for <see cref="Ask" />. It ends the work by throwing
    ///     <see cref="OperationCanceledException" />, so it does so from any method the handler awaits, and whatever was
    ///     saved before it in a <c>Db.Transaction</c> is rolled back. Unanswered is never yes: the same is thrown once the
    ///     work that asked is cancelled or its page is gone.
    ///     </para>
    /// </remarks>
    /// <param name="question">The sentence asked beneath the heading.</param>
    /// <returns>A task that completes once the reader said yes.</returns>
    /// <exception cref="OperationCanceledException">The reader said anything but yes, or nobody is left to answer.</exception>
    /// <exception cref="InvalidOperationException">
    ///     Called outside an event handler or a lifecycle hook, or the page has no <c>Ui.Confirm</c> to ask in.
    /// </exception>
    public Task Require(string question) => Words.Require(question);

    // Core asks it (Rask.Core.Confirm); what this chain leaves out is the layout's dialog's own.
    private ConfirmWords Words
    {
        get
        {
            var words = default(ConfirmWords);
            words = Heading is null ? words : words.Heading(Heading);
            words = No is null ? words : words.No(No);
            words = Yes is null ? words : words.Yes(Yes);
            return Primary is { } primary ? words.Primary(primary) : words;
        }
    }
}
