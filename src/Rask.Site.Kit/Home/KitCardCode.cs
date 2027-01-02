namespace Rask.Site.Kit;

/// <summary>A card over its code.</summary>
public sealed partial class KitCardCode : Component
{
    /// <summary>What a link goes to it by.</summary>
    public required string Name { get; set; }

    /// <summary>What draws it.</summary>
    public required string Code { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Div.Id(Name).Class("scroll-mt-20 overflow-hidden rounded-xl border")[
            Div.Class("flex items-center justify-center bg-muted p-6 sm:p-10")[Div.Class("w-full max-w-sm **:data-[slot=card]:w-full")[Children ?? []]],
            CodePane.Source(Code).IsUnder()];
}
