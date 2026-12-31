namespace Rask.Core.Live;

/// <summary>
///     Writes the pages of a WebAssembly app as finished HTML when it is published. A visitor reads the page at once, and a search
///     engine finds it, before the app has loaded.
/// </summary>
/// <remarks>
///     <para>Two lines in the project file turn it on. The second gives the site its <c>sitemap.xml</c> and <c>robots.txt</c>:</para>
///     <code lang="xml">
/// &lt;PropertyGroup&gt;
///   &lt;RaskPrerender&gt;true&lt;/RaskPrerender&gt;
///   &lt;RaskSiteUrl&gt;https://shop.example.com&lt;/RaskSiteUrl&gt;
/// &lt;/PropertyGroup&gt;
///     </code>
///     <para>
///         <c>dotnet publish</c> then writes a file for each page whose address is fixed, with what its <c>OnMount</c> loads. For an
///         address with a part that varies, this interface names the ones there are. A page is written once for each language, when the
///         <see href="https://rask.sh/docs/guides/url-per-language/">languages are in the address</see>.
///     </para>
///     <para>
///         The publish names what it left out: an address nobody spelled out, a page that threw or did not finish in 30 seconds. Those work
///         as before once the app has loaded, through <c>404.html</c>, which a static host serves for an address it has no file for.
///         The sitemap leaves out a page with <c>noindex</c> and one whose canonical address is another, and takes the date of a page's
///         last change from its <c>article:modified_time</c>.
///     </para>
///     <para><b>Before the app has loaded</b></para>
///     <para>
///         The page can be read, and a link goes where it says, but a button does nothing yet. Until then <c>html</c> has the attribute
///         <c>data-rask-prerendered</c>, for a style that says so.
///     </para>
///     <para><b>A page that never starts the app</b></para>
///     <para>
///         A page of words, pictures and links is finished as it is written, so its visitor downloads no .NET. The publish decides it page by
///         page and prints how many there are, with what keeps the others live: a handler, a <c>Query</c>, an <c>OnMount</c> or another
///         such method, a service of yours, the time from <c>Clock</c>. It cannot see <c>DateTime.Now</c> or <c>Random</c>, which would stay
///         as they were at the publish: take <c>Clock</c>, or set the value in <c>OnMount</c>.
///     </para>
///     <para>
///         Its copy buttons, dialogs, menus and tooltips work, for they are the browser's. A service worker keeps the app for offline from
///         the first page that starts it.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         A page that asks the browser for something while it is drawn. There is no browser when it is published, so it throws and is not
///         written: ask in <c>OnFirstRender</c>.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using Rask.Core.Live;
///
/// public sealed class ArticlePaths : IPrerenderPaths
/// {
///     public IEnumerable<string> Paths() => ["/articles/harbour", "/articles/lighthouse"];
/// }
///     ]]></code>
///     <code lang="cs">
/// // Program.cs
/// host.Services.AddSingleton&lt;IPrerenderPaths, ArticlePaths&gt;();
///     </code>
/// </example>
/// <page address="prerendering" description="Write the pages of a C# WebAssembly app as finished HTML at publish, with sitemap.xml and robots.txt, so visitors and search engines read them at once." title="Pages written at publish" group="Browser &amp; devices" order="3" steps="none" search="Prerender a C# WebAssembly app to HTML" />
public interface IPrerenderPaths
{
    /// <summary>The paths to render, rooted and without a <c>PathBase</c>.</summary>
    IEnumerable<string> Paths();
}
