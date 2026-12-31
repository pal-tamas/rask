using System.Linq.Expressions;

namespace Parcels;

/// <summary>An app's own: what a list is narrowed by, handed to it and drawn in a sheet behind one button.</summary>
public sealed partial class Filters : Component
{
    protected override bool BypassRenderCache => true;

    protected override Component? Render() =>
        Ui.Sheet[
            Ui.SheetTrigger[Ui.Button.Outline["Filters"]],
            Ui.SheetContent[
                Ui.SheetHeader[Ui.SheetTitle["Filters"]],
                Ui.FieldGroup.Class("min-h-0 flex-1 overflow-y-auto px-4")[Children ?? []],
                Ui.SheetFooter[Ui.SheetClose[Ui.Button["Done"]]]]];
}

/// <summary>One of them, and the control it is chosen in where that is not its type's own.</summary>
public sealed partial class FilterBy<T> : Component
{
    private Func<Component>? _control;

    public required Expression<Func<T>> Bind { get; set; }

    public FilterBy<T> Items<TKey>(IChoiceSource<TKey> rows)
    {
        _control = () => Ui.Combobox.Bind(Bind).Items(rows);
        return this;
    }

    protected override bool BypassRenderCache => true;

    protected override Component? Render() => Ui.Field.Bind(Bind)[_control?.Invoke()];
}
