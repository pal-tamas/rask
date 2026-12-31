namespace Rask.Core;

/// <summary>
///     A question asked from code, after a check only a handler can make: <c>await Confirm.Require("The period overlaps another. Save it anyway?")</c>.
///     It is asked in the dialog the layout holds for <c>.Confirm("…")</c>.
/// </summary>
/// <remarks>
///     <code>
///     await Confirm.Require("The period overlaps another. Save it anyway?");      // anything but yes ends the handler here
///     var tell = await Confirm.Ask("Tell the driver too?");                       // both answers go on
///     await Confirm.Heading("Km").No("Nem").Yes("Igen").Primary().Require("Rögzíti a km-t?");
///     </code>
///     <para>
///     The heading, the two words and the tone are this question's alone; what is left out is the dialog's own. Asked while another question is open,
///     it waits its turn. A question before a press is <c>.Confirm("…")</c> on the button, which asks the server nothing.
///     </para>
/// </remarks>
public static class Confirm
{
    /// <summary>The short title over the question.</summary>
    /// <param name="heading">The title.</param>
    /// <returns>The question's words so far.</returns>
    public static ConfirmWords Heading(string heading) => default(ConfirmWords).Heading(heading);

    /// <summary>What the button that calls it off says.</summary>
    /// <param name="no">The word.</param>
    /// <returns>The question's words so far.</returns>
    public static ConfirmWords No(string no) => default(ConfirmWords).No(no);

    /// <summary>What the button that says yes says.</summary>
    /// <param name="yes">The word.</param>
    /// <returns>The question's words so far.</returns>
    public static ConfirmWords Yes(string yes) => default(ConfirmWords).Yes(yes);

    /// <summary>Yes as the main button instead of the dangerous one, for a question that is not about losing something.</summary>
    /// <param name="primary">Whether it is.</param>
    /// <returns>The question's words so far.</returns>
    public static ConfirmWords Primary(bool primary = true) => default(ConfirmWords).Primary(primary);

    /// <inheritdoc cref="ConfirmWords.Ask" />
    public static Task<bool> Ask(string question) => default(ConfirmWords).Ask(question);

    /// <inheritdoc cref="ConfirmWords.Require" />
    public static Task Require(string question) => default(ConfirmWords).Require(question);
}
