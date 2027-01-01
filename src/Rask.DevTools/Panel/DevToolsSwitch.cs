using Rask.Core;

namespace Rask.DevTools.Panel;

/// <summary>A switch and its words in the row of a tab's controls.</summary>
internal sealed partial class DevToolsSwitch : Component
{
    /// <summary>What it switches.</summary>
    public required string Label { get; set; }

    /// <summary>Whether it is on.</summary>
    public bool? On { get; set; }

    /// <summary>Raised when it is switched.</summary>
    public Callback<bool> OnChange { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Label.Class("whitespace-nowrap")[
            Ui.Switch.Value(On ?? false).Sm.OnChange(OnChange),
            Label
        ];
}
