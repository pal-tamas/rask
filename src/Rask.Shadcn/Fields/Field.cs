using System.Globalization;

namespace Rask.Shadcn;

/// <remarks>
///     Around a bound control the field does the rest: the label names it and carries the required mark, the form's refusal stands under it, and
///     a field that is refused, disabled or not this reader's to change is drawn so. A part you write is the one that is drawn.
/// </remarks>
public sealed partial class UiField
{
    private FieldScope? _scope;
    private Component?[] _written = [];

    private void Wire()
    {
        _written = [.. Children is ArraySegment<Component?> segment ? segment.Array! : Children ?? []];
        Component?[] all = [.. _written.SelectMany(static c => c is UiFieldContent ? [c, .. c.Children ?? []] : new[] { c })];
        _scope = all.OfType<IFieldControl>().FirstOrDefault(static c => c.Bound is not null) is { } control
            ? FieldScope.From(control, all.Any(static c => c is UiFieldDescription))
            : null;
    }

    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        Wire();
        if (_scope?.Invalid == true)
        {
            data["invalid"] = "true";
        }

        if (_scope?.Locked == true)
        {
            data["disabled"] = "true";
        }
    }

    /// <inheritdoc />
    protected override IDisposable? EnterChildrenScope()
    {
        if (Children is Component?[] written)
        {
            Children = new ArraySegment<Component?>(written);
        }

        return base.EnterChildrenScope();
    }

    /// <inheritdoc />
    protected override IEnumerable<Component?> RenderChildren()
    {
        Wire();
        if (_scope is not { } scope)
        {
            return _written;
        }

        var said = _written.Any(static c => c is UiFieldError || c is UiFieldContent && c.Children?.Any(static i => i is UiFieldError) == true);
        return [Context.Provide(scope)[said ? _written : [.. _written, Ui.FieldError]]];
    }
}

public sealed partial class UiFieldLabel
{
    /// <summary>The id of the control it names. In a field around a bound control, that one.</summary>
    public string? For { get; set; }

    private protected override string? PartId => FieldScope.Here is { } scope && For is null ? scope.ControlId + "-label" : null;

    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        // The red star is the sheet's (kit.css): a screen reader hears "required" from the control, not "Name star".
        if (FieldScope.Here is { Required: true } && For is null)
        {
            data["required"] = "";
        }
    }

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        if ((For ?? FieldScope.Here?.ControlId) is { } control)
        {
            AppendAttr(sb, "for", control);
        }
    }
}

public sealed partial class UiLabel
{
    /// <summary>The id of the control it names.</summary>
    public string? For { get; set; }

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        if (For is not null)
        {
            AppendAttr(sb, "for", For);
        }
    }
}

public sealed partial class UiFieldDescription
{
    private protected override string? PartId => FieldScope.Here?.DescriptionId;
}

/// <summary>shadcn's <c>FieldError</c>: your words, or, in a field around a bound control, what the form refuses it for. Nothing while there is nothing to say.</summary>
public sealed partial class UiFieldError : Component
{
    /// <summary>Classes for the message.</summary>
    public string? Class { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    /// <inheritdoc />
    protected override Component? Render()
    {
        Component?[] said = Children is { } own ? [.. own] : FieldScope.Here?.Message is { } message ? [message] : [];
        return said.Length == 0 ? null : Div.Id(FieldScope.Here?.ErrorId).Role("alert").Class(Look.FieldError, Class).Data("slot", "field-error")[said];
    }
}

/// <summary>shadcn's <c>FieldSeparator</c>: a line between groups, with a word on it or none.</summary>
public sealed partial class UiFieldSeparator : Component
{
    /// <summary>Classes for the line's box.</summary>
    public string? Class { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Div.Class(Look.FieldSeparator, Class).Data(("slot", "field-separator"), ("content", Children is null ? "false" : "true"))[
            Ui.Separator.Class(Look.FieldSeparatorSeparator),
            Children is null ? null : Span.Class(Look.FieldSeparatorContent).Data("slot", "field-separator-content")[Children]
        ];
}

/// <summary>
///     A field of one member, whole: <c>Ui.Field.Bind(() =&gt; order.Name)</c>. The label is the member's <c>[Display]</c> name, the control follows its type.
/// </summary>
/// <remarks>
///     What you write inside takes the place of what it would draw, part by part: <c>Ui.Field.Bind(() =&gt; order.Name)[Ui.Input.Autofocus()]</c> keeps the
///     label and the message. A control written inside has no <c>Bind</c> of its own. An id needs its rows:
///     <c>Ui.Field.Bind(() =&gt; order.Company)[Ui.Combobox.Items(Company.Choices(c =&gt; c.Name))]</c>.
/// </remarks>
/// <typeparam name="T">The member's type.</typeparam>
[RaskChainEntry("UiField")]
public sealed partial class UiBoundField<T> : Component
{
    /// <summary>The member.</summary>
    public required Expression<Func<T>> Bind { get; set; }

    /// <summary>Classes for the field.</summary>
    public string? Class { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var bound = ExpressionAccessor.Parse(Bind);
        if (RaskValidation.IsHidden(bound))
        {
            return null;
        }

        Component?[] written = [.. Children ?? []];
        var own = written.OfType<IFieldControl>().FirstOrDefault();
        var control = own is null ? Drawn(bound) : own.Bound is null ? own.Over(Bind) : (Component)own;
        var label = written.OfType<UiFieldLabel>().FirstOrDefault() ?? Ui.FieldLabel[DisplayNames.Of(Bind) ?? DisplayNames.Words(bound.Field.FieldName)];
        Component? description = written.OfType<UiFieldDescription>().FirstOrDefault()
            ?? (DisplayNames.DescriptionOf(Bind) is { } text ? Ui.FieldDescription[text] : null);
        Component? error = written.OfType<UiFieldError>().FirstOrDefault();
        var rest = written.Where(c => c is not (UiFieldLabel or UiFieldDescription or UiFieldError) && !ReferenceEquals(c, own));

        return control is IFieldControl { Beside: true }
            ? Ui.Field.Horizontal.Class(Class)[control, description is null ? label : Ui.FieldContent[label, description, error ?? Ui.FieldError], .. rest, description is null ? error : null]
            : Ui.Field.Class(Class)[label, control, .. rest, description, error];
    }

    private Component Drawn(ExpressionAccessor.Accessor bound)
    {
        var shape = RaskValidation.ShapeOf(bound);
        var type = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        return shape?.Kind switch
        {
            FieldKind.Id => throw NoRows(),
            _ when shape?.Kind == FieldKind.Choice || type.IsEnum => Ui.Select.Bind(Bind),
            _ when type == typeof(bool) => Ui.Checkbox.Bind(Bind),
            _ when type == typeof(DateOnly) || type == typeof(DateTime) => Ui.DatePicker.Bind(Bind),
            _ when shape?.Hint == FieldHints.MultilineText => Ui.Textarea.Bind(Bind),
            _ when type.IsPrimitive || type == typeof(string) || type == typeof(decimal) || shape?.Kind is FieldKind.Text or FieldKind.Number or FieldKind.Integer => Ui.Input.Bind(Bind),
            _ => throw NoRows(),
        };
    }

    // At once, by name: an empty box would be found by the reader.
    private InvalidOperationException NoRows() =>
        new($"Ui.Field.Bind(() => ….{ExpressionAccessor.Parse(Bind).Field.FieldName}) holds a {typeof(T).Name}, which is picked from rows: write them inside, "
            + "[Ui.Combobox.Items(Company.Choices(c => c.Name))].");
}
