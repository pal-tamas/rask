namespace Rask.Core.Browser;

/// <summary>
///     A store of keys and values in the browser that is far larger than <c>LocalStorage</c> and never blocks the page: hundreds of
///     megabytes where <c>LocalStorage</c> has about five. Keep app data on the device for an offline start, as text or as bytes.
/// </summary>
/// <remarks>
///     <para>
///         Inject <see cref="IIndexedDb" /> through the constructor of a component, open a named store, and read and write. It
///         works the same on a server and in WebAssembly. For several tables, indexes or a cursor, call the browser's own
///         <c>IndexedDB</c> from <see href="https://rask.sh/docs/guides/web-apis/">its members</see> instead: this is the key and
///         value use of it. It runs <see href="https://rask.sh/docs/guides/browser-apis/">live among the browser
///         demos</see>.
///     </para>
///     <para><b>Text and bytes</b></para>
///     <para>
///         <c>Set</c> and <c>Get</c> keep a string, so store your own objects as JSON. <c>SetBytes</c> and <c>GetBytes</c> keep a
///         <c>byte[]</c>, for an image, a compressed blob or a database file. Read a key with the kind of accessor that wrote it.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Reading with <c>GetBytes</c> a key that <c>Set</c> wrote, or the other way round. Choose one kind for each key. Call from
///         an event handler or a lifecycle method, never from <c>Render()</c>, and gate on <c>IsSupported()</c> where a private
///         window may lack the store.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial class Drafts(IIndexedDb db) : Component
/// {
///     private string? _note;
///
///     protected override async Task OnFirstRender()
///     {
///         var store = await db.OpenStore("drafts");
///         _note = await store.Get("note");                    // null if there is none
///     }
///
///     private async Task Save(byte[] thumbnail)
///     {
///         var store = await db.OpenStore("drafts");
///         await store.Set("note", "hi");                      // text
///         await store.SetBytes("thumbnail", thumbnail);       // bytes
///         var png = await store.GetBytes("thumbnail");        // the same kind that wrote it
///     }
///
///     protected override Component? Render() => P[_note ?? "no note"];
/// }
///     ]]></code>
/// </example>
/// <page address="indexeddb" description="Keep text and bytes in the browser's IndexedDB from C#, far beyond localStorage, through a small async key and value store on every host." title="IndexedDB" group="Browser &amp; devices" order="5" members="IKeyValueStore" search="IndexedDB key and value store in C#, text and bytes" />
public interface IIndexedDb
{
    /// <summary>Whether the browser supports IndexedDB (<c>"indexedDB" in window</c>).</summary>
    ValueTask<bool> IsSupported();

    /// <summary>
    ///     Opens (creating if needed) the key/value store <paramref name="name" /> and returns a handle for
    ///     reading and writing it. Cheap to call repeatedly — the underlying connection is cached.
    /// </summary>
    ValueTask<IKeyValueStore> OpenStore(string name);
}
