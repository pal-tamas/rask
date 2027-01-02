namespace Rask.Core;

public static partial class BuilderRuntime
{
    /// <summary>
    ///     Asks the reader before this element's click or submit is sent:
    ///     <c>Button.OnClick(() =&gt; Delete(row)).Confirm("Delete the partner?")</c>. Cancelled, nothing is sent: not the
    ///     event, and not the fields still waiting to go with it.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         It is a step on every element, so it works on a <c>Button</c>, a <c>Form</c> and a submit button alike. On a form it
    ///         asks before the submit; on a submit button, before the submit that button makes. With <paramref name="expect" />
    ///         the reader types a text, and only an exact match, case and all, lets it go:
    ///         <c>.Confirm("Type the name to delete it", expect: row.Name)</c>. The answer is written into the page
    ///         (<c>data-rask-confirm-expect</c>), so it guards against a slip and is never a secret.
    ///     </para>
    ///     <para>
    ///         The question is asked in the browser and costs no round trip, in the browser's own dialog or in the dialog the
    ///         layout placed for it, whose title <paramref name="heading" /> replaces for this question. A yes acts on what the
    ///         question was asked about: if the row left, or another took its place, nothing runs and the reader is told
    ///         "This changed meanwhile."; if the row was read again with other values, the handler runs over the row as it was
    ///         asked about, so <c>Supply.Delete(row.Id, row.Version)</c> goes with the version the reader saw and a save made
    ///         since is refused. The row's <c>Key</c> says it is the same row; a list without keys runs nothing.
    ///     </para>
    ///     <para>
    ///         A question that only a check in the handler can raise is not asked here: throw, or refuse, and the form stays as typed
    ///         and unsaved. A submit handler that <c>return</c>s has saved, and a form opened over a list closes.
    ///     </para>
    /// </remarks>
    public static T Confirm<T>(this T element, string text, string? expect = null, string? heading = null)
        where T : Element
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(text);
        element.Ask(new ConfirmAsk(text, expect, heading));
        return element;
    }
}
