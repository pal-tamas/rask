namespace Rask;

/// <summary>
///     shadcn's date picker as a button that opens a calendar. Inside <c>Ui.Field.Bind(…)</c> it takes the field's member, in place of the day that is typed:
///     <c>Ui.Field.Bind(() =&gt; r.Day)[Ui.DatePicker]</c>.
/// </summary>
public sealed partial class UiDatePicker : Component, IFieldControl
{
    /// <summary>Shown while no day is chosen.</summary>
    public string? Placeholder { get; set; }

    /// <summary>Classes for the button.</summary>
    public string? Class { get; set; }

    /// <summary>Its id.</summary>
    public string? Id { get; set; }

    /// <summary>Whether it can't be opened.</summary>
    public bool? Disabled { get; set; }

    string IFieldControl.ControlId => "";

    LambdaExpression? IFieldControl.Bound => null;

    bool IFieldControl.Locked => Disabled == true;

    Component IFieldControl.Over<T>(Expression<Func<T>> bind) => Ui.DatePicker.Bind(bind).Id(Id).Class(Class).Placeholder(Placeholder).Disabled(Disabled)[Children ?? []];

    /// <inheritdoc />
    protected override Component? Render() => Ui.DatePicker.Value((DateOnly?)null).Id(Id).Class(Class).Placeholder(Placeholder).Disabled(Disabled)[Children ?? []];
}
