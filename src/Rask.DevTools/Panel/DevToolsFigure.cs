using Rask.Core;

namespace Rask.DevTools.Panel;

/// <summary>One figure at the head of a tab: what it counts, and the number.</summary>
/// <remarks>A small card, as shadcn's dashboard has one: what it counts over the number.</remarks>
internal sealed partial class DevToolsFigure : Component
{
    /// <summary>What the figure counts.</summary>
    public required string Label { get; set; }

    /// <summary>The number, formatted.</summary>
    public string? Value { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Card.Sm[
            Ui.CardHeader[
                Ui.CardDescription.Class("truncate")[Label],
                Ui.CardTitle.Class("text-lg tabular-nums")[Value]
            ]
        ];
}
