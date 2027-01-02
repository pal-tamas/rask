namespace Rask.Dashboard.Pages;

/// <summary>What is asked before something that can't be taken back: answered before anything else on the page is.</summary>
internal sealed partial class DashboardQuestion : Component
{
    /// <summary>The question.</summary>
    public new required string Title { get; set; }

    /// <summary>What comes of it.</summary>
    public string? Detail { get; set; }

    /// <summary>Runs on yes.</summary>
    public Callback OnYes { get; set; }

    /// <summary>Runs on every other way out of the question.</summary>
    public Callback OnNo { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.AlertDialog.OnClose(() => OnNo.Invoke().AsTask())[
            Ui.AlertDialogHeader[
                Ui.AlertDialogTitle[Title],
                Detail is null ? null : Ui.AlertDialogDescription[Detail]
            ],
            Ui.AlertDialogFooter[
                Ui.AlertDialogCancel["Cancel"],
                Ui.AlertDialogAction.Destructive.OnClick(() => OnYes.Invoke().AsTask())["Confirm"]
            ]
        ];
}
