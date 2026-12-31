using System.Linq.Expressions;
using Rask.Core.Components;

namespace Rask.Core.Forms;

/// <summary>
///     What a field tells the parts in it: which control is its, the ids that tie them together, and what the form says of the member.
/// </summary>
/// <remarks>
///     <para>
///         <c>Ui.Field</c> opens one around its control, so a label, a help text, a message and a control of your own find each other
///         without an id being written. A field you draw yourself opens one with <see cref="Around" /> and
///         <c>Context.Provide</c>.
///     </para>
///     <para>
///         A control of your own reads <see cref="For" /> with its id: another field's scope may stand further out.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>Keeping one from one render to the next. It says how the member stands now.</para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using Rask.Core.Components;
/// using Rask.Core.Forms;
///
/// public sealed partial class Labelled : Component
/// {
///     public required string Text { get; set; }
///
///     protected override Component? Render()
///     {
///         var field = FieldScope.Around(Children);
///         return Div.Class(field?.Invalid == true ? "refused" : null)[
///             Label.For(field?.ControlId)[Text],
///             Context.Provide(field)[Children ?? []],
///             field?.Message is { } message ? P.Id(field.ErrorId).Role("alert")[message] : null
///         ];
///     }
/// }
///     ]]></code>
/// </example>
public sealed record FieldScope
{
    private readonly LambdaExpression _bound;

    internal FieldScope(string controlId, LambdaExpression bound, bool locked, bool described)
    {
        (ControlId, _bound, Described) = (controlId, bound, described);
        var known = Of(bound, out var context, out var accessor);
        Invalid = known && context.IsInvalid(accessor.Field);
        Locked = locked || RaskValidation.IsReadOnly(accessor);
        Required = RaskValidation.IsRequired(bound);
    }

    /// <summary>The nearest field's; <c>null</c> outside one.</summary>
    public static FieldScope? Here => Context.Get<FieldScope>();

    /// <summary>The control's id: what a label's <c>For</c> names.</summary>
    public string ControlId { get; }

    /// <summary>The label's id, for a control the browser gives no label: <c>.Aria("labelledby", …)</c>.</summary>
    public string LabelId => FieldId.Label(ControlId);

    /// <summary>The help text's id.</summary>
    public string DescriptionId => FieldId.Description(ControlId);

    /// <summary>The message's id.</summary>
    public string ErrorId => FieldId.Error(ControlId);

    /// <summary>Whether the form refuses what the member holds.</summary>
    public bool Invalid { get; }

    /// <summary>Whether the reader can't change it: the control is disabled, or the member is not theirs to change.</summary>
    public bool Locked { get; }

    /// <summary>Whether the member has to be filled.</summary>
    public bool Required { get; internal init; }

    /// <summary>Whether a help text stands in the field.</summary>
    public bool Described { get; }

    /// <summary>The control's <c>aria-describedby</c>: the message while there is one, and the help text.</summary>
    public string? DescribedBy => (Invalid, Described) switch
    {
        (true, true) => ErrorId + " " + DescriptionId,
        (true, false) => ErrorId,
        (false, true) => DescriptionId,
        _ => null,
    };

    /// <summary>What the form refuses the member for; <c>null</c> while it does not.</summary>
    public string? Message =>
        Of(_bound, out var context, out var accessor) && context.GetValidationMessages(accessor.Field) is [var first, ..] ? first : null;

    /// <summary>The field around the control of <paramref name="id" />; <c>null</c> when the nearest one is another control's.</summary>
    /// <param name="id">The control's id.</param>
    public static FieldScope? For(string id) => Here is { } scope && string.Equals(scope.ControlId, id, StringComparison.Ordinal) ? scope : null;

    /// <summary>Whether the member under the control of <paramref name="id" /> is to be filled: as the field around it says, else as its own rules do.</summary>
    internal static bool Asks(ExpressionAccessor.Accessor bound, string? id) =>
        id is not null && For(id) is { } scope ? scope.Required : RaskValidation.IsRequired(bound);

    /// <summary>The scope of a field around <paramref name="parts" />, for the first bound control among them; <c>null</c> when none is.</summary>
    /// <param name="parts">What stands in the field.</param>
    /// <param name="described">Whether one of them is a help text, with <see cref="DescriptionId" />.</param>
    public static FieldScope? Around(IEnumerable<Component?>? parts, bool described = false)
    {
        foreach (var part in parts ?? [])
        {
            if (part is IFormControl { Bound: { } bound } control)
            {
                var scope = new FieldScope(FieldId.Derive(part, control.Id, bound, null), bound, IsLocked(control), described);
                if (part is Element element)
                {
                    // One of the page's own tags: it writes the id its label names, and what describes it. The tag outlives a drawing of the
                    // field, so what an earlier one wrote here is no word of the page's.
                    element.Id = scope.ControlId;
                    if (element.AriaDescribedBy is not { } said || said.StartsWith(scope.ErrorId, StringComparison.Ordinal) || said.Equals(scope.DescriptionId, StringComparison.Ordinal))
                    {
                        element.AriaDescribedBy = scope.DescribedBy;
                    }

                    BuilderRuntime.MarkChanged(element);
                }

                return scope;
            }
        }

        return null;
    }

    private static bool IsLocked(IFormControl control) =>
        control.Locked || control is IFormControlElement { DrawnDisabled: true } or ILockedControl { Locked: true };

    private static bool Of(LambdaExpression bound, out EditContext context, out ExpressionAccessor.Accessor accessor)
    {
        accessor = ExpressionAccessor.Parse(bound);
        context = Binding.ResolveBindingContext(accessor.Target)!;
        return context is not null;
    }
}
