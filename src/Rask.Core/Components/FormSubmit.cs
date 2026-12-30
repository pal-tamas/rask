using System.ComponentModel;

namespace Rask.Core.Components;

/// <summary>
///     What a form's submit is doing right now, handed to the form's content after the model:
///     <c>Form.Model(m).OnSubmit(Save)[(r, submit) =&gt; [ … ]]</c>.
/// </summary>
/// <remarks>
///     <code>
///     Form.Model(_product).OnSubmit(Save)[(r, submit) =&gt; [
///         Input.Bind(() =&gt; r.Name),
///         submit.Error is not null ? P.Role("alert")["Something went wrong."] : null,
///         Button.Type(ButtonType.Submit).Disabled(submit.Submitting)[submit.Submitting ? "Saving…" : "Save"],
///     ]]
///     </code>
///     <para>
///         Only the lambda's second parameter is ever written, so the type itself stays out of completion.
///     </para>
/// </remarks>
/// <param name="Submitting">Whether a submit is in flight. False again however the handler ended.</param>
/// <param name="Error">
///     What the last submit threw, or <c>null</c> when it succeeded — cleared when the next one starts.
///     The exception itself, so the page decides what to say about it.
/// </param>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly record struct FormSubmit(bool Submitting, Exception? Error);
