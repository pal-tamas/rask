namespace Rask.Core.Components;

/// <summary>
///     Light, dark or the system's: puts a <c>dark</c> class on <c>&lt;html&gt;</c> before the first paint, from what the reader chose. An app's host
///     writes it at the top of every page, so nothing is left to write but the control. The browser's own parts follow: its scrollbars, a date
///     field's calendar (<c>color-scheme</c>).
/// </summary>
/// <remarks>
///     <para>
///     Two properties in the browser. <c>Rask.appearance</c> gets or sets <c>'light' | 'dark' | 'system'</c>. <c>Rask.dark</c> gets or sets whether
///     the page is dark now. A control sets one with no C# handler, so it answers before the page is live:
///     </para>
///     <code>
///     Button.Aria("label", "Toggle dark mode").Attributes(("onclick", "Rask.dark = !Rask.dark"))["Dark"]
///     </code>
///     <para>
///     System is where it starts, and is stored as no key: it follows <c>prefers-color-scheme</c> while the page is open. A choice is kept in
///     <c>localStorage</c> for the app's pages, and its other open tabs take it over. Only the words <c>light</c> and <c>dark</c> are a choice.
///     </para>
///     <para>
///     Write it in the root component's head assets only to give it a key of its own, or in a document no Rask host writes. It goes before the
///     stylesheets, or a dark page flashes light:
///     </para>
///     <code>
///     protected override Component? HeadAssets => [Title["Shop"], AppearanceScript.StorageKey("shop.appearance")];
///     </code>
/// </remarks>
public sealed partial class AppearanceScript : Component
{
    /// <summary>
    /// The <c>localStorage</c> key the appearance is kept under. Defaults to <c>rask.appearance</c>.
    /// </summary>
    /// <remarks>
    /// Set it only when two apps share an origin and should not share an appearance.
    /// Restricted to letters, digits and <c>- _ . :</c>, because it is written into a script.
    /// </remarks>
    public string StorageKey { get; set; } = "rask.appearance";

    /// <summary>
    /// The attribute that marks the script, so a document's head holds one however many places write it: the
    /// head keeps the LAST script carrying it (the app's own, with its key), where the host wrote the first.
    /// </summary>
    internal const string Marker = "data-rask-appearance";

    /// <inheritdoc />
    protected override Component? Render() =>
        Script.Attributes((Marker, ""))[Raw.Value(Js(StorageKey))];

    internal static string Js(string storageKey) =>
        "(function(){var d=document.documentElement,K='" + Checked(storageKey) + "'," +
        "M=window.matchMedia('(prefers-color-scheme: dark)'),A=read();" +
        "function ok(v){return v==='light'||v==='dark';}" +
        "function read(){try{var v=localStorage.getItem(K);return ok(v)?v:'system';}" +
        "catch(e){return 'system';}}" +
        "function dark(){return A==='dark'||(A==='system'&&M.matches);}" +
        "function apply(){var on=dark();d.classList.toggle('dark',on);d.style.colorScheme=on?'dark':'light';}" +
        "function set(v){A=ok(v)?v:'system';" +
        "try{if(A==='system')localStorage.removeItem(K);else localStorage.setItem(K,A);}catch(e){}" +
        "apply();}" +
        "apply();" +
        "var R=window.Rask=window.Rask||{};" +
        "Object.defineProperty(R,'appearance',{configurable:true,get:function(){return A;},set:set});" +
        "Object.defineProperty(R,'dark',{configurable:true,get:dark," +
        "set:function(on){set(on?'dark':'light');}});" +
        "M.addEventListener('change',apply);" +
        "window.addEventListener('storage',function(e){if(e.key===K||e.key===null){A=read();apply();}});" +
        "var prev=window.raskAfterMorph;" +
        "window.raskAfterMorph=function(){apply();if(typeof prev==='function')prev();};})();";

    // The script is emitted through Raw, which is verbatim: a key carrying a quote would be executable
    // script in the head of every page. An allowlist, because a storage key needs none of those characters.
    private static string Checked(string key)
    {
        if (key.Length == 0 || key.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.' or ':')))
        {
            throw new ArgumentException(
                $"'{key}' is not usable as a storage key: it is written into a script in the document "
                + "head, so it is restricted to letters, digits and - _ . :",
                nameof(key));
        }

        return key;
    }
}
