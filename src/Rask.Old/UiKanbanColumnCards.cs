namespace Rask.Old;

/// <summary>
///     The cards of a <see cref="UiKanbanColumn" />, one under the other: Flux's <c>flux:kanban.column.cards</c>.
/// </summary>
public sealed partial class UiKanbanColumnCards : UiElement
{
    private static readonly UiPartMarker Marker = new("ui-kanban-column-cards");

    /// <inheritdoc />
    protected override string TagName => "div";

    /// <inheritdoc />
    protected override string? ResolveClass() => UiClass.Compose("[:where(&)]:flex flex-col [:where(&)]:gap-2 [:where(&)]:px-2 [:where(&)]:pb-2", Class);

    /// <inheritdoc />
    private protected override IReadOnlyDictionary<string, string?> ResolveData() => Marker.With(Data);
}
