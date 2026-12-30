namespace Rask.Web;

/// <summary>
///     Every web API the browser ships, in C#, as MDN names it: <c>await Navigator.Clipboard.WriteText("hi")</c>, <c>await
///     LocalStorage.GetItem("theme")</c>. Rask.Web is made from MDN's own data, so an MDN example ports line by line.
/// </summary>
/// <remarks>
///     <para>
///         The window's globals are bare names: <c>Window</c> for its own members (<c>MatchMedia</c>, <c>Fetch</c>), and one for
///         each thing it holds, such as <c>Navigator</c>, <c>Document</c>, <c>Location</c>, <c>History</c>, <c>Screen</c>,
///         <c>LocalStorage</c> and <c>Crypto</c>. Their interfaces are the types of <c>Rask.Web.Types</c>, which an app imports as
///         <c>Types</c>: <c>private Types.IntersectionObserver? _io;</c>. Each member's comment says in which browsers it works and
///         links to MDN.
///     </para>
///     <para><b>One round trip per await</b></para>
///     <para>
///         A chain is a path, run in the browser once, when you <c>await</c> it: <c>Navigator.Clipboard</c> alone costs nothing.
///         An object is the next step of the path, a value is read at the end of it (<c>await Navigator.Language</c>), a method
///         runs there and its promise is awaited there. A write is <c>Set{Name}</c>: <c>await Window.SetName("checkout")</c>.
///     </para>
///     <para>
///         Awaiting an object keeps it: the browser holds it for you, and its members start from it. Dispose of it when you are
///         done, which <c>await using</c> does. <c>new X(…)</c> is <c>X.Create(…)</c>, and a static member is on the class:
///         <c>await URL.CanParse(link)</c>.
///     </para>
///     <list type="table">
///         <listheader><term>MDN says</term><description>C# is</description></listheader>
///         <item><term><c>BufferSource</c>, <c>ArrayBuffer</c>, <c>Uint8Array</c></term>
///             <description><c>byte[]</c></description></item>
///         <item><term><c>any</c></term>
///             <description>your own type as a type argument: <c>await History.State&lt;CartState&gt;()</c></description></item>
///         <item><term>an object that is only values</term>
///             <description>a record: <c>DOMRect</c>, an observer's entries</description></item>
///         <item><term>a list of live objects</term>
///             <description>an array of kept objects, each disposed on its own</description></item>
///         <item><term><c>record&lt;K, V&gt;</c></term><description>a <c>Dictionary&lt;string, V&gt;</c></description></item>
///         <item><term>a boolean or a dictionary</term>
///             <description>the dictionary: <c>Video = new()</c> asks for <c>video: true</c></description></item>
///     </list>
///     <para><b>Events and callbacks</b></para>
///     <para>
///         The events of an object are <c>On{Event}</c>, with MDN's event name. Subscribing returns a handle to dispose of, and the
///         handler, sync or async, takes the event or nothing. It runs in its component's order, and the component is drawn again
///         afterwards. A method that takes a callback takes a C# handler, and an element it takes is your <c>ElementRef</c>. A sensor
///         that fires sixty times a second is thinned in the browser with <c>every:</c>, which sends the first at once and then the
///         latest of each interval.
///     </para>
///     <code source="WebApiDemo.cs">Reads, events, observers, a lock: https://rask.sh/docs/guides/web-apis/</code>
///     <para><b>Where to call it</b></para>
///     <para>
///         From an event handler or <c>OnRendered</c>, where the page is live. A browser can still refuse a gated call (the
///         clipboard, geolocation): that arrives as a <c>JSException</c>. A call the browser allows only during the click exists
///         in a WebAssembly app only: <c>Navigator.Share(…)</c>, <c>Notification.RequestPermission()</c>,
///         <c>MediaDevices.GetDisplayMedia(…)</c>, <c>ScreenOrientation.Lock(…)</c>. On a server it does not compile; write it
///         as a
///         <see href="https://rask.sh/docs/guides/sharing/#gesture-triggers">trigger</see>.
///     </para>
///     <para>
///         The page is the render's, so nothing that returns or rewrites DOM nodes is generated: use an
///         <see href="https://rask.sh/docs/guides/element-refs/">element ref</see>. WebGL, WebGPU and WebXR are left out: write
///         them in your component's <see href="https://rask.sh/docs/guides/js-interop/">own script</see>.
///     </para>
///     <para><b>In a test</b></para>
///     <para>
///         <c>Navigator.Clipboard.Fake()</c> answers every chain that starts at it, for the test's own flow and until it is disposed
///         of, and nothing reaches a browser. <c>Returns</c> sets an answer, <c>Throws</c> a refusal, <c>Raise("change", …)</c>
///         fires
///         an event at the subscribed handlers, and <c>Calls</c> lists what the code did. Name a lock <c>Types.Lock</c>: <c>Lock</c>
///         alone is <c>System.Threading.Lock</c>.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Subscribing in <c>Render()</c>, or awaiting an object and forgetting it. Subscribe once from <c>OnFirstRender</c>, keep
///         the handle in a field and dispose of it in <c>OnUnmount</c>: a second subscription is a second handler. Read through the
///         path where you need no object kept.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed record CartState(int Items);
///
/// public sealed partial class Preferences : Component
/// {
///     private IAsyncDisposable? _wide;
///     private string _theme = "light";
///     private int _items;
///     private bool _isWide;
///
///     protected override async Task OnFirstRender()
///     {
///         // The browser's own words: localStorage.getItem(...), matchMedia(...).matches.
///         var saved = await LocalStorage.GetItem("theme");
///         var dark = await Window.MatchMedia("(prefers-color-scheme: dark)").Matches;
///         _theme = saved ?? (dark ? "dark" : "light");
///         _items = (await History.State<CartState>())?.Items ?? 0;
///
///         // An event: the handler runs here, and draws this component afterwards.
///         _wide = await Window.MatchMedia("(min-width: 800px)").OnChange(e => _isWide = e.Matches);
///     }
///
///     private async Task Save()
///     {
///         await LocalStorage.SetItem("theme", _theme);
///         await Navigator.Clipboard.WriteText(_theme);
///     }
///
///     protected override async Task OnUnmount()
///     {
///         if (_wide is not null)
///         {
///             await _wide.DisposeAsync();
///         }
///     }
///
///     protected override Component? Render() => Button.OnClick(Save)[$"{_theme}, {_items}, {(_isWide ? "wide" : "narrow")}"];
/// }
///     ]]></code>
///     <code lang="cs"><![CDATA[
/// using Microsoft.JSInterop;
///
/// public sealed class ClipboardTests
/// {
///     [Fact]
///     public async Task The_clipboard_is_faked()
///     {
///         using var clipboard = Navigator.Clipboard.Fake();
///         clipboard.Returns(c => c.ReadText(), "pasted");
///
///         var text = await Navigator.Clipboard.ReadText();       // "pasted": nothing reached a browser
///         await Navigator.Clipboard.WriteText("hi");
///
///         Assert.Equal("pasted", text);
///         Assert.Single(clipboard.Calls, c => c.Member == "writeText");
///
///         using var storage = Navigator.Storage.Fake();
///         storage.Throws(s => s.Persist(), new JSException("denied"));
///     }
/// }
///     ]]></code>
/// </example>
/// <page address="web-apis" description="Every web API the browser ships, in C# as MDN names it: reads, calls and events, kept objects, and how a test fakes them." title="Web APIs from MDN" group="Browser &amp; devices" order="1" members="JsObject" search="Call any browser Web API from C#, generated from MDN" />
public abstract class JsObject : IAsyncDisposable
{
    private protected JsObject(JsChain chain) => Chain = chain;

    /// <summary>The path to this object, or the object the browser holds for you.</summary>
    internal JsChain Chain { get; }

    /// <summary>
    ///     Whether this browser has the object the path ends at: <c>await Navigator.Clipboard.IsSupported</c>, or <c>await
    ///     EyeDropper.IsSupported</c> on a class, as the guard before <c>Create</c>.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Ask the browser, and do not guess from its name. A method has no such property, so a method of a global that this
    ///         browser lacks (<c>Window.ShowOpenFilePicker</c>) answers the call with a <c>JSException</c>.
    ///     </para>
    ///     <para>
    ///         A web API is generated once one browser engine ships it, so the device APIs only Chromium has are there too: WebUSB,
    ///         WebHID, Web Bluetooth, battery and network information, <c>navigator.vibrate</c>, the EyeDropper and idle detection. The
    ///         comment of such a member opens with <b>Chromium only.</b> (or Firefox, or Safari). Elements and their attributes stay
    ///         cross-engine.
    ///     </para>
    ///     <para>
    ///         To hear about it at build time, name the oldest browsers the app supports in the project file:
    ///         <c>&lt;RaskBrowserTargets&gt;safari &gt;= 16; firefox &gt;= 115&lt;/RaskBrowserTargets&gt;</c>. A call to a member one
    ///         of them never shipped, or shipped later, is the warning
    ///         <see href="https://rask.sh/docs/guides/diagnostics/#rask098">RASK098</see> where it is made, unless it stands under an
    ///         <c>IsSupported</c> check: inside <c>if (await Navigator.Usb.IsSupported) { … }</c>, or after <c>if (!await
    ///         Navigator.Usb.IsSupported) return;</c>. The browsers are <c>chrome</c>, <c>edge</c>, <c>firefox</c> and <c>safari</c>.
    ///         Unset, nothing is checked.
    ///     </para>
    /// </remarks>
    /// <example>
    ///     <code><![CDATA[
    /// if (await Navigator.Usb.IsSupported)
    /// {
    ///     var device = await Navigator.Usb.RequestDevice(new() { Filters = [new() { VendorId = 0x2341 }] });
    /// }
    ///     ]]></code>
    /// </example>
    public ValueTask<bool> IsSupported => Chain.Exists();

    /// <summary>
    ///     Lets the browser drop an object you kept by awaiting it. A path holds nothing, so disposing of one does nothing. <c>await
    ///     using</c> does it at the end of the block.
    /// </summary>
    public ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        return Chain.Release();
    }

    // The same interface over another chain: what keeping it returns.
    private protected abstract JsObject With(JsChain chain);

    internal async ValueTask<T> Keep<T>()
        where T : JsObject =>
        Chain.IsKept ? (T)this : (T)With(await Chain.Keep().ConfigureAwait(false));
}
