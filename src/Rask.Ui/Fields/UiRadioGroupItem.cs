namespace Rask;

/// <summary>shadcn's <c>RadioGroupItem</c>: one of the group. Its words are a label's, by its <c>Id</c>.</summary>
/// <remarks>
///     <para><b>Usage</b></para>
///     <para>The browser's own radio, so the arrows, the label and the form are the platform's.</para>
/// </remarks>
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
        var radio = Drawn(Input.Value(posts).Type(InputType.Radio).Id(Id).Name(group?.Name).Checked(group?.Chosen is { } chosen && Equals(chosen, Value))
            .Disabled(Disabled == true || group?.Disabled == true).Style(Style).Attributes(Attributes).Data(Data ?? Pairs.None).Aria(Pairs.With(Aria, Pairs.When(group?.Invalid == true, "invalid", "true"))), Class);
        return group?.Choose is { } choose
            ? radio.OnChange(new Callback<string>(OfferedGuard.One(_ => choose(Value), OfferedOptions.Choice("radio", group.Name, Disabled == true || group.Disabled, posts))))
            : radio;
    }
}
