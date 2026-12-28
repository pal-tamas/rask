using System.Diagnostics.CodeAnalysis;
using Rask.Core.Globalization;

namespace Rask.Core;

public static partial class BuilderRuntime
{
    /// <summary>What a form that is given no words of its own asks, in the reader's language.</summary>
    internal static string LeaveQuestion => RaskStrings.Get(RaskString.ConfirmLeaveQuestion, "Leave without saving?");

    /// <summary>
    ///     Asks before the reader leaves the page with this form changed and not yet saved, in the framework's own
    ///     words: <c>Form.Model(m).OnSubmit(Save).ConfirmLeave()[ … ]</c> asks "Leave without saving?".
    /// </summary>
    /// <remarks>
    ///     The question is <see cref="RaskString.ConfirmLeaveQuestion" />, so it reads the app's <c>RaskStrings</c>
    ///     catalog, then the kit's own Hungarian ("Elveti a módosításokat?"), then the English.
    ///     <c>.ConfirmLeave("…")</c> asks a question of the form's own instead; everything else is the same.
    /// </remarks>
    /// <param name="form">The form that asks.</param>
    /// <typeparam name="TModel">The form's model.</typeparam>
    /// <returns><paramref name="form" />.</returns>
    public static HTMLFormElement<TModel> ConfirmLeave<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TModel>(
        this HTMLFormElement<TModel> form)
    {
        ArgumentNullException.ThrowIfNull(form);

        // Through the generated step, which says the property was written: set past it, a live page takes it for one the last
        // render left behind and resets it as the chain ends, and the form asks nothing.
        return form.ConfirmLeave(LeaveQuestion);
    }
}
