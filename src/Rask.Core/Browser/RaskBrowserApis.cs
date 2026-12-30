using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Rask.Core.Browser;

/// <summary>
///     The browser reaches C# in three ways: MDN's own members from Rask.Web, a few typed wrappers you inject, and triggers that
///     run a call inside a click. This page says which to use and what to do when the browser says no. Below it every one runs.
/// </summary>
/// <remarks>
///     <list type="table">
///         <listheader><term>You want</term><description>Use</description></listheader>
///         <item><term>Almost anything the browser has: storage, clipboard, geolocation, sensors, speech, files, locks</term>
///             <description><see href="https://rask.sh/docs/guides/web-apis/">MDN's own members</see> (<c>Navigator</c>,
///                 <c>Window</c>, <c>LocalStorage</c>), on every host</description></item>
///         <item><term>A call the browser allows only in a click, from markup</term>
///             <description><see href="https://rask.sh/docs/guides/sharing/">a trigger or <c>Shareable</c></see>, on every
///                 host</description></item>
///         <item><term>The same call from code</term>
///             <description>the member of <c>Rask.Web</c>, in a WebAssembly app only</description></item>
///         <item><term>What MDN's surface cannot say in one call</term><description>an injected wrapper, below</description></item>
///     </list>
///     <list type="table">
///         <listheader><term>Wrapper</term><description>What it is</description></listheader>
///         <item><term><see cref="IIndexedDb" /></term>
///             <description>a large key and value store for text and bytes</description></item>
///         <item><term><see cref="IWebAuthn" /></term><description>the browser's half of passkeys</description></item>
///         <item><term><see cref="IWebRtc" /></term><description>two browsers connected directly</description></item>
///         <item><term><c>IViewTransitions</c></term><description>animates the update between pages</description></item>
///     </list>
///     <para>
///         A wrapper works on every host. An app or a test that registers its own implementation first wins.
///     </para>
///     <para><b>Animating between pages</b></para>
///     <para>
///         <c>await viewTransitions.SetEnabled(true)</c> routes every page update through <c>document.startViewTransition</c>.
///         Style it with the <c>::view-transition-*</c> rules, and give an element a stable <c>view-transition-name</c> so it moves
///         between pages and does not fade. A reader who asked for less motion gets the plain update. <c>IsActive()</c> says whether
///         anything animates now. For one element, use <c>await _box.Animate(frames, 300)</c> on an
///         <see href="https://rask.sh/docs/guides/element-refs/">element ref</see>.
///     </para>
///     <para><b>When the browser says no</b></para>
///     <para>
///         Call from an event handler or a lifecycle method, never from <c>Render()</c>. The clipboard, geolocation, notifications,
///         <c>crypto.subtle</c> and the file pickers need HTTPS or <c>localhost</c> and often the reader's permission. A refusal
///         arrives as a <c>JSException</c>: wrap the call in <c>try</c> and <c>catch</c>, ask <c>await
///         Navigator.Permissions.Query(…)</c> before a prompt, and gate on <c>IsSupported</c>.
///     </para>
///     <para>
///         What only a click allows, in a WebAssembly app: <c>Navigator.Share</c>, <c>MediaDevices.GetDisplayMedia</c>,
///         <c>EyeDropper.Open</c>, <c>IdleDetector.RequestPermission</c>, <c>Notification.RequestPermission</c>, <c>RequestPort</c>
///         and <c>RequestDevice</c> of <c>Navigator.Serial</c>, <c>Usb</c>, <c>Hid</c> and <c>Bluetooth</c>, and
///         <c>RequestFullscreen</c> and <c>RequestPictureInPicture</c> on an element ref. On a server use
///         <see href="https://rask.sh/docs/guides/sharing/#gesture-triggers">a trigger</see>. Push and background sync are on the
///         <see href="https://rask.sh/docs/guides/pwa/">PWA</see> page.
///     </para>
///     <para><b>Live</b></para>
///     <para>
///         Every demo runs on both hosts, with its C# beside the result. Some need a device or a permission and do nothing on a
///         desktop browser: try them on a phone.
///     </para>
///     <para><b>Storage</b></para>
///     <para><c>await LocalStorage.SetItem(key, value)</c> and <c>GetItem(key)</c>.</para>
///     <code source="StorageDemo.cs">localStorage: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><c>IIndexedDb</c>: <see href="https://rask.sh/docs/guides/indexeddb/">a store far larger than localStorage</see>.</para>
///     <code source="IndexedDbDemo.cs">IndexedDB: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><c>await Document.Cookie</c> reads, <c>Document.SetCookie("theme=dark; path=/")</c> writes.</para>
///     <code source="CookiesDemo.cs">Cookies: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><c>await Navigator.Storage.Estimate()</c> gives <c>Quota</c> and <c>Usage</c>.</para>
///     <code source="StorageEstimateDemo.cs">The storage estimate: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><b>Page and device</b></para>
///     <para><c>await Navigator.OnLine</c>, <c>Language</c>, <c>UserAgent</c>.</para>
///     <code source="NavigatorInfoDemo.cs">Navigator facts: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><c>await Navigator.Connection.EffectiveType</c>, <c>Downlink</c>, <c>Rtt</c>.</para>
///     <code source="NetworkInfoDemo.cs">Network quality: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><c>await using var battery = await Navigator.GetBattery();</c> then <c>await battery.Level</c>.</para>
///     <code source="BatteryDemo.cs">Battery: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><c>await Screen.Width</c>, <c>ColorDepth</c>, <c>await Window.DevicePixelRatio</c>.</para>
///     <code source="ScreenInfoDemo.cs">Screen: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><c>await Window.VisualViewport.Width</c>: what shows above the soft keyboard.</para>
///     <code source="VisualViewportDemo.cs">Visual viewport: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><c>await Window.MatchMedia("(prefers-color-scheme: dark)").Matches</c>.</para>
///     <code source="MediaQueryDemo.cs">Media queries: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><c>await Document.VisibilityState</c>: pause work while the page is hidden.</para>
///     <code source="PageVisibilityDemo.cs">Page visibility: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><c>await Performance.Now()</c>, a clock that only goes forward.</para>
///     <code source="PerformanceDemo.cs">Performance: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><c>await Navigator.Permissions.Query(new() { Name = "geolocation" })</c> before you prompt.</para>
///     <code source="PermissionsDemo.cs">Permissions: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><b>Location and input</b></para>
///     <para><c>await Navigator.Geolocation.GetCurrentPosition(p =&gt; _where = p.Coords)</c>.</para>
///     <code source="GeolocationDemo.cs">Geolocation: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><c>WatchPosition(p =&gt; …)</c> runs the handler at every fix.</para>
///     <code source="GeolocationWatchDemo.cs">A live position: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><c>Window.OnDeviceOrientation</c> and <c>OnDeviceMotion</c>, thinned with <c>every:</c>.</para>
///     <code source="DeviceSensorsDemo.cs">Tilt and motion: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><c>await Navigator.GetGamepads()</c>, then each pad's <c>Buttons</c> and <c>Axes</c>.</para>
///     <code source="GamepadDemo.cs">Gamepad: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><c>await Navigator.Vibrate(200)</c>, on a phone.</para>
///     <code source="VibrationDemo.cs">Vibration: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><b>Observers</b></para>
///     <para><c>Create(entries =&gt; …)</c>, then <c>Observe(_ref)</c>: an element enters or leaves the window.</para>
///     <code source="IntersectionObserverDemo.cs">IntersectionObserver: https://rask.sh/docs/guides/browser-apis/</code>
///     <para>The same shape: an element's size changes.</para>
///     <code source="ResizeObserverDemo.cs">ResizeObserver: https://rask.sh/docs/guides/browser-apis/</code>
///     <para>The same shape: an element's children or attributes change.</para>
///     <code source="MutationObserverDemo.cs">MutationObserver: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><b>Media and speech</b></para>
///     <para><c>await Navigator.Clipboard.WriteText("hi")</c> and <c>ReadText()</c>.</para>
///     <code source="ClipboardDemo.cs">Clipboard: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><c>await SpeechSynthesis.Speak(utterance)</c> and <c>Cancel()</c>.</para>
///     <code source="SpeechDemo.cs">Speaking: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><c>await SpeechRecognition.Create()</c>, <c>OnResult(e =&gt; …)</c>, <c>Start()</c>.</para>
///     <code source="SpeechRecognitionDemo.cs">Dictation: https://rask.sh/docs/guides/browser-apis/</code>
///     <para>Now-playing information and the hardware media keys.</para>
///     <code source="MediaSessionDemo.cs">Media session: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><b>Files and security</b></para>
///     <para><c>Crypto.RandomUUID()</c>, <c>GetRandomValues</c>, <c>Subtle.Digest("SHA-256", bytes)</c>.</para>
///     <code source="CryptoDemo.cs">Crypto: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><c>Window.ShowOpenFilePicker(…)</c>, in a WebAssembly app in the click. Chromium only.</para>
///     <code source="FileSystemAccessDemo.cs">Files on disk: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><c>await Navigator.Storage.GetDirectory()</c>: a private file tree, with no picker.</para>
///     <code source="OriginPrivateFileSystemDemo.cs">The origin's private files: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><c>IWebAuthn</c>: <see href="https://rask.sh/docs/guides/webauthn/">a passkey instead of a password</see>.</para>
///     <code source="WebAuthnDemo.cs">Passkeys: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><b>Between tabs and peers</b></para>
///     <para><c>BroadcastChannel.Create("cart")</c>: messages between tabs; open the page twice.</para>
///     <code source="BroadcastChannelDemo.cs">BroadcastChannel: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><c>await Navigator.Locks.Request(name, async lk =&gt; { … })</c> holds the lock until the handler ends.</para>
///     <code source="WebLocksDemo.cs">Web Locks: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><see cref="IWebRtc" />: both peers in one page, so the signaling is a method call.</para>
///     <code source="WebRtcDemo.cs">WebRTC: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><b>Notifications</b></para>
///     <para><c>Notification.RequestPermission()</c>, <c>Notification.Create(…)</c>, <c>Navigator.SetAppBadge(3)</c>.</para>
///     <code source="NotificationsDemo.cs">Notifications and the app badge: https://rask.sh/docs/guides/browser-apis/</code>
///     <para><b>The common mistake</b></para>
///     <para>
///         Calling a browser API in <c>Render()</c>, or without a guard. A render has no page to ask, and a call that may be refused
///         needs a <c>try</c> around it. Call from <c>OnFirstRender</c> or a handler, and say what the page shows when the answer is
///         no.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial class Motion(IViewTransitions viewTransitions) : Component
/// {
///     private string _theme = "light";
///
///     protected override async Task OnFirstRender()
///     {
///         // The browser animates the change between pages. Off until you say so.
///         await viewTransitions.SetEnabled(true);
///
///         try
///         {
///             var saved = await LocalStorage.GetItem("theme");
///             _theme = saved ?? (await Window.MatchMedia("(prefers-color-scheme: dark)").Matches ? "dark" : "light");
///         }
///         catch (Microsoft.JSInterop.JSException)
///         {
///             // Refused, or the browser has no storage: keep the default.
///         }
///     }
///
///     protected override Component? Render() => P[_theme];
/// }
///     ]]></code>
/// </example>
/// <page address="browser-apis" description="Which browser API to reach for from C#, where each one works and what to do when the browser says no, with every demo live." title="Browser APIs" group="Browser &amp; devices" order="9" steps="none" members="RaskBrowserApis" search="Browser APIs from C#: storage, sensors, media, files" />
public static class RaskBrowserApis
{
    /// <summary>
    ///     Registers one wrapper as a fallback (<c>TryAdd</c>) at <paramref name="lifetime" />: the mapping is
    ///     applied only if <typeparamref name="TService" /> is not already registered, so an earlier
    ///     app registration wins.
    /// </summary>
    public static IServiceCollection AddBrowserApi<TService,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TImpl>(
        this IServiceCollection services, ServiceLifetime lifetime)
        where TService : class
        where TImpl : class, TService
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAdd(ServiceDescriptor.Describe(typeof(TService), typeof(TImpl), lifetime));
        return services;
    }

    /// <summary>
    ///     Registers the transport-agnostic <see cref="Rask.Core.Browser" /> wrappers — the set that works on
    ///     every host (Server and WASM) because each is <see cref="Microsoft.JSInterop.IJSRuntime" />-backed
    ///     and needs no transient user activation. Server uses <see cref="ServiceLifetime.Scoped" /> (one per
    ///     WebSocket session); the in-process hosts use <see cref="ServiceLifetime.Singleton" />.
    /// </summary>
    public static IServiceCollection AddCoreBrowserApis(this IServiceCollection services, ServiceLifetime lifetime)
    {
        ArgumentNullException.ThrowIfNull(services);
        AddPageAndDeviceApis(services, lifetime);
        AddObserverAndMediaApis(services, lifetime);
        AddStorageAndSecurityApis(services, lifetime);
        return services;
    }

    private static void AddPageAndDeviceApis(IServiceCollection services, ServiceLifetime lifetime)
    {
        services.AddBrowserApi<IViewTransitions, ViewTransitions>(lifetime);
    }

    private static void AddObserverAndMediaApis(IServiceCollection services, ServiceLifetime lifetime)
    {
        services.AddBrowserApi<IWebRtc, WebRtc>(lifetime);
    }

    private static void AddStorageAndSecurityApis(IServiceCollection services, ServiceLifetime lifetime)
    {
        services.AddBrowserApi<IIndexedDb, IndexedDb>(lifetime);
        services.AddBrowserApi<IWebAuthn, WebAuthn>(lifetime);
    }
}
