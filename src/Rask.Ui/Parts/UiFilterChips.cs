namespace Rask;

/// <summary>
///     The filters in force of a list, each let go by its own press, and from two on a link that lets exactly those go: <c>Ui.FilterChips[Ui.Badge.Filter(Name)["Name"],
///     Ui.Badge.Filter(Company, Companies)["Company"]]</c>.
/// </summary>
/// <remarks>
///     The link keeps the order and every other member of the address and drops the page. A list of one filter needs its badge alone.
/// </remarks>
public sealed partial class UiFilterChips : UiBlock
{
    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    /// <inheritdoc />
    protected override Component? Render()
    {
        UiBadge[] held = [.. (Children ?? []).OfType<UiBadge>().Where(static badge => badge.InForce)];
        var clear = held.Length < 2 || KitAddress.Route is not { } route
            ? null
            : Ui.Button.Key("all").Ghost.Sm.Href(held.SelectMany(static badge => badge.Written).Aggregate(KitAddress.Without(route, held.Select(static badge => badge.Member!)), static (address, pair) => address.With(pair.Key, pair.Value)))[RaskStrings.Get(RaskString.FiltersClear, "Clear filters")];
        return Box("filter-chips", "ui-filter-chips")[[.. Children ?? [], clear]];
    }
}
