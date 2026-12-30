using Rask.Core.Virtualization;

namespace Rask;

/// <summary>shadcn's <c>Select</c>: one of a few. Inside <c>Ui.Field.Bind(…)</c> it takes the field's member.</summary>
public sealed partial class UiSelect : Component, IFieldControl
{
    /// <summary>Shown while nothing is chosen.</summary>
    public string? Placeholder { get; set; }

    /// <summary>Whether it can't be opened.</summary>
    public bool? Disabled { get; set; }

    string IFieldControl.ControlId => "";

    LambdaExpression? IFieldControl.Bound => null;

    bool IFieldControl.Locked => Disabled == true;

    Component IFieldControl.Over<T>(Expression<Func<T>> bind) => Ui.Select.Bind(bind).Placeholder(Placeholder).Disabled(Disabled);
}
