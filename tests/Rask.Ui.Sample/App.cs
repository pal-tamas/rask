namespace Parcels;

public sealed partial class App : Component
{
    protected override Component? HeadAssets => [Title["Parcels"], Meta.Name("viewport").Content("width=device-width, initial-scale=1")];

    protected override Component? Render() => [Router, LeaveQuestion, ConfirmQuestion, Ui.Toaster];
}

[Route("/")]
public sealed partial class HomePage : Component
{
    protected override Component? Render() => Main.Class("p-8")[Ui.Button.Href(Routes.SendersPage())[Words.Senders, Lucide.ArrowRight], Ui.Button.Outline.Href(Routes.MenuInPage())["Menu"]];
}
