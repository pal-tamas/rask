namespace Rask.Site.Frame;

/// <summary>The switch between light and dark. It works before the app is alive: the page's head carries what it does.</summary>
public sealed partial class ThemeButton : Component
{
    // D does it too: not while typing, not with a modifier held.
    private const string Does =
        "(function(){if(window.raskAppearanceKey)return;window.raskAppearanceKey=true;"
        + "function flip(){if(window.Rask)window.Rask.dark=!window.Rask.dark;}"
        + "document.addEventListener('click',function(e){if(e.target.closest&&e.target.closest('[data-appearance-toggle]'))flip();});"
        + "document.addEventListener('keydown',function(e){var t=e.target;"
        + "if(e.key!=='d'||e.metaKey||e.ctrlKey||e.altKey||e.repeat)return;"
        + "if(t&&(t.isContentEditable||/^(INPUT|TEXTAREA|SELECT)$/.test(t.tagName)))return;flip();});})();";

    /// <inheritdoc />
    protected override Component? HeadAssets => Script[Raw.Value(Does)];

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Button.Ghost.Icon.Data("appearance-toggle", "").Aria(("label", "Toggle dark mode"), ("keyshortcuts", "D"))[
            Lucide.Moon.Class("dark:hidden"), Lucide.Sun.Class("hidden dark:block")];
}
