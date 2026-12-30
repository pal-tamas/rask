namespace Rask.Shadcn;

/// <summary>shadcn's <c>RadioGroupItem</c>: one of the group. Its words are a label's, by its <c>Id</c>.</summary>
/// <remarks>The browser's own radio, so the arrows, the label and the form are the platform's.</remarks>
public sealed partial class UiRadioGroupItem : UiBlock
{
    /// <summary>What is chosen with it.</summary>
    public object? Value { get; set; }

    /// <summary>Whether it can't be chosen.</summary>
    public bool? Disabled { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    /// <inheritdoc />
    protected override Component? Render()
    {
        var group = RadioScope.Here;
        var posts = Value is null ? "" : Convert.ToString(Value, CultureInfo.InvariantCulture) ?? "";
        var radio = Input.Value(posts).Type(InputType.Radio).Role("radio").Id(Id).Name(group?.Name).Class(Look.RadioGroupItem, Class).Checked(group?.Chosen is { } chosen && Equals(chosen, Value))
            .Disabled(Disabled == true || group?.Disabled == true).Data(Pairs.With(Data, ("slot", "radio-group-item"))).Aria(Pairs.With(Aria, Pairs.When(group?.Invalid == true, "invalid", "true")));
        return group?.Choose is { } choose
            ? radio.OnChange(new Callback<string>(OfferedGuard.One(_ => choose(Value), OfferedOptions.Choice("radio", group.Name, Disabled == true || group.Disabled, posts))))
            : radio;
    }
}
