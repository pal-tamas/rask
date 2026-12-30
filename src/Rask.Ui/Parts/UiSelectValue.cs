namespace Rask;

/// <summary>shadcn's <c>SelectValue</c>: the words of what is chosen, or what is written in it.</summary>
public sealed partial class UiSelectValue : UiBlock
{
    /// <summary>Shown while nothing is chosen.</summary>
    public string? Placeholder { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var (picker, view, _) = PickerScope.Of("SelectValue");
        var words = view.Says ?? Placeholder ?? picker.Ask.Placeholder ?? RaskStrings.Get(RaskString.SelectChoose, "Choose...");
        return Span.Id(Id).Class(UiLook.SelectValue, Class).Style(Style).Aria(Aria)
            .Data(Pairs.With(Data, ("slot", "select-value"), Pairs.When(Children is null && !picker.Ask.Many, "rask-list-words", words)))[Children ?? [words]];
    }
}
