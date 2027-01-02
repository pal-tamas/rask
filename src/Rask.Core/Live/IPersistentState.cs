using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization.Metadata;

namespace Rask.Core.Live;

/// <summary>
///     What an open page keeps when its server is replaced. The browser connects to the new one, and the page is built again at its
///     address with what it put here; the reader stays where they were.
/// </summary>
/// <remarks>
///     <para>
///         The address alone brings the page back, so what stands in the query needs nothing. Put here what does not: a step, a
///         selection, a filter. Name ids and choices, not data, which the page reads again; there is room for 16 KB. What was typed into
///         a field with a <c>Name</c> comes back too, unless the new page shows another value there.
///     </para>
///     <para>
///         The record travels in the browser, sealed with the app's keys and for this user alone, for an hour. The keys must outlive the
///         server: <c>rask deploy</c> keeps them on its volume, elsewhere name a place in <c>Rask:DataProtection:KeyPath</c>.
///     </para>
///     <para><b>A tab nobody looks at</b></para>
///     <para>
///         After five minutes out of sight a tab lets go of its page on the server, and gets it back in the same way when it is shown. One
///         with something typed, something playing or something running keeps it.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Testing a deploy on a page that shows only what it read. Put a half-done form through it: what is in no field, no address and
///         not here is gone.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial class Wizard(IPersistentState state) : Component
/// {
///     private int _step;
///
///     protected override Task OnMount()
///     {
///         state.TryGet("step", out _step);
///         return Task.CompletedTask;
///     }
///
///     protected override Component? Render() => [H1[$"Step {_step + 1}"], Button.OnClick(Next)["Next"]];
///
///     private void Next()
///     {
///         _step++;
///         state.Persist("step", _step);
///     }
/// }
///     ]]></code>
/// </example>
/// <page address="surviving-a-deploy" title="What survives a deploy" group="Deploy &amp; operate" order="6" steps="none" members="IPersistentState" description="A deploy replaces the server while pages are open: the browser connects to the new one and the page is built again, with the state it was told to keep." search="Keep open pages and their state across a deploy" />
public interface IPersistentState
{
    /// <summary>Records <paramref name="value" /> under <paramref name="key" />, replacing any previous value.</summary>
    [RequiresUnreferencedCode(PersistentState.TrimWarning)]
    [RequiresDynamicCode(PersistentState.TrimWarning)]
    void Persist<T>(string key, T value);

    /// <summary>Records <paramref name="value" /> using a source-generated <paramref name="typeInfo" /> (trim-/AOT-safe).</summary>
    void Persist<T>(string key, T value, JsonTypeInfo<T> typeInfo);

    /// <summary>
    ///     Reads back a value recorded before the page was rebuilt. Returns <c>false</c> when the key was
    ///     never written, and when the stored JSON cannot be read as <typeparamref name="T" /> at all —
    ///     which is what a deploy that changed the type behind a key looks like from here. Treat a
    ///     <c>false</c> as "no value", never as an error.
    /// </summary>
    /// <remarks>
    ///     A shape that is merely <em>different</em> rather than unreadable is not a miss: System.Text.Json
    ///     fills what it cannot find with defaults, so renaming a property on a persisted type gives you a
    ///     successfully-read object with a null in it, from a token the previous deploy wrote. If you need
    ///     to change a persisted type, change its key too — that turns an ambiguous half-read into a clean
    ///     miss you can handle.
    /// </remarks>
    [RequiresUnreferencedCode(PersistentState.TrimWarning)]
    [RequiresDynamicCode(PersistentState.TrimWarning)]
    bool TryGet<T>(string key, out T? value);

    /// <summary>Reads back a value using a source-generated <paramref name="typeInfo" /> (trim-/AOT-safe).</summary>
    bool TryGet<T>(string key, JsonTypeInfo<T> typeInfo, out T? value);

    /// <summary>Drops <paramref name="key" />. Returns <c>true</c> if it was present.</summary>
    bool Remove(string key);

    /// <summary>Drops every key.</summary>
    void Clear();
}
