using System.Globalization;
using System.Text;
using Rask.Core.Live;

namespace Rask.Core;

// HTML element base. Carries the universal HTML attributes (Id/Class/Style/Data) so that
// tag classes (Div, Span, Input, …) inherit them and their generated factories expose them
// as optional parameters. User components extend Component directly and stay free of these
// HTML-only concerns.
/// <summary>
///     Every tag of HTML and SVG by its name, with its attributes as steps. The names, the values and the help in your editor are those of
///     the web's own reference, MDN.
/// </summary>
/// <remarks>
///     <para>
///         An attribute with a fixed set of values takes an enum, so a wrong one does not compile. <c>class</c> is <c>Class</c> and
///         <c>for</c> is <c>For</c>; the others are the web's names with a capital.
///     </para>
///     <para><b>Text</b></para>
///     <para>
///         A string is a text, and stays one whatever it holds. <c>Raw</c> writes HTML as it is: only for markup you made yourself, never
///         for what a user typed. Several things side by side need no tag around them: <c>[H1["Title"], P["Text"]]</c>.
///     </para>
///     <code source="PrimitivesTextDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <code source="PrimitivesRawDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <code source="PrimitivesFragmentDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <code source="PrimitivesChildrenDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <code source="PrimitivesDoctypeDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <para><b>Tags and their attributes</b></para>
///     <code source="TagsTextDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <code source="TagsFormDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <code source="TagsTableDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <code source="TagsMediaDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <code source="TagsVoidDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <para><b>What every tag has</b></para>
///     <para>
///         <c>Data("id", "7")</c> is <c>data-id="7"</c>, and <c>Data("new")</c> the bare <c>data-new</c>. Every <c>aria-</c> attribute is a
///         step, such as <c>AriaLabel</c>. A style is a text or typed: <c>Css.Position().Sticky.Top(0.Px)</c>. For what has no step there
///         is <c>Attributes("itemprop", "name")</c>.
///     </para>
///     <code source="PropsIdClassStyleDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <code source="PropsDataDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <code source="PropsAriaDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <code source="PropsAttributesDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <code source="PropsCommandDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <code source="PropsAttributeOrderDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <para><b>SVG</b></para>
///     <para>A shape is a tag like any other, with handlers too. The <c>text</c> of SVG is <c>SvgText</c>, its <c>title</c> <c>SvgTitle</c>.</para>
///     <code source="SvgShapesDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <code source="SvgGradientDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <code source="SvgClickableDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <code source="SvgTextDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <code source="SvgAnimateDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <para><b>All of them</b></para>
///     <code source="ElementsTextDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <code source="ElementsGroupingDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <code source="ElementsSectionsDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <code source="ElementsFormsDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <code source="ElementsTablesDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <code source="ElementsMediaDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <code source="ElementsInteractiveDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <code source="ElementsMetadataDemo.cs">https://rask.sh/docs/guides/elements/</code>
///     <para><b>The common mistake</b></para>
///     <para>
///         A <c>Div</c> with a click. It has no focus, no key and no name for a screen reader: a <c>Button</c> has all three, and an
///         <c>A</c> goes somewhere.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial class Hero : Component
/// {
///     private bool _open;
///
///     protected override Component? Render() =>
///         Section.Id("hero").Class("hero", _open ? "open" : null)[
///             Img.Src("/hero.webp").Alt("The harbour at night").Loading(Loading.Lazy),
///             P["The ship is called ", Span.Lang("fr")["Les Embruns"], "."],
///             Button.AriaExpanded(_open).OnClick(() => _open = !_open)["More"],
///             Div.Hidden(!_open)[A.Href("/tickets")["Tickets"]]
///         ];
/// }
///     ]]></code>
/// </example>
/// <page address="elements" steps="none" description="Every HTML and SVG element in C#: attributes as typed steps, enums for fixed values, ARIA and data attributes, inline styles, and MDN's reference in the editor." title="Tags" group="Frontend" order="4" search="HTML and SVG elements in C#, typed from MDN" />
public abstract partial class Element : Component
{
    // A [Tag] element's tag and void-ness come from the generated table, by the id its entry (or its
    // constructor, for a type with one tag) stamped. Id 0 is "no tag", for an element that names its own.
    protected override string? TagName => RaskTags.Names[TagId];

    protected override bool SelfClosing => RaskTags.Void[TagId];

    // A tag this assembly generates from MDN is sealed and has no behaviour of its own — its handlers belong to
    // the component that rendered it — so it takes no render handle. The few Core elements that DO change their
    // own state (NavLink, and the bound form, input, select, textarea) say so; an element declared anywhere
    // else, the kit's included, keeps the default. Asked by type, not TagId: a type several tags share (td/th)
    // is stamped with its tag only after the handle is offered.
    private protected override bool OwnsRenderHandle => GetType().Assembly != CoreAssembly;

    private static readonly System.Reflection.Assembly CoreAssembly = typeof(Element).Assembly;

    // A tag's children are walked at serialization time (RenderChildren), never embedded in its cached
    // render result, so they never invalidate it. An element that names NO tag is drawn by its Render()
    // like any composite — a kit heading wraps what it is handed in markup of its own — so its children ARE
    // in that result, and serving it would show the children it was handed on an earlier render: its own
    // old ones, or, once its instance has moved to another place in its owner, another element's.
    private protected override bool BakesChildrenIntoRender => Children is not null && TagNameInternal is null;

    /// <summary>
    ///     The global <c>id</c> attribute — this element's unique identifier in the document. It is what a
    ///     <c>#fragment</c> link scrolls to, what a <c>label</c>'s <c>for</c> points at, and what
    ///     <c>aria-labelledby</c> / <c>aria-describedby</c> reference.
    ///     <para>
    ///         It must be unique across the whole page, so treat it as a scarce resource: reach for a class
    ///         or a <see cref="Data" /> attribute when you only need to find or style an element, and spend
    ///         an id where something else has to point at this one by name.
    ///     </para>
    ///     <see href="https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Global_attributes/id">MDN</see>
    /// </summary>
    public string? Id { get; set; }

    /// <summary>
    ///     The global <c>class</c> attribute — a space-separated list of class names, the usual hook for CSS
    ///     and for finding an element from script.
    ///     <para>
    ///         The whole string is the value, so composing one conditionally means composing the string:
    ///         <c>.Class(active ? "tab active" : "tab")</c>. Scoped CSS is applied separately and does not
    ///         go through here.
    ///     </para>
    ///     <see href="https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Global_attributes/class">MDN</see>
    /// </summary>
    public string? Class { get; set; }

    /// <summary>
    ///     The global <c>style</c> attribute — CSS declarations applied to this element alone.
    ///     <para>
    ///         Inline style beats every stylesheet rule short of <c>!important</c> and cannot be overridden
    ///         from a theme, so keep it for values only known at runtime (a computed width, a progress
    ///         offset) and put the rest in scoped CSS, where it stays themeable and cacheable.
    ///     </para>
    ///     <see href="https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Global_attributes/style">MDN</see>
    /// </summary>
    public string? Style { get; set; }

    /// <summary>
    ///     Custom <c>data-*</c> attributes. Each entry emits <c>data-{key}="{value}"</c> — the key verbatim,
    ///     the value HTML-encoded — so <c>.Data("test-id", "submit")</c> renders
    ///     <c>data-test-id="submit"</c>. A <see langword="null" /> value renders the attribute bare, the way
    ///     <c>disabled</c> is written; <c>""</c> renders <c>=""</c>, which is a different attribute.
    ///     A second step adds its names; the same name again takes the later value.
    ///     <para>
    ///         This is the supported place to hang your own metadata on an element — test hooks, values a
    ///         piece of interop JS reads back through <c>dataset</c>. Names must be lowercase and
    ///         hyphenated, never camelCase. <c>rask-key</c> is reserved: an entry by that name is never
    ///         written — keyed identity is <see cref="Component.Key" />'s alone.
    ///     </para>
    ///     <see href="https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Global_attributes/data-*">MDN</see>
    /// </summary>
    public IReadOnlyDictionary<string, string?>? Data { get; set; }

    // Accessibility, available on every element. `Aria` is the data-* model applied to ARIA: each
    // entry emits aria-{key}="{value}" (key verbatim, value HTML-encoded) — so an `Aria` entry of
    // label → Close renders aria-label="Close"; the typed Aria* steps, generated from the spec
    // (Component.AriaAttributes.cs), cover the vocabulary itself. `Role` and `TabIndex` are plain attributes (not aria-*,
    // so not expressible through the dictionary) but are core a11y affordances for custom widgets and
    // keyboard focus. All three are nullable → optional factory parameters, like the other HTML attrs.
    // Like Ref, their storage is hoisted into the lazy LiveState (a11y attrs are opt-in and rare), so
    // an element that sets none keeps `_live` null and pays no per-instance footprint for the feature.
    /// <summary>
    ///     The ARIA <c>role</c> — what this element *is* to assistive technology, when the tag alone does
    ///     not say it. A <c>div</c> wired up as a tab strip needs <c>.Role(AriaRole.Tablist)</c>; a
    ///     <see cref="HTMLButtonElement" /> already reports itself as a button and needs nothing.
    ///     <para>
    ///         Prefer the native element over a role every time one exists. A role changes only what is
    ///         announced — it does not bring the keyboard behaviour, focus handling or state the real
    ///         element has, so overriding semantics you have not also implemented makes a control less
    ///         usable, not more.
    ///     </para>
    ///     <see href="https://developer.mozilla.org/en-US/docs/Web/Accessibility/ARIA/Reference/Roles">MDN</see>
    /// </summary>
    public string? Role
    {
        get => RoleInternal;
        set => RoleInternal = value;
    }

    /// <summary>
    ///     The global <c>tabindex</c> attribute — whether, and where, this element sits in the keyboard tab
    ///     order. <c>0</c> makes it focusable in document order; <c>-1</c> makes it focusable only from
    ///     script (<c>.Focus()</c>), which is what a roving-focus widget or a scroll target wants.
    ///     <para>
    ///         A positive value jumps the element ahead of everything with <c>0</c>, across the entire page,
    ///         and is almost always a bug: it makes tab order depend on numbers scattered through unrelated
    ///         components. Order the markup instead.
    ///     </para>
    ///     <see href="https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Global_attributes/tabindex">MDN</see>
    /// </summary>
    public int? TabIndex
    {
        get => TabIndexInternal;
        set => TabIndexInternal = value;
    }

    /// <summary>
    ///     ARIA states and properties as a bag. Each entry emits <c>aria-{key}="{value}"</c> — the key verbatim,
    ///     the value HTML-encoded — so <c>.Aria("label", "Close")</c> renders <c>aria-label="Close"</c>. Every
    ///     attribute the spec defines is also a typed step (<see cref="AriaLabel" />, <see cref="AriaExpanded" />,
    ///     …), which renders first; the bag's entry for a key a typed step wrote is skipped, and so is one with no value.
    ///     <para>
    ///         State belongs here, not just labels: <c>aria-expanded</c>, <c>aria-selected</c> and
    ///         <c>aria-checked</c> have to be re-rendered as the value changes, or a screen-reader user is
    ///         told the opposite of what is on screen. Only reach for <c>aria-label</c> when there is no
    ///         visible text to point at with <c>aria-labelledby</c> — a visible label serves everyone.
    ///     </para>
    ///     <see href="https://developer.mozilla.org/en-US/docs/Web/Accessibility/ARIA/Reference/Attributes">MDN</see>
    /// </summary>
    public IReadOnlyDictionary<string, string?>? Aria
    {
        get => AriaInternal;
        set => AriaInternal = value;
    }

    /// <summary>
    ///     The global <c>title</c> attribute — advisory text the browser shows as a tooltip on hover.
    ///     Useful wherever a cell shows an abbreviated value and the precise one belongs behind it: a
    ///     relative timestamp over the exact instant, a truncated string over its full text.
    ///     <para>
    ///         Not a substitute for a label. <c>title</c> is invisible to touch users, unreliable for
    ///         screen readers, and cannot be focused — so it may carry supplementary detail, never the
    ///         only copy of something the user needs. For an accessible name use <see cref="Aria" />.
    ///     </para>
    ///     <para>
    ///         Declared last among Element's own properties on purpose. Factory parameters are ordered
    ///         derived-first, then by declaration span, so inserting this next to <see cref="Style" />
    ///         would have shifted the positional index of Data/Role/TabIndex/Aria for every element in
    ///         the framework — a silent source break for anyone passing them positionally.
    ///     </para>
    /// </summary>
    public string? Title { get; set; }

    // A stable DOM handle for JS interop. When set, emits data-rask-ref="{id}" in the data-* group, and
    // the client reviver resolves an ElementRef arg to this element via [data-rask-ref="..."].
    // Storage is hoisted into the lazy LiveState (ElementRefInternal) so a ref-less element keeps
    // `_live` null and adds zero footprint — direct fields on Element are what the LiveState hoist
    // exists to avoid. The generator special-cases ElementRef to an optional factory parameter,
    // available on every element.
    /// <summary>
    ///     A stable handle on the rendered DOM node, for the cases that genuinely need one — focusing an
    ///     input, measuring a box, handing the element to a JS library. Create it once in a field
    ///     (<c>new ElementRef&lt;HTMLInputElement&gt;()</c>, whose MDN members you then call: <c>Focus()</c>), set it
    ///     here, and it survives re-renders; the client resolves it through the <c>data-rask-ref</c> attribute this
    ///     emits. A typed ref on an element of another type throws.
    ///     <para>
    ///         It is a way *out* of the render model, so it is not the tool for changing what is on screen:
    ///         anything you write to the DOM by hand is invisible to the diff and is overwritten by the next
    ///         render. Drive appearance from state and keep the ref for what only the real node can answer.
    ///     </para>
    /// </summary>
    public ElementRef? Ref
    {
        get => ElementRefInternal;
        set
        {
            value?.AttachTo(this);
            ElementRefInternal = value;
        }
    }

    // Native HTML5 drag-and-drop attribute, available on every element. `Draggable` emits
    // draggable="true" (nullable so it stays an optional factory param, as the other
    // HTML attrs). The drag *handlers* (OnDragStart/Over/Drop/End plus drag/dragenter/dragleave) live on
    // the unified GlobalEventHandlers surface in Element.Events.cs, like every other event.
    // Backed by two bits of the base Component flags byte (present + value) instead of a dedicated
    // Nullable<bool> field, so a drag-less element carries no extra slot — see Component._flags.
    private const byte FlagDraggablePresent = 1 << 1;
    private const byte FlagDraggableValue = 1 << 2;

    /// <summary>
    ///     The global <c>draggable</c> attribute — marks this element as a drag source for native HTML
    ///     drag-and-drop. Set it together with an <c>OnDragStart</c> handler that puts something on the
    ///     data transfer, or the drag starts and carries nothing.
    ///     <para>
    ///         Native drag-and-drop is a pointer gesture with no keyboard or touch equivalent, so whatever
    ///         it does must also be reachable another way — a menu item, a pair of move buttons. It is an
    ///         accelerator, never the only route.
    ///     </para>
    ///     <see href="https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Global_attributes/draggable">MDN</see>
    /// </summary>
    public bool? Draggable
    {
        get => GetFlag(FlagDraggablePresent) ? GetFlag(FlagDraggableValue) : null;
        set
        {
            SetFlag(FlagDraggablePresent, value.HasValue);
            SetFlag(FlagDraggableValue, value.GetValueOrDefault());
        }
    }

    // The rest of HTML's global attributes (#693). Before these, everything MDN lists as global beyond
    // id/class/style/title/data-*/role/tabindex/aria-*/draggable was UNREACHABLE — not verbose, impossible,
    // because there was no escape hatch either. The sharpest case was `lang`: it existed on <html> only, so
    // the page language worked and a phrase inside it did not, which is WCAG 3.1.2 (Language of Parts).
    //
    // Storage follows what each one costs. Hidden/Inert take two bits each of the flags byte (present +
    // value) like Draggable, because `hidden` is common and allocating a LiveState for it would be a
    // regression. The others hoist into the lazy LiveState like Role/TabIndex/Aria: opt-in and rare, so an
    // element naming none keeps `_live` null and pays nothing.
    // Bits 4-7. The byte is SHARED with Component's own flags — 0 is FlagReadsAmbientState and 3 is
    // FlagCallbackAssigned — so these must start above the last one Component claims. Landing on bit 3
    // made setting `Hidden` mark the element as having a callback, which no test in either change could
    // see alone: the two arrived in separate PRs and only collided once composed. This fills the byte —
    // the next flag needs it widened.
    private const byte FlagHiddenPresent = 1 << 4;
    private const byte FlagHiddenValue = 1 << 5;
    private const byte FlagInertPresent = 1 << 6;
    private const byte FlagInertValue = 1 << 7;

    /// <summary>
    ///     The global <c>lang</c> attribute — the language of this element's content, as a BCP 47 tag
    ///     (<c>"en"</c>, <c>"en-GB"</c>, <c>"cy"</c>).
    ///     <para>
    ///         Set it on any run of text in a different language from the page. A screen reader switches
    ///         pronunciation on it, and without it a French quotation inside an English page is read with
    ///         English phonetics — which is
    ///         <see href="https://www.w3.org/WAI/WCAG21/Understanding/language-of-parts">WCAG 3.1.2</see>.
    ///     </para>
    ///     <see href="https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Global_attributes/lang">MDN</see>
    /// </summary>
    public string? Lang
    {
        get => LangInternal;
        set => LangInternal = value;
    }

    /// <summary>
    ///     The global <c>dir</c> attribute — text direction: <see cref="Core.Dir.Ltr" />, <see cref="Core.Dir.Rtl" />, or
    ///     <see cref="Core.Dir.Auto" /> to let the browser decide from the first strongly-typed character.
    ///     <para>
    ///         <c>Auto</c> is the right choice for user-supplied text whose language you do not know at
    ///         render time — a name, a comment, a search query.
    ///     </para>
    ///     <see href="https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Global_attributes/dir">MDN</see>
    /// </summary>
    public Dir? Dir
    {
        get => DirInternal;
        set => DirInternal = value;
    }

    /// <summary>
    ///     The global <c>hidden</c> attribute — hides the element from every presentation, including
    ///     assistive technology.
    ///     <para>
    ///         Prefer this to inventing a display-none class: a class hides it visually while leaving it in
    ///         the accessibility tree, which is how a screen reader ends up announcing something invisible.
    ///         Note CSS can override it, so a stylesheet setting <c>display</c> on the same element wins.
    ///     </para>
    ///     <see href="https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Global_attributes/hidden">MDN</see>
    /// </summary>
    public bool? Hidden
    {
        get => GetFlag(FlagHiddenPresent) ? GetFlag(FlagHiddenValue) : null;
        set
        {
            SetFlag(FlagHiddenPresent, value.HasValue);
            SetFlag(FlagHiddenValue, value.GetValueOrDefault());
        }
    }

    /// <summary>
    ///     The global <c>inert</c> attribute — makes this element and its whole subtree unfocusable,
    ///     unclickable and invisible to assistive technology.
    ///     <para>
    ///         This is the correct primitive behind a modal: mark everything OUTSIDE the dialog inert and
    ///         focus can no longer escape it. Hand-rolled focus traps are where keyboard users get stuck.
    ///     </para>
    ///     <see href="https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Global_attributes/inert">MDN</see>
    /// </summary>
    public bool? Inert
    {
        get => GetFlag(FlagInertPresent) ? GetFlag(FlagInertValue) : null;
        set
        {
            SetFlag(FlagInertPresent, value.HasValue);
            SetFlag(FlagInertValue, value.GetValueOrDefault());
        }
    }

    /// <summary>
    ///     The global <c>popover</c> attribute — makes this element a popover: <see cref="Core.Popover.Auto" />
    ///     (light-dismiss, closes others), <see cref="Core.Popover.Manual" />, or <see cref="Core.Popover.Hint" />.
    ///     <para>
    ///         The browser handles the top layer, dismissal and focus. Pair it with
    ///         <c>Button.PopoverTarget</c>, which opens it without a line of JavaScript.
    ///     </para>
    ///     <see href="https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Global_attributes/popover">MDN</see>
    /// </summary>
    public Popover? Popover
    {
        get => PopoverInternal;
        set => PopoverInternal = value;
    }

    /// <summary>
    ///     The global <c>contenteditable</c> attribute — <see cref="Core.ContentEditable.True" />,
    ///     <see cref="Core.ContentEditable.False" /> or <see cref="Core.ContentEditable.PlaintextOnly" />. Not a
    ///     <c>bool?</c>, because the third value is the one most editors actually want.
    ///     <see href="https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Global_attributes/contenteditable">MDN</see>
    /// </summary>
    public ContentEditable? ContentEditable
    {
        get => ContentEditableInternal;
        set => ContentEditableInternal = value;
    }

    /// <summary>
    ///     The global <c>spellcheck</c> attribute — whether to spell- and grammar-check editable content.
    ///     <see href="https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Global_attributes/spellcheck">MDN</see>
    /// </summary>
    public bool? Spellcheck
    {
        get => SpellcheckInternal;
        set => SpellcheckInternal = value;
    }

    /// <summary>
    ///     The global <c>translate</c> attribute — whether translation tools should translate this
    ///     element's text. Set <c>false</c> on a product name, a code sample or a username.
    ///     <see href="https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Global_attributes/translate">MDN</see>
    /// </summary>
    public bool? Translate
    {
        get => TranslateInternal;
        set => TranslateInternal = value;
    }

    /// <summary>
    ///     The escape hatch for every global HTML attribute this class does not name — <c>lang</c>,
    ///     <c>dir</c>, <c>hidden</c>, <c>inert</c>, <c>popover</c>, <c>contenteditable</c>,
    ///     <c>inputmode</c>, microdata, and anything vendor or experimental. Each entry emits
    ///     <c>{key}="{value}"</c> with the value HTML-encoded: <c>.Attributes(new() { ["lang"] = "fr" })</c>.
    ///     <para>
    ///         <c>lang</c> and <c>dir</c> are the ones that matter most: WCAG 3.1.2 (Language of Parts)
    ///         needs a phrase in another language marked on the element that changes language, and before
    ///         this there was no way to write it anywhere but <c>&lt;html&gt;</c>.
    ///     </para>
    ///     <para>
    ///         A <see langword="null" /> value renders the attribute bare (<c>&lt;div hidden&gt;</c>), the
    ///         same rule <see cref="Data" /> follows. Declared last, and stored on the lazy LiveState, so an
    ///         element that sets none pays a single null reference and no factory parameter moves.
    ///     </para>
    ///     <see href="https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Global_attributes">MDN</see>
    /// </summary>
    public IReadOnlyDictionary<string, string?>? Attributes
    {
        get => ExtraAttrsInternal;
        set => ExtraAttrsInternal = value;
    }

    // Subclasses transform the `class` attribute value without re-implementing the universal
    // id/class/style/data-* walk. NavLink overrides this to splice in its active class.
    protected virtual string? ResolveClass() => Class;

    // A bound control is invalid when its form says so: a message under its field, or a failure told under
    // another field that marks this one. Called ahead of the universal attributes, so aria-invalid lands in
    // its documented place. `said` remembers that the mark is the form's: it goes when the form's does, and
    // an aria-invalid the author wrote is left alone. A later render may have put the member back to what the author wrote,
    // nothing, so the mark is made again for as long as the form says it.
    private protected void SayInvalid(Forms.EditContext? form, Forms.FieldIdentifier field, ref bool said)
    {
        var invalid = form is not null && form.IsInvalid(field);
        if (invalid && AriaInvalid is null)
        {
            AriaInvalid = Core.AriaInvalid.True;
            said = true;
        }
        else if (!invalid && said)
        {
            AriaInvalid = null;
            said = false;
        }
    }

    // A bound control says its field must be filled when RaskValidation.IsRequired does: the model's type
    // registered it, or the member's own type cannot be left empty. Only aria-required, never the native `required`, which would
    // switch the browser's own validation bubble on. Called ahead of the universal attributes, as SayInvalid,
    // and an aria-required the author wrote, typed or in a bag, is left alone.
    private protected void SayRequired(Forms.ExpressionAccessor.Accessor bound, ref bool said)
    {
        var required = Forms.RaskValidation.IsRequired(bound);
        if (required && AriaRequired is null && !AuthorSaysRequired())
        {
            AriaRequired = true;
            said = true;
        }
        else if (!required && said)
        {
            AriaRequired = null;
            said = false;
        }
    }

    // A bound text control is given the fewest characters its field may hold (RaskValidation.RegisterFieldShapes) as its
    // minlength, and one for a one-time code the most, as its maxlength — unless the author set them. Each returns what the
    // control's attribute is to be; `said` remembers that the value is the framework's, so it is taken off again once
    // the field has no such length any more.
    private protected static int? SaidMaxLength(Forms.ExpressionAccessor.Accessor bound, int? current, bool applies, ref bool said) =>
        SaidLength(applies ? Forms.RaskValidation.MaxLengthOf(bound) : null, current, ref said);

    private protected static int? SaidMinLength(Forms.ExpressionAccessor.Accessor bound, int? current, bool applies, ref bool said) =>
        SaidLength(applies ? Forms.RaskValidation.MinLengthOf(bound) : null, current, ref said);

    private static int? SaidLength(int? length, int? current, ref bool said)
    {
        if (length is { } given && (current is null || said))
        {
            said = true;
            return given;
        }

        if (length is null && said)
        {
            said = false;
            return null;
        }

        return current;
    }

    // A bound control typed into is drawn read-only when its field's shape says the member is not edited
    // ([Editable(false)]), or the work in flight may not write it (RegisterReadOnlyFields). What the author set true stays; `said` remembers a true that is the framework's, so it is
    // taken off again once the field is edited after all.
    private protected static bool? SaidReadOnly(Forms.ExpressionAccessor.Accessor bound, bool? current, bool applies, ref bool said)
    {
        var shaped = applies && (Forms.RaskValidation.ShapeOf(bound) is { ReadOnly: true } || Forms.RaskValidation.IsReadOnly(bound));
        if (shaped && current is not true)
        {
            said = true;
            return true;
        }

        if (!shaped && said)
        {
            said = false;
            return null;
        }

        return current;
    }

    // A bound text control whose field is kept in capitals (a value object declared `Upper: true`) shows what is typed in
    // them: `text-transform:uppercase`, unless the author styled it, or a class says it already (the kit's `uppercase`),
    // and one kept in small letters (`Lower: true`) the same, in `lowercase`. `said` remembers that the style is the
    // framework's, so it is taken off again once the field is not kept so.
    private protected string? SaidCase(Forms.ExpressionAccessor.Accessor bound, bool applies, ref bool said)
    {
        var (style, utility) = applies ? KeptCase(Forms.RaskValidation.ShapeOf(bound)) : (null, null);
        var shaped = style is not null && !ClassSays(utility!);
        if (shaped && (Style is null || said))
        {
            said = true;
            return style;
        }

        if (!shaped && said)
        {
            said = false;
            return null;
        }

        return Style;
    }

    // The style a field kept in one case draws its text in, and the utility class that says the same.
    private static (string? Style, string? Utility) KeptCase(Forms.FieldShape? shape) =>
        shape switch
        {
            { Upper: true } => ("text-transform:uppercase", "uppercase"),
            { Lower: true } => ("text-transform:lowercase", "lowercase"),
            _ => (null, null),
        };

    private bool ClassSays(string name) =>
        Class is { } written && written.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(name, StringComparer.Ordinal);

    private bool AuthorSaysRequired() =>
        (Aria?.ContainsKey("required") ?? false) || (Attributes?.ContainsKey("aria-required") ?? false);

    // The universal attributes, in the documented order: id, class, style, title, the plain globals, data-*,
    // role, tabindex, aria-*, then Attributes. A subclass's tag-specific attrs follow (after base.WriteAttributes).
    protected override void WriteAttributes(StringBuilder sb)
    {
        WriteIdentityAttributes(sb);
        WritePlainGlobalAttributes(sb);
        WriteDataGroup(sb);
        WriteAccessibilityGroup(sb);
    }

    private void WriteIdentityAttributes(StringBuilder sb)
    {
        if (Id is not null)
        {
            AppendAttr(sb, "id", Id);
        }

        var cls = ResolveClass();
        if (cls is not null)
        {
            AppendAttr(sb, "class", cls);
        }

        if (Style is not null)
        {
            AppendAttr(sb, "style", Style);
        }

        // Slotted with the other plain global attributes (id/class/style) and ahead of the prefixed
        // data-*/aria-* groups, so the documented order stays "globals first, grouped".
        if (Title is not null)
        {
            AppendAttr(sb, "title", Title);
        }
    }

    private void WritePlainGlobalAttributes(StringBuilder sb)
    {
        // The remaining plain global attributes, slotted with the other plain ones (id/class/style/title)
        // and ahead of the prefixed data-*/aria-* groups, so the documented order stays "globals first,
        // grouped".
        //
        // Hidden/Inert read two flag bits each. The other six hang off one lazily-allocated side object
        // (Component.GlobalAttrs), read ONCE into a local here rather than walked per attribute — so an
        // element naming none of them tests a null local and allocates nothing, and one that names any
        // pays a single field load for the lot.
        var globals = GlobalAttrsInternal;
        if (globals?.Lang is { } lang)
        {
            AppendAttr(sb, "lang", lang);
        }

        if (globals?.Dir is { } dir)
        {
            AppendAttr(sb, "dir", KeywordText.Of(dir));
        }

        if (Hidden is true)
        {
            AppendAttr(sb, "hidden", null);
        }

        if (Inert is true)
        {
            AppendAttr(sb, "inert", null);
        }

        if (globals?.Popover is { } popover)
        {
            AppendAttr(sb, "popover", KeywordText.Of(popover));
        }

        if (globals?.ContentEditable is { } contentEditable)
        {
            AppendAttr(sb, "contenteditable", KeywordText.Of(contentEditable));
        }

        if (globals?.Spellcheck is { } spellcheck)
        {
            AppendAttr(sb, "spellcheck", spellcheck ? "true" : "false");
        }

        if (globals?.Translate is { } translate)
        {
            AppendAttr(sb, "translate", translate ? "yes" : "no");
        }
    }

    // data-rask-key for the element's own Key. The documented keys — int, long, Guid — format into the builder
    // in place, as KeyString spells them (invariant digits, Guid "D") and never needing encoding; the string
    // is built only for a frame writer, which keeps the value to diff against.
    private void AppendOwnKey(StringBuilder sb)
    {
        if (Key is int or long or Guid && FrameSinkScope.Current is null)
        {
            Span<char> buffer = stackalloc char[36]; // a Guid "D" is 36; long.MinValue is 20
            _ = ((ISpanFormattable)Key).TryFormat(buffer, out var written, default, CultureInfo.InvariantCulture);
            sb.Append(" data-rask-key=\"").Append(buffer[..written]).Append('"');
            return;
        }

        AppendAttr(sb, "data-", "rask-key", KeyString);
    }

    // The data-* name Key owns (data-rask-key). A Data bag entry by that name is dropped.
    private const string ReservedKeyData = "rask-key";

    private void WriteDataGroup(StringBuilder sb)
    {
        // Effective keyed-list identity: this element's own Key, else a key forwarded from a
        // transparent ancestor component (Consume clears the slot so only the FIRST element
        // adopts it). Emitted in the data-* group below so FrameDiffer.ExtractRaskKey finds it
        // among the leading attribute frames.
        var forwarded = KeyForwardScope.Consume();

        if (Data is not null)
        {
            // `rask-key` is reserved for Key: a Data entry by that name is never written, so the
            // keyed identity has exactly one source and the attribute is never duplicated.
            AppendPrefixedAttrs(sb, "data-", Data, ReservedKeyData);
        }

        if (Key is not null)
        {
            AppendOwnKey(sb);
        }
        else if (forwarded is not null)
        {
            AppendAttr(sb, "data-", "rask-key", forwarded);
        }

        // Element ref handle (JS interop): a data-* attribute, emitted alongside rask-key so it
        // sits in the universal data-* group, before drag hooks and tag-specifics.
        if (Ref is { } elementRef)
        {
            AppendAttr(sb, "data-", "rask-ref", elementRef.Id);
            elementRef.RenderedIn(LiveRenderContext.CurrentSync?.Handle);
        }

        // Drag-and-drop: a universal attribute (draggable) plus the data-rask-on-drag* handler
        // hooks. Emitted here in the universal section, before subclass tag-specifics (which run
        // after base.WriteAttributes). Unset (null / no handler) emits nothing.
        if (Draggable is true)
        {
            AppendAttr(sb, "draggable", "true");
        }

        WriteConfirm(sb);

        // The full GlobalEventHandlers surface — drag, keyboard, click, scroll, mouse, pointer, touch,
        // focus, clipboard, wheel — is emitted by EmitDomEvents in one fixed order from the unified
        // DomEvents store (see Element.Events.cs). data-rask-on-* hooks register a handler id per wired
        // event; a plain element with no handlers early-outs in one null check.
        if (LiveRenderContext.CurrentSync is { } ctx)
        {
            EmitDomEvents(sb, ctx);
        }
    }

    private void WriteAccessibilityGroup(StringBuilder sb)
    {
        // Accessibility group: after data-*, before the Attributes escape hatch and any subclass
        // tag-specific attrs (those run after base.WriteAttributes). Documented order in full:
        // id, class, style, title, the plain globals (lang, dir, hidden, inert, popover,
        // contenteditable, spellcheck, translate), data-*, role, tabindex, aria-* (typed, then the Aria
        // bag), Attributes, then tag-specific.
        if (Role is not null)
        {
            AppendAttr(sb, "role", Role);
        }

        if (TabIndex is { } tabIndex)
        {
            AppendAttr(sb, "tabindex", tabIndex);
        }

        // The typed Aria* properties first, in the spec's alphabetical order; then the bag, less any key a typed
        // property already wrote, so an attribute is never written twice.
        var typed = AriaAttrsInternal;
        typed?.Write(sb);

        if (Aria is not null)
        {
            AppendPrefixedAttrs(sb, "aria-", Aria, skipKey: null, typed);
        }

        // Last in the universal block, so the documented order still reads "globals first, grouped" and a
        // subclass's tag-specific attrs still follow everything here. One null check on an element that
        // sets none, and an unprefixed pass through the same emitter data-*/aria-* use.
        if (ExtraAttrsInternal is { } extra)
        {
            AppendPrefixedAttrs(sb, string.Empty, extra, skipKey: null);
        }

    }

    // Emit each entry of a data-*/aria-* bag as "{prefix}{key}=\"{value}\"". Iterating a concrete
    // Dictionary<,> uses its struct enumerator (no allocation); foreach over the
    // IReadOnlyDictionary interface instead boxes an enumerator on every render of an element that
    // carries a Data or Aria bag — the common literal (`new() { ... }`) is a Dictionary, so it
    // takes the fast path. `skipKey`, when set, drops one entry (the reserved Data["rask-key"]), and
    // `shadow`, when set, drops every aria-* entry a typed Aria* property already wrote. A key that is no attribute
    // name (AttributeName) is never written: a name has no escape, so it would end the tag's name and write markup.
    private static void AppendPrefixedAttrs(StringBuilder sb, string prefix,
        IReadOnlyDictionary<string, string?> map, string? skipKey, AriaAttrs? shadow = null)
    {
        // The bag `.Data("test-id", "primary")` builds. Written straight from its fields — it has no
        // struct enumerator to borrow, so without this branch the single-attribute case would trade
        // Dictionary's three allocations for a boxed enumerator on every render.
        if (map is AttrBag bag)
        {
            if (Keeps(prefix, bag.Name0, bag.Value0, skipKey, shadow))
            {
                AppendAttr(sb, prefix, bag.Name0, bag.Value0);
            }

            if (bag.Rest is { } rest)
            {
#pragma warning disable S3267 // hot path: no enumerator/closure allocation
                foreach (var kv in rest)
#pragma warning restore S3267
                {
                    if (Keeps(prefix, kv.Key, kv.Value, skipKey, shadow))
                    {
                        AppendAttr(sb, prefix, kv.Key, kv.Value);
                    }
                }
            }

            return;
        }

        if (map is Dictionary<string, string?> dict)
        {
#pragma warning disable S3267 // hot path: no enumerator/closure allocation
            foreach (var kv in dict)
#pragma warning restore S3267
            {
                if (Keeps(prefix, kv.Key, kv.Value, skipKey, shadow))
                {
                    AppendAttr(sb, prefix, kv.Key, kv.Value);
                }
            }
        }
        else
        {
#pragma warning disable S3267 // hot path: no enumerator/closure allocation
            foreach (var kv in map)
#pragma warning restore S3267
            {
                if (Keeps(prefix, kv.Key, kv.Value, skipKey, shadow))
                {
                    AppendAttr(sb, prefix, kv.Key, kv.Value);
                }
            }
        }
    }

    // An `aria-` attribute always has a value: one with none to say (`.Aria("describedby", hint?.Id)`) is not written.
    private static bool Keeps(string prefix, string key, string? value, string? skipKey, AriaAttrs? shadow) =>
        (value is not null || !string.Equals(prefix, "aria-", StringComparison.Ordinal)) &&
        (skipKey is null || !string.Equals(key, skipKey, StringComparison.Ordinal))
        && (shadow is null || !shadow.Shadows(key))
        && AttributeName.Writes(prefix, key);
}
