using Rask.Core.Forms;

namespace Rask.Core.Components;

/// <summary>
///     Renders every validation message of the form, each with the name of its field: an empty name for a message of the form
///     itself, a rule over several fields. Renders nothing while the form has none.
/// </summary>
[RaskChainGroup(typeof(global::Rask.Validation))]
public sealed partial class ValidationSummary : Component
{
    // Headless: caller owns the markup. Invoked only when the form has at least one
    // message; each entry pairs the offending field name (empty for form-level messages)
    // with its error text.

    /// <summary>
    ///     Your own markup for the messages, given the entries: <c>Validation.Summary.Template(entries =&gt; Ul[entries.Select(e =&gt;
    ///     Li[e.Message])])</c>. Required, and written first. It is called only while the form has a message.
    /// </summary>
    public required Func<IReadOnlyList<ValidationEntry>, Component?> Template { get; set; }

    // Reads EditContext.GetValidationEntries in Render() — auto-latches the cache opt-out; see
    // ValidationMessage for the rationale.

    protected override Component? Render()
    {
        var ctx = EditContextScope.Current;
        if (ctx is null)
        {
            return null;
        }

        var entries = ctx.GetValidationEntries();
        if (entries.Count == 0)
        {
            return null;
        }

        return Template!(entries);
    }
}
