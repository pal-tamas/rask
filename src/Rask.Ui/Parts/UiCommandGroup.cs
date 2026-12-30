namespace Rask;

/// <summary>shadcn's <c>CommandGroup</c>: commands under a heading. It goes while none of them matches.</summary>
public sealed partial class UiCommandGroup : UiBlock
{
    private string? _own;

    /// <summary>The words over it.</summary>
    public string? Heading { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var name = (_own ??= "ui-command-group-" + InstanceNumbers.Next().ToString(CultureInfo.InvariantCulture)) + "-name";
        return Box("command-group", UiLook.CommandGroup).Role("group").Aria(Pairs.With(Aria, Pairs.When(Heading is not null, "labelledby", name)))[
            Heading is null ? null : Div.Id(name).Attributes(("cmdk-group-heading", ""))[Heading],
            Markup.Fragment[Children ?? []]
        ];
    }
}
