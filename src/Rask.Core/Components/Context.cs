using Rask.Core.Live;

namespace Rask.Core.Components;

/// <summary>
///     Hands a value to everything below it on the page, whatever stands between: the theme, the open order, the unit prices are shown in.
/// </summary>
/// <remarks>
///     <para>
///         The nearest value of that type is the one that is read. <c>Context.Get&lt;Theme&gt;()</c> is <c>null</c> where nobody provides
///         one, and <c>Context.Required&lt;Theme&gt;()</c> throws. Whoever read it is drawn again when it changes. A value provided as a class
///         can be read as an interface of it, and a <c>Name</c> tells two values of one type apart.
///     </para>
///     <code source="ContextThemeDemo.cs">https://rask.sh/docs/guides/context/</code>
///     <para><b>The common mistake</b></para>
///     <para>
///         Reading it in a handler or after an <c>await</c>. It is there while <c>Render</c> runs and no longer: read it there, and give the
///         handler what was read.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using Rask.Core.Components;
///
/// public sealed record Theme(string Name, bool Dark);
///
/// public sealed partial class Shell : Component
/// {
///     private Theme _theme = new("Day", Dark: false);
///
///     protected override Component? Render() =>
///         Context.Provide(_theme)[
///             Button.OnClick(() => _theme = new("Night", Dark: true))["Night"],
///             Badge
///         ];
/// }
///
/// public sealed partial class Badge : Component
/// {
///     protected override Component? Render() => Span[Context.Required<Theme>().Name];
/// }
///     ]]></code>
/// </example>
/// <page address="context" title="Values for everything below" steps="none" group="Frontend" order="2" search="Pass a value down a C# component tree" />
[SkipFactory]
public sealed class Context : Component
{
    /// <summary>The provided value (boxed when a value type). May be null for reference types.</summary>
    public object? Value { get; set; }

    /// <summary>The declared type the value is provided as — the key consumers match against.</summary>
    public Type ValueType { get; set; } = typeof(object);

    /// <summary>
    ///     Optional disambiguator. When set, only reads passing the same name resolve to this
    ///     provider, letting two providers of the same type coexist.
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    ///     Provide <paramref name="Value" /> of type <typeparamref name="TValue" /> to the whole
    ///     descendant subtree. Attach the subtree with the children indexer:
    ///     <c>Context.Provide&lt;Theme&gt;(Value: dark)[ … ]</c>. The runtime stays type-erased
    ///     (only <c>typeof(TValue)</c> plus a boxing assignment — no reflection over members), so
    ///     it is trim-safe. PascalCase parameter names match the generated-factory call style.
    /// </summary>
    public static Context Provide<TValue>(TValue Value, string? Name = null, object? Key = null) =>
        new() { Value = Value, ValueType = typeof(TValue), Name = Name, Key = Key };

    /// <summary>
    ///     The nearest provided value of type <typeparamref name="T" /> (optionally matched by
    ///     <paramref name="name" />), or <c>default</c> when none is in scope. A provider that
    ///     explicitly supplies a null reference still resolves (returns null), distinct from
    ///     "no provider".
    /// </summary>
    public static T? Get<T>(string? name = null)
    {
        MarkConsumer(typeof(T), name);
        return ContextStack.TryGet(typeof(T), name, out var value) ? (T?)value : default;
    }

    /// <summary>
    ///     The nearest provided value of type <typeparamref name="T" /> (optionally by
    ///     <paramref name="name" />), throwing <see cref="InvalidOperationException" /> when no
    ///     enclosing provider exists.
    /// </summary>
    public static T Required<T>(string? name = null)
    {
        MarkConsumer(typeof(T), name);
        if (ContextStack.TryGet(typeof(T), name, out var value))
        {
            return (T)value!;
        }

        var named = name is null ? "" : $" named '{name}'";
        throw new InvalidOperationException(
            $"No context value of type '{typeof(T)}'{named} is available. " +
            $"Provide one with Context.Provide<{typeof(T).Name}>(value)[ … ] on an ancestor.");
    }

    /// <summary>
    ///     <c>true</c> when a value of type <typeparamref name="T" /> (optionally by
    ///     <paramref name="name" />) is provided by an enclosing <see cref="Context" />. Like
    ///     <see cref="Get{T}" />, marks the caller a context consumer so it re-renders when an
    ///     ancestor begins/stops providing the value — otherwise a component that gates purely on
    ///     <c>Has</c> would be render-cached and show stale UI when the provider appears or leaves.
    /// </summary>
    public static bool Has<T>(string? name = null)
    {
        MarkConsumer(typeof(T), name);
        return ContextStack.TryGet(typeof(T), name, out _);
    }

    // A read outside a live render (a handler, a ToHtml) marks nothing and is not a devtools read: no component is
    // rendering to own it.
    private static void MarkConsumer(Type requested, string? name)
    {
        if (LiveRenderContext.CurrentSync is not { } live)
        {
            return;
        }

        live.MarkCurrentReadsAmbientState();
        RaskDevToolsHook.Active?.ContextRead(live.WalkParent, requested, name);
    }
}
