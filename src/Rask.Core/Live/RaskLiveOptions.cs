namespace Rask.Core.Live;

/// <summary>
///     How a page of a server app stays live. The first answer is the whole page, ready to read; from then on every change is
///     sent as the few parts that differ.
/// </summary>
/// <remarks>
///     <para>
///         There is nothing to switch on. A click runs its handler on the server and the page follows; so does a page that changes by
///         itself, on a timer or when somebody else saved.
///     </para>
///     <list type="table">
///         <listheader><term>Moment</term><description>What happens</description></listheader>
///         <item><term>the first request</term><description>the server draws the page and waits for what <c>OnMount</c> and the queries on it load, at most a second: what isn't there yet is drawn as being read and follows. A search engine gets the finished page, for up to five seconds, <c>Rask:Server:QuiescenceTimeout</c></description></item>
///         <item><term>the page is open</term><description>it has a session on the server, over a WebSocket</description></item>
///         <item><term>a network that lets no WebSocket through</term><description>the page uses plain HTTP by itself</description></item>
///         <item><term>the page is closed</term><description>its session ends</description></item>
///     </list>
///     <para>
///         An open page takes memory. Where anybody can reach the app, set <c>Rask:Live:MaxSessions</c>: one page more is answered with
///         <c>503</c>. A page is never kept by a cache, as it belongs to one visit.
///     </para>
///     <para>
///         Work started without <c>await</c> is not waited for, so a loop that keeps a page moving does not hold the first answer. A call
///         into the browser cannot run before there is one: what it brings is drawn a moment later.
///     </para>
///     <para><b>Getting ready for the browser</b></para>
///     <para>
///         <c>&lt;RaskRender&gt;</c> in the project file names where pages run, and <c>server</c> is what it is without a word. The build
///         points out what in a component could not run in a browser: a database context handed to it, a service taken with
///         <c>Current.Service</c>, a value a call cannot carry. <c>rask doctor --render auto</c> lists all of it.
///     </para>
///     <para><b>What cannot run in a browser</b></para>
///     <para>
///         Entity Framework and the database drivers, mail, sockets, processes, PDF, and every class of yours that holds one of them. A
///         component never does: it reads through a query and writes through an aggregate or a service it was given.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Deciding after a slow read that the reader belongs elsewhere, or that there is no such record, and counting on the status of the
///         answer. Their browser has the page by then: it is sent on, and shows the not-found page, over the page's connection. A search engine
///         waits and gets the redirect or the <c>404</c>.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial class Ticker : Component
/// {
///     private int _seconds;
///
///     protected override Task OnFirstRender() { _ = Tick(); return Task.CompletedTask; }
///
///     protected override Component? Render() => P[$"Open for {_seconds} seconds"];
///
///     private async Task Tick()
///     {
///         while (!CancellationToken.IsCancellationRequested)
///         {
///             await Task.Delay(1.Second, CancellationToken);
///             _seconds++;
///             StateHasChanged();
///         }
///     }
/// }
///     ]]></code>
/// </example>
/// <settings section="Rask:Live" page="configuration" says="how a change of a page is sent, and how many pages may be open" />
/// <page address="render-modes" title="Live pages" group="Frontend" order="8" steps="none" search="Live C# web pages: how a page stays connected" />
public sealed class RaskLiveOptions
{
    private string _pathBase = string.Empty;
    /// <summary>
    ///     What a change of a page is sent as: <c>Auto</c>, what changed when that is less than the page; <c>DisabledFull</c>, always the
    ///     page; <c>Forced</c>, always what changed.
    /// </summary>
    public LiveDiffMode DiffMode { get; set; } = LiveDiffMode.Auto;

    /// <summary>
    ///     The most pages open at once. One more is answered with 503 and <c>Retry-After</c>. <c>0</c> is no limit; set one where anybody can
    ///     reach the app, after the memory its largest page takes.
    /// </summary>
    public int MaxSessions { get; set; }

    /// <summary>Whether the components' CSS is made small before it is sent. Unset: yes, but not in Development.</summary>
    public bool? MinifyScopedAssets { get; set; }

    /// <summary>
    ///     The prefix every address of Rask stands under, so that two apps share a site: <c>"/new"</c>. The one given to <c>MapRask</c> wins.
    /// </summary>
    public string PathBase
    {
        get => _pathBase;
        set => _pathBase = RaskPath.Normalize(value);
    }
}
