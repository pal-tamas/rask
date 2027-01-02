namespace Rask;

/// <summary>shadcn's <c>CommandGroup</c>: commands under a heading. It goes while none of them matches.</summary>
public sealed partial class UiCommandGroup : UiBlock
{
    private string? _own;

    /// <summary>The words over it.</summary>
    public string? Heading { get; set; }

    private string NameId => (_own ??= "ui-command-group-" + InstanceNumbers.Next().ToString(CultureInfo.InvariantCulture)) + "-name";

    private HTMLDivElement Group(HTMLDivElement group) => group.Aria(Pairs.Of(Pairs.When(Heading is not null, "labelledby", NameId)));

    private Component?[] Inside(IEnumerable<Component?> children) =>
        [Heading is null ? null : Markup.Div.Id(NameId).Attributes(("cmdk-group-heading", ""))[Heading], Markup.Fragment[children]];
}
