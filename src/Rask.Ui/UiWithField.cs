using System.Linq.Expressions;
using Rask.Core.Forms;

namespace Rask;

/// <summary>
///     The field a control draws around itself when it is given a label or a description — Flux's shorthand —
///     and the <c>aria-*</c> that ties the control to it.
/// </summary>
/// <remarks>
///     <para>
///     A control calls this from its <c>Render</c> and nothing else about fields:
///     </para>
///     <code>
///     var field = UiWithField.For(this);            // this : IUiFormControl
///     var input = Input.Id(field.ControlId).Data("ui-control", "").Aria(field.Aria);
///     return field.Wrap(input);
///     </code>
///     <para>
///     With no label and no description <see cref="Wrap" /> hands the control back alone — no label and no
///     message, as Flux's control alone draws neither — and <see cref="Aria" /> then names the parts of the
///     <see cref="UiField" /> the call site composed around it. With no field around it, its message is a
///     <c>Ui.Error.For(…)</c> written beside it, as Flux's <c>flux:error name</c> is: a table cell's
///     <c>Ui.TableCell[Ui.Input.Bind(() =&gt; row.Size), Ui.Error.For(() =&gt; row.Size)]</c>.
///     </para>
///     <para>
///     As in Flux, a control draws a label only when it is given one: a bound control is never labelled by its
///     member on its own. The member's <c>[Display(Name = …)]</c> labels it from a field — a <c>Ui.Field</c> the
///     call site composed around it with no <c>Ui.Label</c> (<see cref="UiFieldNaming" />), or
///     <c>Ui.Field.Bind</c>.
///     </para>
/// </remarks>
internal sealed class UiWithField
{
    // Tailwind's own: out of sight, still read out.
    private const string SrOnly = "sr-only";

    private readonly LambdaExpression? _bound;
    private readonly string? _label;
    private readonly string? _description;
    private readonly string? _descriptionTrailing;
    private readonly string? _badge;
    private readonly string? _error;
    private readonly bool _showValidation;

    private UiWithField(IUiFieldControl control, Shorthand props)
    {
        (ControlId, _bound) = (control.ControlId, control.Bound);
        _label = props.Label;
        (_description, _descriptionTrailing, _badge) = (props.Description, props.DescriptionTrailing, props.Badge);
        (_error, _showValidation) = (props.Error, props.ShowValidation);
        Invalid = props.Invalid || _error is not null || FormCallsInvalid(_bound);
        Required = Requires(control);
        Aria = BuildAria();
    }

    /// <summary>The id the control writes on its element; the label points at it.</summary>
    internal string ControlId { get; }

    /// <summary>The label's id, for a control a <c>&lt;label for&gt;</c> cannot name: <c>aria-labelledby</c>.</summary>
    internal string LabelId => UiFieldId.Label(ControlId);

    /// <summary><see cref="LabelId" /> while there is a label to point at — the control's own, or its field's.</summary>
    internal string? LabelledBy => _label is not null || ComposedAround() is not null ? LabelId : null;

    /// <summary>Whether the control was called invalid, or the form calls its bound member invalid.</summary>
    internal bool Invalid { get; }

    /// <summary>Whether the bound member must be filled, and the control's element can say so.</summary>
    internal bool Required { get; }

    /// <summary>
    ///     <c>aria-required</c>, <c>aria-invalid</c> and <c>aria-describedby</c> for the control. Empty when
    ///     there is none of them.
    /// </summary>
    internal IReadOnlyDictionary<string, string?> Aria { get; }

    private bool Wraps =>
        _label is not null || _description is not null || _descriptionTrailing is not null || _error is not null || SaysRowMessage;

    // A control bound to a field of a row written through the aggregate's verbs (IFixedFields), with no field composed
    // around it: drawn in a hand-written loop, it says its row's refusal under itself, as nothing else there would.
    private bool SaysRowMessage =>
        _showValidation && _bound?.Body is MemberExpression { Expression: { } owner } && typeof(IFixedFields).IsAssignableFrom(owner.Type)
        && ComposedAround() is null;

    private string TrailingId => UiFieldId.Description(ControlId) + "-trailing";

    /// <summary>The field for a Flux form control, read from its own props.</summary>
    /// <param name="control">The control: Flux's shorthand props, its id and what it is bound to.</param>
    internal static UiWithField For(IUiFormControl control) => For(control, saysMessages: true);

    /// <summary>The field for a Flux form control whose parts each say their own messages: no message under the whole.</summary>
    /// <param name="control">The control: Flux's shorthand props, its id and what it is bound to.</param>
    /// <param name="saysMessages">False: the control's parts say the messages, each under itself.</param>
    internal static UiWithField For(IUiFormControl control, bool saysMessages) =>
        new(control, new Shorthand(
            control.Label,
            control.Description,
            control.DescriptionTrailing,
            control.Badge,
            null,
            control.Invalid == true,
            saysMessages && control.ShowValidation != false));

    /// <summary>The field for one control, from the shorthand props it was given.</summary>
    /// <param name="control">The control: its id and what it is bound to.</param>
    /// <param name="label">Flux's <c>label</c>.</param>
    /// <param name="description">Flux's <c>description</c>, under the label.</param>
    /// <param name="descriptionTrailing">Flux's <c>description:trailing</c>, under the control.</param>
    /// <param name="badge">Flux's <c>badge</c>, beside the label.</param>
    /// <param name="invalid">Flux's <c>invalid</c>, for a control with no binding to ask.</param>
    /// <param name="error">Flux's <c>error</c>: a message the call site states, for a control bound to nothing.</param>
    internal static UiWithField For(
        IUiFieldControl control,
        string? label = null,
        string? description = null,
        string? descriptionTrailing = null,
        string? badge = null,
        bool invalid = false,
        string? error = null) =>
        new(control, new Shorthand(label, description, descriptionTrailing, badge, error, invalid, true));

    /// <summary>The control inside its field, or alone when it was given nothing to draw one with.</summary>
    /// <param name="control">The control's own markup, carrying <see cref="ControlId" />.</param>
    /// <param name="variant">Inline for a checkbox, a radio, a switch.</param>
    /// <param name="controlFirst">Inline only: the control before its label rather than after.</param>
    /// <param name="labelSrOnly">Flux's <c>label:sr-only</c>: the label kept for screen readers only.</param>
    /// <param name="descriptionSrOnly">Flux's <c>description:sr-only</c>: the description kept for screen readers only.</param>
    /// <param name="errorIcon">Flux's <c>:error:icon="false"</c> when false: the message without its icon.</param>
    /// <param name="errorClass">Flux's <c>error:class</c>: classes for the message.</param>
    internal Component Wrap(
        Component control,
        Ui.FieldVariant variant = Ui.FieldVariant.Block,
        bool controlFirst = false,
        bool labelSrOnly = false,
        bool descriptionSrOnly = false,
        bool errorIcon = true,
        string? errorClass = null)
    {
        if (!Wraps)
        {
            return control;
        }

        // A field that must be filled says so beside its label, as Flux's badge does; the author's own badge wins, and
        // an empty one (`.Badge("")`) says nothing.
        var label = _label is null ? null : Ui.Label.Id(LabelId).For(ControlId).Badge(Badge()).Class(Hidden(labelSrOnly))[_label];
        var description = _description is null
            ? null
            : Ui.Description.Id(UiFieldId.Description(ControlId)).Class(Hidden(descriptionSrOnly))[_description];
        var trailing = _descriptionTrailing is null ? null : Ui.Description.Id(TrailingId)[_descriptionTrailing];
        var error = _showValidation ? Error(errorIcon, errorClass) : null;
        var field = Ui.Field.Variant(variant);

        return controlFirst
            ? field[control, label, description, error, trailing]
            : field[label, description, control, error, trailing];
    }

    private static string? Hidden(bool srOnly) => srOnly ? SrOnly : null;

    private UiError Error(bool icon, string? classes)
    {
        var error = Ui.Error.Id(UiFieldId.Error(ControlId)).For(_bound).Message(_error).Class(classes);

        return icon ? error : error.Icon(false);
    }

    /// <summary>
    ///     The badge beside the label of <paramref name="control" />'s field: its own <c>Badge</c>, else <em>Required</em>
    ///     where its member must be filled — what the control's own label says, for a label its field draws.
    /// </summary>
    internal static string? BadgeOf(IUiFieldControl control) =>
        Badged((control as IUiFormControl)?.Badge, Requires(control));

    private string? Badge() => Badged(_badge, Required);

    // A field that must be filled says so beside its label, as Flux's badge does: the author's own badge wins, and an
    // empty one (`.Badge("")`) says nothing.
    private static string? Badged(string? badge, bool required)
    {
        if (badge is not null)
        {
            return badge.Length == 0 ? null : badge;
        }

        return required ? RaskStrings.Get(RaskString.FieldRequired, "Required") : null;
    }

    private static bool Requires(IUiFieldControl control) =>
        control.TakesAriaRequired && (control.PartOfRequired || UiRequired.Is(control.Bound));

    private Dictionary<string, string?> BuildAria()
    {
        var aria = new Dictionary<string, string?>(StringComparer.Ordinal);
        if (Required)
        {
            aria["required"] = "true";
        }

        if (Invalid)
        {
            aria["invalid"] = "true";
        }

        // Error first: it is the news. Only while there is one — a hidden message would still be read out.
        var scope = Wraps ? null : ComposedAround();
        var ownError = Wraps && _showValidation;
        string?[] describedBy =
        [
            Invalid && (ownError || scope?.HasError == true) ? UiFieldId.Error(ControlId) : null,
            _description is not null || scope?.HasDescription == true ? UiFieldId.Description(ControlId) : null,
            _descriptionTrailing is not null ? TrailingId : null,
        ];

        if (describedBy.Any(id => id is not null))
        {
            aria["describedby"] = string.Join(' ', describedBy.Where(id => id is not null));
        }

        return aria;
    }

    // The Ui.Field the call site wrote around this control — not one further out, around some other control.
    private UiFieldScope? ComposedAround() =>
        Context.Get<UiFieldScope>() is { } scope && string.Equals(scope.ControlId, ControlId, StringComparison.Ordinal)
            ? scope
            : null;

    // A message of its own, or the mark of a failure whose message is under another field.
    private static bool FormCallsInvalid(LambdaExpression? bound) =>
        bound is not null
        && EditContextScope.Current is { } form
        && form.IsInvalid(ExpressionAccessor.Parse(bound).Field);

    private readonly record struct Shorthand(
        string? Label,
        string? Description,
        string? DescriptionTrailing,
        string? Badge,
        string? Error,
        bool Invalid,
        bool ShowValidation);
}
