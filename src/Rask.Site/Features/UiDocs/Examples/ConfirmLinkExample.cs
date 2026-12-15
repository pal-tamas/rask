namespace Rask.Site.Features.UiDocs.Examples;

// A link asks too, and a yes follows it: a string href as the browser follows any link. Here it only moves to #old-app,
// so the page stays where it is. Signing out is no link: a menu item runs User.SignOut(), one press, asking nothing.
public sealed partial class ConfirmLinkExample : Component
{
    protected override Component? Render() =>
        Ui.Dropdown[
            Ui.Button.Id("uc-account").IconTrailing(Ui.IconName.ChevronDown)["Rosa Vidal"],
            Ui.Menu[
                Ui.MenuItem.Icon(Ui.IconName.Cog6Tooth).Href("#settings")["Settings"],
                Ui.MenuSeparator,
                Ui.MenuItem.Icon(Ui.IconName.ArrowTopRightOnSquare).Href("#old-app")
                    .Confirm("Leave for the old app? It keeps nothing you change here.", heading: "Old app")["Old app"]
            ]
        ];
}
