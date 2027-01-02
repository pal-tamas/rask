namespace Rask;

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
