using Rask.Core.Virtualization;

namespace Rask;

/// <summary>shadcn's <c>Combobox</c>: one row of many, found by typing. Inside <c>Ui.Field.Bind(…)</c> it takes the field's member.</summary>
public sealed partial class UiCombobox : Component, IFieldControl
{
    private IOffered? _items;

    /// <summary>Shown while nothing is chosen.</summary>
    public string? Placeholder { get; set; }

    /// <summary>Whether it can't be opened.</summary>
    public bool? Disabled { get; set; }

    /// <summary>The rows, searched and paged where they are kept: <c>Company.Choices(c =&gt; c.Name)</c>.</summary>
    /// <param name="source">Where the rows come from.</param>
    /// <typeparam name="TKey">The type of a row's id.</typeparam>
    public UiCombobox Items<TKey>(IChoiceSource<TKey> source)
    {
        _items = new Offered<TKey>(source);
        BuilderRuntime.MarkChanged(this);
        return this;
    }

    string IFieldControl.ControlId => "";

    LambdaExpression? IFieldControl.Bound => null;

    bool IFieldControl.Locked => Disabled == true;

    Component IFieldControl.Over<T>(Expression<Func<T>> bind) => Ui.Combobox.Bind(bind).Placeholder(Placeholder).Disabled(Disabled).Offer(_items);
}
