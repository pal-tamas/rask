namespace Rask.Dashboard.Pages;

/// <summary>
/// The notice a panel shows while its poll loop is parked, with the button that resumes it. Renders
/// nothing when the loop is running.
/// </summary>
internal sealed partial class DashboardParked : Component
{
    public bool Parked { get; set; }

    public Callback Resume { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Parked
            ? Ui.Alert.Role("status")[
                Lucide.CirclePause,
                Ui.AlertTitle["Live updates paused to keep the database free."],
                Ui.AlertAction[Ui.Button.Outline.Xs.OnClick(ResumeAsync)["Resume"]]
            ]
            : null;

    private Task ResumeAsync() => Resume.Invoke().AsTask();
}
