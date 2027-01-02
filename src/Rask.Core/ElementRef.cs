using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Rask.Core.Live;

namespace Rask.Core;

/// <summary>
///     A handle on one rendered element, to give to a script. A chart, a code editor or a map builds its own page inside one
///     element: render that element with no children, hand it to the library, and Rask never touches what the library put there.
/// </summary>
/// <remarks>
///     <para>
///         An <c>ElementRef</c> passes to <c>IJSRuntime</c> and to a component's own scoped script as the live element itself. Typed
///         to an element, it also carries that element's members: see
///         <see href="https://rask.sh/docs/element-refs/">element refs</see>.
///     </para>
///     <para><b>Give the library a leaf</b></para>
///     <para>
///         Render the host with no children and mount the library in <c>OnFirstRender</c>, when the element is on the page
///         (<c>OnMount</c> runs before the first render). A render touches only what your components wrote, so what the library
///         built is safe. One thing more is needed: mark each child the library built, never the host itself, so the first page the
///         browser takes over leaves it alone.
///     </para>
///     <code lang="ts"><![CDATA[
/// for (const child of host.children) child.setAttribute("data-rask-managed", "");
///     ]]></code>
///     <para>
///         A <c>&lt;style&gt;</c>, <c>&lt;link&gt;</c> or <c>&lt;script&gt;</c> the library adds to the head after the first render
///         is kept for you.
///     </para>
///     <para><b>Calls in both directions</b></para>
///     <para>
///         New data goes in from <c>OnUpdated</c>, which runs once when the component begins as well, before the element exists, so
///         guard it. Events come back by a callback parameter of your own script: <c>mount(host, data, onSelect: (id: string) =&gt;
///         void)</c> is <c>Mount(_host, data, id =&gt; _selected = id)</c> in C#, and draws the component afterwards. A library you
///         do not own can call only a <c>static</c> method marked <c>[JSInvokable]</c>: give it an unguessable token
///         (<c>Guid.NewGuid().ToString("N")</c>), keep the components in a static <c>ConcurrentDictionary</c> under it, and take the
///         entry out when the component leaves.
///     </para>
///     <para>
///         A wrapper that stands in a list where a sibling is written <c>cond ? node : null</c> is built again when the sibling
///         goes: give it a <c>Key</c>. The component's own <c>.css</c> sizes the host; the inside is the library's stylesheet's.
///     </para>
///     <para><b>Behaviour that runs in the browser</b></para>
///     <para>
///         Some behaviour cannot be a render, which only writes attributes, nor a handler, which runs a round trip after the
///         gesture is gone. For those an element carries a <c>data-rask-*</c> attribute, and the runtime does the rest in the
///         browser. It loads the first time one is on the page; there is nothing to register. They work on any element, a tag of
///         yours or a node a script inserted.
///     </para>
///     <list type="table">
///         <listheader><term>Attribute</term><description>What the runtime does</description></listheader>
///         <item><term><c>data-rask-tooltip="id"</c> on the trigger, or around it and the bubble</term>
///             <description>shows the <c>popover="manual"</c> bubble with that id on hover and focus</description></item>
///         <item><term><c>data-rask-modal-open="true"</c> on a <c>&lt;dialog&gt;</c></term>
///             <description>calls <c>showModal()</c>, or <c>close()</c> for <c>"false"</c></description></item>
///         <item><term><c>data-rask-copy="id"</c> on a button</term>
///             <description>copies that element's text in the click</description></item>
///         <item><term><c>data-rask-view="id"</c>, <c>data-rask-clear="id"</c> on a button</term>
///             <description>shows a password field as text; empties a field</description></item>
///         <item><term><c>data-rask-grow="lines"</c> on a textarea</term>
///             <description>grows with its text, up to that many lines</description></item>
///         <item><term><c>data-rask-submit-keys="Mod+Enter"</c> around a textarea</term>
///             <description>submits the form at that key</description></item>
///         <item><term><c>data-rask-keys="ArrowDown Enter"</c> on an element with <c>OnKeyDown</c></term>
///             <description>the handler hears only those keys, so no other key costs a round trip</description></item>
///         <item><term><c>data-rask-persist="key"</c> on a checkbox</term>
///             <description>keeps it as the reader left it, in <c>localStorage</c></description></item>
///     </list>
///     <para>
///         A button whose handler has not answered after 200 ms carries <c>data-loading</c> and <c>aria-busy</c>, and a second press
///         is dropped until it answers: style it with <c>[data-loading]</c>.
///     </para>
///     <para><b>When the page is closed</b></para>
///     <para>
///         Let the library go in <c>OnUnmount</c> and await it, as the example does. A reader who has closed the page cannot answer, so
///         the call ends at once: with <c>JSDisconnectedException</c>, or with <c>JSException</c> when it was already on its way. Rask takes
///         neither for a fault. Catch both only when lines after the call must still run.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Writing in a render an attribute a hook owns (<c>data-open</c>, <c>data-copied</c>, a trigger's <c>aria-expanded</c>):
///         the runtime writes it and holds it against the next render.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using Microsoft.JSInterop;
///
/// public sealed partial class Chart(IJSRuntime js) : Component
/// {
///     private readonly ElementRef _host = ElementRef.New();   // a field, so the id is the same in every render
///     private bool _mounted;
///
///     public string Data { get; set; } = "[]";
///
///     // A leaf: no children here, ever. The library owns what is inside it.
///     protected override Component? Render() => Div.Ref(_host).Class("chart");
///
///     protected override async Task OnFirstRender()
///     {
///         await js.InvokeVoidAsync("charts.mount", _host, Data);
///         _mounted = true;
///     }
///
///     // At first as well, before the element exists: push new data only to a mounted chart.
///     protected override async Task OnUpdated()
///     {
///         if (_mounted)
///         {
///             await js.InvokeVoidAsync("charts.update", _host, Data);
///         }
///     }
///
///     // Once mounted only. On a page the reader has closed it ends by itself.
///     protected override async Task OnUnmount()
///     {
///         if (_mounted)
///         {
///             await js.InvokeVoidAsync("charts.destroy", _host);
///         }
///     }
/// }
///
/// // The runtime shows the bubble in the pointer's own task: no handler, no round trip.
/// public sealed partial class Token : Component
/// {
///     protected override Component? Render() =>
///         Div[
///             Button.Type(ButtonType.Button).Data("rask-tooltip", "token-tip").Aria("describedby", "token-tip")["What is this?"],
///             Div.Id("token-tip").Popover(Popover.Manual)["A key for the API."]
///         ];
/// }
///     ]]></code>
/// </example>
/// <page address="js-libraries" description="Wrap a chart, editor or map in a component: render an empty element, hand it to the library in OnFirstRender, and Rask never touches what it builds." title="Wrap a JavaScript library" group="Frontend" order="18" search="Wrap a JavaScript chart or editor in a C# component" />
// A reference type (not a struct): the only allocation is on ElementRef.New() — once per ref'd
// element, typically a field initializer — so element refs cost nothing on the render hot path.
// (A struct here would force every element factory to carry a struct optional parameter, which
// measurably regressed the counter-render allocation pin; a nullable-reference param is free.)
[JsonConverter(typeof(ElementRefJsonConverter))]
public class ElementRef : IElementRef<Element>
{
    internal const string Marker = "__raskRef__";

    internal ElementRef(string id) => Id = id;

    /// <summary>The opaque element id, emitted as <c>data-rask-ref</c> and matched client-side.</summary>
    public string Id { get; }

    // The element this ref was last put on: its session is the one whose browser the ref's members run in.
    internal Element? Element { get; private set; }

    ElementRef IElementRef<Element>.Target => this;

    Element? IElementRef<Element>.Attached => Element;

    /// <summary>Mint a new ref with a unique, selector-safe id. Store it in a field for stability.</summary>
    public static ElementRef New() => new(ElementRefIds.Next());

    public override string ToString() => Id;

    // A ref IS its id: the one the browser names back (Rask.Web's `await Document.FullscreenElement`) is a new
    // ElementRef with your ref's id, and equal to it — `current == _stage` asks "is it my element?".

    /// <summary>Whether <paramref name="obj" /> is a ref to the same element: one with the same <see cref="Id" />.</summary>
    public override bool Equals(object? obj) => obj is ElementRef other && string.Equals(Id, other.Id, StringComparison.Ordinal);

    /// <summary>A hash of the <see cref="Id" />, consistent with <see cref="Equals(object)" />.</summary>
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Id);

#pragma warning disable S3875 // an identity token, as Uri is: == that compared instances would answer the browser's "is it mine?" with false
    /// <summary>Whether both are refs to the same element, or both null.</summary>
    public static bool operator ==(ElementRef? left, ElementRef? right) => left?.Equals(right) ?? right is null;
#pragma warning restore S3875

    /// <summary>Whether they are refs to different elements.</summary>
    public static bool operator !=(ElementRef? left, ElementRef? right) => !(left == right);

    internal void AttachTo(Element element)
    {
        if (!Accepts(element))
        {
            throw new InvalidOperationException(
                $"An ElementRef<{TypedTo}> is on a <{element.TagNameInternal}>, which is a {element.GetType().Name}. "
                + "Type the ref to the element it is on.");
        }

        Element = element;
    }

    private protected virtual bool Accepts(Element element) => true;

    private protected virtual string TypedTo => nameof(Rask.Core.Element);

    // The session whose render last put this ref's element on the page. Kept on the ref because a plain tag
    // keeps no handle of its own; a render outside any session leaves the last one in place.
    private IRenderHandle? _renderedIn;

    internal void RenderedIn(IRenderHandle? session) => _renderedIn = session ?? _renderedIn;

    // The browser this ref's element lives in: its session's, else the one handling the current event.
    internal IJSRuntime Runtime =>
        TryRuntime
        ?? throw new InvalidOperationException(
            "An element ref reached for its element before the element was on a page. Call it from an event handler or "
            + "from OnRendered, once the element is live.");

    // The same browser, or null while the element is on no page: for a caller that has another way to finish.
    internal IJSRuntime? TryRuntime =>
        (((_renderedIn ?? Element?.RenderHandle) as LiveSessionBase)?.Services ?? AmbientServices.Current)
        ?.GetService<IJSRuntime>();
}

/// <summary>
///     A handle on one rendered element, typed to its MDN interface. It carries the members of that interface, so C# can focus an
///     input, open a dialog or measure a box. Write <c>ElementRef&lt;HTMLDialogElement&gt;</c> and <c>await _dialog.ShowModal()</c>
///     is MDN's <c>showModal()</c>.
/// </summary>
/// <remarks>
///     <para>
///         Make the ref in a field, so its id stays the same through every render, and put it on the element with <c>.Ref(…)</c>.
///         Call it from an event handler or <c>OnRendered</c>, when the element is on the page; before that the call throws.
///     </para>
///     <list type="bullet">
///         <item>
///             <description>An operation is a method and an attribute is an awaitable read, named as MDN names them:
///                 <c>ShowModal()</c>, <c>await _dialog.Open</c>. No <c>Async</c> suffix, no <c>IJSRuntime</c>.</description></item>
///         <item>
///             <description>The members of the bases come with it: <c>Focus()</c> of <c>HTMLElement</c>,
///                 <c>GetBoundingClientRect()</c> of <c>Element</c>. Each member's comment names its browsers and links to
///                 MDN.</description></item>
///     </list>
///     <code source="ElementRefDemo.cs">Focus, dialog and measure: https://rask.sh/docs/element-refs/</code>
///     <para><b>What is not there</b></para>
///     <para>
///         The render stays in charge of the page. There is no setter for what a render writes (<c>Open</c>, <c>Id</c>, a
///         control's <c>Value</c>), and nothing that rewrites the tree (<c>innerHTML</c>, <c>append</c>, <c>setAttribute</c>): change
///         those from state. Keep the ref for what only the live element knows: its size, its focus, a video's position. A member
///         that hands back a live <c>Node</c> is left out; give the element to
///         <see href="https://rask.sh/docs/js-libraries/">a script of your own</see> for that.
///     </para>
///     <para>
///         A member the browser allows only during a click (<c>RequestFullscreen()</c>, an input's <c>ShowPicker()</c>) exists in a
///         WebAssembly app only, and does not compile on a server. A
///         <see href="https://rask.sh/docs/sharing/#gesture-triggers">trigger</see> runs it in the click from markup.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         A ref typed to one element and put on another. An <c>ElementRef&lt;HTMLVideoElement&gt;</c> on a <c>Div</c> throws where
///         it is put. Type the ref to the element it is on.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial class RefDemo : Component
/// {
///     private readonly ElementRef<HTMLDialogElement> _dialog = new();
///     private readonly ElementRef<HTMLInputElement> _name = new();
///     private string _size = "";
///
///     protected override Component? Render() =>
///         Div[
///             Input.Of<string>().Ref(_name),
///             Button.OnClick(Open)["Open"],
///             P[_size],
///             Dialog.Ref(_dialog)[Button.OnClick(async () => await _dialog.Close())["Close"]]
///         ];
///
///     private async Task Open()
///     {
///         await _dialog.ShowModal();                       // MDN's showModal()
///         var open = await _dialog.Open;                   // read from the live element
///         await _name.Focus();
///         var box = await _name.GetBoundingClientRect();   // a DOMRect record
///         _size = $"{open} {box.Width}";
///     }
/// }
///     ]]></code>
/// </example>
/// <page address="element-refs" description="Focus an input, open a dialog or measure a box from C#: a ref typed to an element carries its MDN members, named as MDN names them." title="Element refs" group="Frontend" order="17" search="Call DOM members from C#: focus, dialog, measure" />
[JsonConverter(typeof(ElementRefJsonConverter))]
public sealed class ElementRef<T> : ElementRef, IElementRef<T>
    where T : Element
{
    /// <summary>Mint a new ref with a unique, selector-safe id. Store it in a field for stability.</summary>
    public ElementRef()
        : base(ElementRefIds.Next())
    {
    }

    ElementRef IElementRef<T>.Target => this;

    T? IElementRef<T>.Attached => Element as T;

    private protected override bool Accepts(Element element) => element is T;

    private protected override string TypedTo => typeof(T).Name;
}
