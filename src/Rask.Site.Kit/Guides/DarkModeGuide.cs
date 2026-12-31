namespace Rask.Site.Kit;

/// <remarks>
///     <para><b>Light, dark or system</b></para>
///     <para>
///         The app's host writes <c>AppearanceScript</c> at the top of every page. It puts <c>dark</c> on <c>&lt;html&gt;</c> before the first paint, so a
///         dark page starts dark.
///         <c>Rask.appearance</c> is <c>light</c>, <c>dark</c> or <c>system</c>. System is where it starts: it follows the reader's machine while the page is
///         open. A choice is kept in the browser, and the site's other tabs take it over.
///     </para>
///     <para><b>One button</b></para>
///     <para><c>Rask.dark</c> says whether the page is dark now, so a button that turns it is one attribute, and answers before the page is live.</para>
///     <code><![CDATA[
/// Ui.Button.Ghost.Icon.Aria("label", "Toggle dark mode").Attributes(("onclick", "Rask.dark = !Rask.dark"))[Lucide.Moon]
///     ]]></code>
/// </remarks>
public partial class DarkModeGuide;
