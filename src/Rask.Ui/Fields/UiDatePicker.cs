namespace Rask;

/// <summary>shadcn's date picker: a button that opens a calendar. Inside <c>Ui.Field.Bind(…)</c> it takes the field's member.</summary>
public sealed partial class UiDatePicker : Component, IFieldControl
{
    /// <summary>Shown while no day is chosen.</summary>
    public string? Placeholder { get; set; }

    /// <summary>Whether it can't be opened.</summary>
    public bool? Disabled { get; set; }

    string IFieldControl.ControlId => "";

    LambdaExpression? IFieldControl.Bound => null;

    bool IFieldControl.Locked => Disabled == true;

    Component IFieldControl.Over<T>(Expression<Func<T>> bind) => Ui.DatePicker.Bind(bind).Placeholder(Placeholder).Disabled(Disabled);
}
