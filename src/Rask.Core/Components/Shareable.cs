using System.Text.Json;
using Rask.Core.Browser;

namespace Rask.Core.Components;

/// <summary>
///     Opens the share sheet of the phone or the computer from a button you draw yourself. <c>Shareable</c> gives your element the
///     one attribute it needs, and the click shares inside the click itself, on a server as well as in WebAssembly.
/// </summary>
/// <remarks>
///     <para>
///         The browser shares only from a user's click, and a click that is sent to a server and answered a round trip later is no
///         longer one. So <c>Shareable</c> is headless: you render the trigger, any element with a <c>Data</c> step, and spread the
///         attribute it hands you onto it. The browser's own code calls <c>navigator.share</c> in the click.
///     </para>
///     <code source="ShareDemo.cs">A share button that works on every host: https://rask.sh/docs/guides/sharing/</code>
///     <para>
///         Web Share is in Safari and Chrome on phones, and in Edge, not in desktop Firefox. Where it is missing the click does
///         nothing, so offer a link to copy as well. To share from code, after an <c>await</c>, call <c>Navigator.Share(…)</c> of
///         <see href="https://rask.sh/docs/guides/web-apis/">the browser's members</see>: it needs the click's own call stack, so it
///         exists in a WebAssembly app only.
///     </para>
///     <para><b>Gesture triggers</b></para>
///     <para>
///         Fullscreen, the eyedropper, picture-in-picture, the camera and the install prompt work only inside a click as well.
///         A trigger is headless in the same way: render the element, spread the trigger's attribute onto it with <c>Data</c>, and
///         the call runs in the click on every host. A step a trigger needs (<c>Template</c> on every one, <c>For</c> or
///         <c>Orientation</c> where it applies) comes first, then the optional steps.
///     </para>
///     <code source="GestureBridgeDemo.cs">Every trigger: https://rask.sh/docs/guides/sharing/</code>
///     <para>
///         <c>OnStream</c> of <c>Trigger.MediaCapture</c> hands over the started stream as a handle the browser keeps until you
///         dispose of it. <c>MediaStream.From(stream)</c> is MDN's <c>MediaStream</c> on it: stop each track to release the camera.
///         A handle also goes to <see cref="IWebRtc" />. <c>Trigger.Gesture</c> runs a capability by its name, for one the typed
///         triggers do not cover.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Leaving every field of <see cref="ShareData" /> empty: set at least one of <c>Title</c>, <c>Text</c> and <c>Url</c>. And
///         expecting an error from a trigger the device cannot honour: the camera needs HTTPS, the install prompt needs a
///         <see href="https://rask.sh/docs/guides/pwa/">manifest and a service worker</see>, and the eyedropper is Chromium only.
///         Where it is missing nothing opens, and the eyedropper answers <c>null</c> and the install prompt <c>unavailable</c>.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial class ShareButton : Component
/// {
///     private readonly ElementRef _video = ElementRef.New();
///     private Types.MediaStream? _camera;
///     private string? _color;
///
///     protected override Component? Render() =>
///         Div[
///             Shareable
///                 .Data(new ShareData { Title = "Rask", Text = "Web apps in C#.", Url = "https://rask.sh" })
///                 .Template(share => Button.Type(ButtonType.Button).Data(share)["Share this page"]),
///             Video.Ref(_video),
///             Trigger.Fullscreen.Template(g => Button.Type(ButtonType.Button).Data(g)["Full screen"]),
///             Trigger.MediaCapture.For(_video).Template(g => Button.Type(ButtonType.Button).Data(g)["Start camera"])
///                 .Video()
///                 .OnStream(stream => _camera = MediaStream.From(stream)),
///             Trigger.EyeDropper.Template(g => Button.Type(ButtonType.Button).Data(g)["Pick"]).OnColor(hex => _color = hex),
///             P[_color ?? "no colour yet"]
///         ];
/// }
///     ]]></code>
/// </example>
/// <page address="sharing" description="Open the share sheet from your own button on every host, server included, and run fullscreen, camera and the install prompt in the click." title="Share and gesture triggers" group="Browser &amp; devices" order="4" steps="none" members="FullscreenTrigger ScreenOrientationTrigger EyeDropperTrigger InstallTrigger MediaCaptureTrigger PictureInPictureTrigger GestureTrigger" search="Share sheet, fullscreen and camera from a click" />
public sealed partial class Shareable : Component
{
    /// <summary>The content to share (title / text / URL). At least one field should be set.</summary>
    public required ShareData Data { get; set; }

    /// <summary>
    ///     Renders your trigger element, given the attribute bundle to apply to it via the element's
    ///     <c>Data</c> prop. The rendered element's click opens the share sheet.
    /// </summary>
    public required Func<IReadOnlyDictionary<string, string?>, Component> Template { get; set; }

    protected override Component Render() =>
        // Serialized with the trim-safe source-gen context; the client reads data-rask-share on click and
        // fires navigator.share synchronously in the gesture.
        Template.Invoke(new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["rask-share"] = JsonSerializer.Serialize(Data, BrowserJson.ShareDataJson.Default.ShareData)
        });
}
