namespace Rask.Shadcn;

/// <summary>What a field tells the parts in it: which control is its, and what the form says of it.</summary>
internal sealed record FieldScope(string ControlId, LambdaExpression Bound, bool Invalid, bool Locked, bool Required, bool Described)
{
    internal static FieldScope? Here => Context.Get<FieldScope>();

    /// <summary>The field's scope for the control of <paramref name="id" />, not one further out.</summary>
    internal static FieldScope? For(string id) => Here is { } scope && scope.ControlId == id ? scope : null;

    internal string DescriptionId => ControlId + "-description";

    internal string ErrorId => ControlId + "-error";

    internal string? DescribedBy => (Invalid, Described) switch
    {
        (true, true) => ErrorId + " " + DescriptionId, (true, false) => ErrorId, (false, true) => DescriptionId, _ => null,
    };

    internal string? Message => Of(Bound, out var context, out var accessor) && context.GetValidationMessages(accessor.Field) is [var first, ..] ? first : null;

    internal static bool Of(LambdaExpression bound, out EditContext context, out ExpressionAccessor.Accessor accessor)
    {
        accessor = ExpressionAccessor.Parse(bound);
        context = Binding.ResolveBindingContext(accessor.Target)!;
        return context is not null;
    }

    internal static FieldScope From(IFieldControl control, bool described)
    {
        var bound = control.Bound!;
        var known = Of(bound, out var context, out var accessor);
        return new FieldScope(
            control.ControlId, bound, known && context.IsInvalid(accessor.Field), control.Locked || RaskValidation.IsReadOnly(accessor),
            RaskValidation.IsRequired(bound), described);
    }
}

/// <summary>A control a field can be around: bound by itself, or taking the field's own member.</summary>
internal interface IFieldControl
{
    string ControlId { get; }

    LambdaExpression? Bound { get; }

    bool Locked { get; }

    /// <summary>A checkbox, a switch: the control stands before its label, on one line.</summary>
    bool Beside => false;

    /// <summary>This control over the field's member, for one written with no Bind of its own.</summary>
    Component Over<T>(Expression<Func<T>> bind);
}
