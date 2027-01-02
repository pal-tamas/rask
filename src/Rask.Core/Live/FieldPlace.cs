namespace Rask.Core.Live;

/// <summary>A typed field as it stands on the screen: the <paramref name="Number" />th of its component, within the keyed item it is drawn for.</summary>
/// <param name="In">The component that draws it.</param>
/// <param name="Item">The keyed item around it.</param>
/// <param name="Number">How many typed fields of that component and item stand before it.</param>
internal readonly record struct FieldPlace(Component In, HandlerItem Item, int Number)
{
    /// <summary>Whether <paramref name="other" /> is the same field of the screen.</summary>
    internal bool Is(FieldPlace other) => ReferenceEquals(In, other.In) && Number == other.Number && Item.Same(other.Item);
}
