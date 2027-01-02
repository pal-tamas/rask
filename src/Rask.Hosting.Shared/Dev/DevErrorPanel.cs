using System.Buffers;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Rask.Hosting.Shared;

/// <summary>
///     The development error panel's markup: the corner panel that says what broke, <em>over</em> the running app.
/// </summary>
/// <remarks>
///     <para>
///         The one source of the panel. Rask.Core renders it for a fault the app survived (the payload's
///         <c>devError</c>), and <c>rask dev</c>'s status endpoint renders it for a build that no longer compiles
///         — the case where no app is left to render anything. Source-linked (pure BCL) into both, so the two
///         panels cannot drift. The browser only inserts it, counts repeats, and wires Stack and Dismiss
///         (<c>rask-hooks/alone/lib/dev-error.ts</c>).
///     </para>
///     <para>
///         Every string from the app is HTML-encoded here: an exception message can carry anything a user typed,
///         and the browser parses this markup. A stack frame or compiler error that names a file on this machine
///         becomes a link that opens it in VS Code at that line.
///     </para>
/// </remarks>
internal static partial class DevErrorPanel
{
    // What encodeURI leaves alone, minus `#` and `?`: either would end the path early, so both are escaped.
    private static readonly SearchValues<char> _keptInHref =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789;,/:@&=+$-_.!~*'()");

    private const string Styles =
        ".rask-deverr{position:fixed;left:12px;right:12px;bottom:12px;max-width:760px;margin:0 auto;" +
        "z-index:2147483646;font:13px/1.5 ui-monospace,SFMono-Regular,Menlo,Consolas,monospace;" +
        "background:#1b1114;color:#ffe9ec;border:1px solid #7f1d2b;border-radius:10px;" +
        "box-shadow:0 12px 40px rgba(0,0,0,.45);overflow:hidden;}" +
        ".rask-deverr[hidden]{display:none;}" +
        ".rask-deverr__bar{display:flex;align-items:center;gap:10px;padding:10px 12px;" +
        "background:#7f1d2b;color:#fff;}" +
        ".rask-deverr__kind{font-weight:600;letter-spacing:.02em;}" +
        ".rask-deverr__count{background:rgba(255,255,255,.22);border-radius:999px;padding:1px 8px;" +
        "font-size:11px;}" +
        ".rask-deverr__spacer{flex:1;}" +
        ".rask-deverr__btn{border:1px solid rgba(255,255,255,.45);background:rgba(255,255,255,.12);" +
        "color:#fff;border-radius:6px;padding:3px 10px;font:inherit;font-size:12px;cursor:pointer;}" +
        ".rask-deverr__btn:hover{background:rgba(255,255,255,.24);}" +
        ".rask-deverr__body{padding:12px;}" +
        ".rask-deverr__title{font-weight:600;margin:0 0 4px;}" +
        ".rask-deverr__msg{margin:0 0 10px;white-space:pre-wrap;word-break:break-word;}" +
        ".rask-deverr__detail{margin:0;max-height:38vh;overflow:auto;white-space:pre-wrap;" +
        "word-break:break-word;font-size:12px;color:#f0b8c0;background:#140c0e;border-radius:6px;" +
        "padding:10px;}" +
        ".rask-deverr__detail[hidden]{display:none;}" +
        ".rask-deverr__src{color:#ffd7dd;text-decoration:underline;text-underline-offset:2px;}" +
        ".rask-deverr__src:hover{color:#fff;}";

    /// <summary>The panel's heading for a kind: whether to look at the last click, the last hook or the last save.</summary>
    internal static string Heading(string kind) => kind switch
    {
        "handler" => "Unhandled exception in an event handler",
        "lifecycle" => "Unhandled exception in an async lifecycle hook",
        "build" => "Build failed",
        _ => "Unhandled exception",
    };

    /// <summary>The panel's markup, every app string encoded.</summary>
    /// <param name="kind"><c>"handler"</c>, <c>"lifecycle"</c> or <c>"build"</c>; stamped as <c>data-rask-dev-error</c>.</param>
    /// <param name="title">The exception type name, or the build's summary line.</param>
    /// <param name="message">The exception message, or the first compiler error.</param>
    /// <param name="detail">The stack trace or the full error list, one line each.</param>
    internal static string Html(string kind, string title, string message, string detail)
    {
        var html = new StringBuilder(Styles.Length + (detail.Length * 2) + 1024);

        // data-rask-managed keeps the morph from trimming a node the server never rendered, the contract the
        // reconnect overlay relies on as well. The styles ride inside, so the panel is one fragment.
        html.Append("<div class=\"rask-deverr\" data-rask-managed data-rask-dev-error=\"").Append(Encode(kind))
            .Append("\" role=\"alert\"><style>").Append(Styles).Append("</style>")
            .Append("<div class=\"rask-deverr__bar\"><span class=\"rask-deverr__kind\">").Append(Encode(Heading(kind)))
            .Append("</span><span class=\"rask-deverr__count\" hidden></span><span class=\"rask-deverr__spacer\"></span>")
            .Append("<button type=\"button\" class=\"rask-deverr__btn\" data-rask-dev-error-stack>Stack</button>")
            .Append("<button type=\"button\" class=\"rask-deverr__btn\" data-rask-dev-error-dismiss>Dismiss</button></div>")
            .Append("<div class=\"rask-deverr__body\"><p class=\"rask-deverr__title\">").Append(Encode(title))
            .Append("</p><p class=\"rask-deverr__msg\">").Append(Encode(message))
            // Collapsed on arrival: the message is what is read first, and a stack that opened itself would cover
            // the app this panel exists to keep visible. The newline after <pre> is the one the HTML parser drops,
            // so a detail that starts with a newline keeps it.
            .Append("</p><pre class=\"rask-deverr__detail\" hidden>\n");
        AppendDetail(html, detail);
        return html.Append("</pre></div></div>").ToString();
    }

    /// <summary>
    ///     <c>vscode://file/&lt;absolute path&gt;:&lt;line&gt;[:&lt;column&gt;]</c>. Backslashes become slashes, a POSIX
    ///     path keeps exactly one leading slash after <c>file</c>, and the path is percent-encoded as
    ///     <c>encodeURI</c> would, with <c>#</c> and <c>?</c> escaped as well.
    /// </summary>
    internal static string EditorHref(string path, string line, string? column)
    {
        var normalized = path.Replace('\\', '/');
        if (!normalized.StartsWith('/'))
        {
            normalized = "/" + normalized;
        }

        var href = new StringBuilder("vscode://file", normalized.Length + 32);
        foreach (var b in Encoding.UTF8.GetBytes(normalized))
        {
            if (b < 0x80 && _keptInHref.Contains((char)b))
            {
                href.Append((char)b);
            }
            else
            {
                href.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        href.Append(':').Append(line);
        if (!string.IsNullOrEmpty(column))
        {
            href.Append(':').Append(column);
        }

        return href.ToString();
    }

    // One line at a time, so each can carry its own link.
    private static void AppendDetail(StringBuilder html, string detail)
    {
        var lines = detail.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                html.Append('\n');
            }

            AppendDetailLine(html, lines[i]);
        }
    }

    // Two shapes name a file:
    //
    //     at Shop.Cart.Add() in /Users/me/Shop/Features/Cart.cs:line 42          (.NET stack frame)
    //     /Users/me/Shop/Features/Cart.cs(42,13): error CS0103: The name …      (MSBuild diagnostic)
    //
    // Only ABSOLUTE paths are linked: a relative one has no root to open it against, and guessing one would open
    // the wrong file. Deterministic build paths (`/_/src/…`, what a Release package's pdb records) name no file that
    // exists here, so the framework's own frames stay plain text.
    private static void AppendDetailLine(StringBuilder html, string line)
    {
        var frame = Frame().Match(line);
        if (frame.Success && !IsDeterministicPath(frame.Groups["path"].Value))
        {
            var path = frame.Groups["path"].Value;
            var number = frame.Groups["line"].Value;
            html.Append(Encode(frame.Groups["lead"].Value));
            AppendSourceLink(html, EditorHref(path, number, column: null), path + ":line " + number);
            return;
        }

        var build = Build().Match(line);
        if (build.Success && !IsDeterministicPath(build.Groups["path"].Value))
        {
            var path = build.Groups["path"].Value;
            var number = build.Groups["line"].Value;
            var column = build.Groups["column"].Value;
            AppendSourceLink(html, EditorHref(path, number, column), path + "(" + number + "," + column + ")");
            html.Append(Encode(build.Groups["rest"].Value));
            return;
        }

        html.Append(Encode(line));
    }

    private static void AppendSourceLink(StringBuilder html, string href, string label) =>
        html.Append("<a class=\"rask-deverr__src\" href=\"").Append(Encode(href))
            .Append("\" title=\"Open in VS Code\">").Append(Encode(label)).Append("</a>");

    private static bool IsDeterministicPath(string path) =>
        path.StartsWith("/_/", StringComparison.Ordinal) || path.StartsWith("\\_\\", StringComparison.Ordinal);

    private static string Encode(string value) => WebUtility.HtmlEncode(value);

    // Anchored, applied to one line of a detail Rask.Core caps at 8 KB: one lazy split per line, so no timeout to
    // fail the payload over (a timeout throwing here would lose the fault it was reporting).
    [GeneratedRegex(@"^(?<lead>.*? in )(?<path>(?:[A-Za-z]:[\\/]|\/)[^:]*?):line (?<line>\d+)\s*$",
        RegexOptions.CultureInvariant, matchTimeoutMilliseconds: Timeout.Infinite)]
    private static partial Regex Frame();

    [GeneratedRegex(@"^(?<path>(?:[A-Za-z]:[\\/]|\/)[^(]*?)\((?<line>\d+),(?<column>\d+)\)(?<rest>:.*)$",
        RegexOptions.CultureInvariant, matchTimeoutMilliseconds: Timeout.Infinite)]
    private static partial Regex Build();
}
