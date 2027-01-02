namespace Rask.Dashboard.Pages;

/// <summary>What a panel says when it has nothing to show: a heading, and a line on how something gets there.</summary>
/// <remarks>Flux has no empty state of its own, so it is Flux's heading and text, centred in the space the rows would take.</remarks>
internal sealed partial class DashboardEmpty : Component
{
    public new required string Title { get; set; }

    public string? Detail { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Empty.Class("border")[
            Ui.EmptyHeader[
                Ui.EmptyTitle[Title],
                Detail is null ? null : Ui.EmptyDescription[Detail]
            ]
        ];
}
