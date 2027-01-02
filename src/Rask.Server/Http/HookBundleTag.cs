using System.Buffers;
using System.Collections.Frozen;
using System.Text;

namespace Rask.Server.Http;

/// <summary>
///     Writes the behaviour hooks' <c>&lt;script&gt;</c>s into a first response whose page asks for them.
/// </summary>
/// <remarks>
///     <para>
///         The hooks are scripts the runtime loads on demand (<c>rask-hook-loader.ts</c>), which for a page that
///         arrives already carrying a hooked attribute would mean a round trip after the runtime ran: a dialog
///         rendered open promoted late, a remembered checkbox corrected late. The server knows what it rendered,
///         so it says so, and the browser fetches the scripts side by side and runs them back to back, as when
///         they were one: <c>rask-hooks.js</c>, and the script of each component drawn that has one of its own.
///     </para>
///     <para>
///         Only ever a saving. A page this misses still loads them, from the runtime; a page this matches
///         by accident (the word in its text) downloads a script it did not need. The tag carries
///         <c>data-rask-managed</c>, so the frame walk does not count it and the morph does not remove it, and it
///         is written into the FIRST response only: the body the session diffs against never contains it.
///     </para>
/// </remarks>
internal static class HookBundleTag
{
    private const string BodyClose = "</body>";

    /// <summary>
    ///     Every hook script and the attributes that ask for it, as they appear in rendered markup, in the order the
    ///     scripts run in. The same table as <c>HOOKS</c> in <c>rask-hook-table.ts</c>; <c>HookBundleContractTests</c>
    ///     holds the two together. The first, unnamed, is <c>rask-hooks.js</c>, which the others lean on.
    /// </summary>
    internal static readonly (string Name, string[] Attributes)[] Scripts =
    [
        ("",
        [
            "data-rask-tooltip", "data-rask-hover",
            "data-rask-modal", "data-rask-modal-open",
            "data-rask-lock",
            "data-rask-menu-pointer", "data-rask-safe-area",
            "data-rask-copy", "data-rask-clear", "data-rask-clear-keys", "data-rask-focus", "data-rask-view",
            "data-rask-big-step",
            "data-rask-contain-keys", "data-rask-listbox-button", "data-rask-roving",
            "data-rask-focus-follows", "data-rask-press-keeps-focus", "data-rask-reveal-focus",
            "data-rask-toggle",
            "data-rask-requires",
            "data-rask-dismiss-scope", "data-rask-stack", "data-rask-escape",
            "data-rask-persist", "data-rask-uncheck-on-navigate",
            "data-rask-scroll-to",
            "data-rask-switch",
            "data-rask-submit-keys",
            "data-rask-grow",
            "data-rask-lazy",
            "popover", "commandfor", "aria-activedescendant", "role",
        ]),
        ("disclosure", ["data-rask-disclosure"]),
        ("plot", ["data-rask-plot", "data-rask-measure"]),
        ("otp", ["data-rask-otp"]),
        ("segments", ["data-rask-segments"]),
        ("leave", ["data-rask-confirm-leave"]),
        ("confirm-dialog", ["data-rask-confirm-dialog"]),
        ("carousel", ["data-rask-carousel", "data-rask-carousel-controls"]),
        ("command", ["data-rask-command"]),
        ("time-list", ["data-rask-time-list"]),
        ("phone", ["data-rask-phone"]),
        ("list", ["data-rask-list"]),
        ("own-pick", ["data-rask-list-own"]),
        ("color", ["data-rask-color", "data-rask-drag"]),
        ("calendar", ["data-rask-calendar"]),
        ("skeleton", ["data-rask-skeleton"]),
        ("scroll-edges", ["data-rask-scroll-edges"]),
        ("nav-spy", ["data-rask-nav-spy"]),
        ("virtual", ["data-rask-virtual"]),
        ("bar", ["data-rask-bar"]),
        ("pressed", ["data-rask-pressed"]),
        ("slider", ["data-rask-slider"]),
        ("sidebar", ["data-rask-sidebar"]),
        ("indeterminate", ["data-rask-indeterminate"]),
        ("resizable", ["data-rask-resizable"]),
        ("slides", ["data-rask-slides"]),
        ("mask", ["data-rask-mask"]),
        ("money", ["data-rask-mask-money"]),
        ("toaster", ["data-rask-toaster"]),
        ("drawer", ["data-rask-drawer"]),
        ("navigation", ["data-rask-navigation"]),
        ("messages", ["data-rask-messages"]),
        ("questionnaire", ["data-rask-questionnaire"]),
        ("chart", ["data-rask-chart"]),
        ("dropzone", ["data-rask-dropzone"]),
        ("shortcut", ["data-rask-shortcut"]),
        ("rows", []),
        // rask-hooks/alone/: no attribute's, and never written here. Named so that they are served.
        ("rtc", []),
        ("dev", []),
    ];

    private const long All = -1;

    // Which script, as its bit, each attribute asks for: its own, and the first, which every other leans on.
    private static readonly FrozenDictionary<string, long>.AlternateLookup<ReadOnlySpan<char>> Asked = Scripts
        .SelectMany((script, index) => script.Attributes.Select(name => KeyValuePair.Create(name, (1L << index) | 1)))
        .ToFrozenDictionary(StringComparer.Ordinal).GetAlternateLookup<ReadOnlySpan<char>>();

    // An attribute follows a space. The search finds where one of the names STARTS; whether it is that name and
    // not a longer one (data-rask-focus-trap is the runtime's own, not data-rask-focus) is settled at each hit.
    private static readonly SearchValues<string> AnyScript = StartsOf(Scripts);

    // Once the first is asked for, a page of a thousand menus is searched for the others only.
    private static readonly SearchValues<string> AnotherScript = StartsOf(Scripts[1..]);

    private static readonly SearchValues<char> NameCharacters = SearchValues.Create("abcdefghijklmnopqrstuvwxyz-");

    /// <summary>
    ///     <paramref name="html" /> with the tag of each script it asks for as the last things in <c>&lt;body&gt;</c>
    ///     — after the runtime's own, which is what they lean on; the same string when it asks for none.
    /// </summary>
    /// <param name="html">The page as it was rendered.</param>
    /// <param name="pathBase">The app's path base, or empty.</param>
    /// <param name="urls">Each script's URL under that base, with its version, in the order of <see cref="Scripts" />.</param>
    internal static string AddTo(string html, string pathBase, IReadOnlyList<string> urls)
    {
        var asked = AskedFor(html);
        // The LAST one: a </body> can appear inside a script's string.
        var bodyClose = asked == 0 ? -1 : html.LastIndexOf(BodyClose, StringComparison.Ordinal);
        if (bodyClose < 0)
        {
            return html;
        }

        var sent = new StringBuilder(html.Length + 256).Append(html, 0, bodyClose);
        for (var index = 0; index < Scripts.Length; index++)
        {
            if ((asked & (1L << index)) != 0)
            {
                sent.Append("<script src=\"").Append(System.Net.WebUtility.HtmlEncode(pathBase + urls[index]))
                    .Append("\" data-rask-hooks=\"").Append(Scripts[index].Name).Append("\" data-rask-managed></script>");
            }
        }

        return sent.Append(html, bodyClose, html.Length - bodyClose).ToString();
    }

    private static long AskedFor(ReadOnlySpan<char> html)
    {
        var asked = 0L;
        var every = All >>> (64 - Scripts.Length);
        while (asked != every && html.IndexOfAny(asked == 0 ? AnyScript : AnotherScript) is >= 0 and var at)
        {
            var rest = html[(at + 1)..];
            var length = rest.IndexOfAnyExcept(NameCharacters);
            var name = length < 0 ? rest : rest[..length];
            html = rest[name.Length..];

            // A role asks for a hook only when it is the switch role, which Enter toggles, a tablist, whose
            // tabs the arrow keys walk, or a menu, whose keys, pick and focus are the hooks'.
            if (Asked.TryGetValue(name, out var scripts) && (!name.SequenceEqual("role") || IsHookedRole(html)))
            {
                asked |= scripts;
            }
        }

        return asked;
    }

    private static SearchValues<string> StartsOf((string Name, string[] Attributes)[] scripts) =>
        SearchValues.Create([.. scripts.SelectMany(script => script.Attributes).Select(name => " " + name)], StringComparison.Ordinal);

    private static bool IsHookedRole(ReadOnlySpan<char> afterName) =>
        afterName.StartsWith("=\"switch\"", StringComparison.Ordinal)
        || afterName.StartsWith("=\"tablist\"", StringComparison.Ordinal)
        || afterName.StartsWith("=\"menu\"", StringComparison.Ordinal);
}
