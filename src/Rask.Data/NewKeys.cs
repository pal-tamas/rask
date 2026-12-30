using System.Collections.Concurrent;
using System.ComponentModel;

namespace Rask.Data;

/// <summary>
///     The key a new entity is given where it is constructed: <c>Uuid.Create()</c> for a <see cref="Guid" /> key, and the
///     same <see cref="Guid" /> inside a typed id over one (<c>OrderId(Guid Value)</c>).
/// </summary>
/// <remarks>
///     <para>
///         <c>new Order { Reference = r }</c> already holds its <c>Id</c>, so an event raised in the factory, a child pointing
///         at its parent and a redirect to <c>/orders/{id}</c> all name the row that will be written. EF Core sets the stored
///         key over it when it loads a row.
///     </para>
///     <para>
///         A typed id is named here by the model registry the build generates (<see cref="Use{TId}" />, from a
///         <c>[ModuleInitializer]</c> of the assembly that declares the entity), so nothing reflects over it. An integer key
///         is the store's identity and a text key the caller's, and neither is given one.
///     </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class NewKeys
{
    private static readonly ConcurrentDictionary<Type, Func<object>> Makers = new();

    /// <summary>Makes <paramref name="create" /> what gives every new entity keyed by <typeparamref name="TId" /> its key.</summary>
    /// <param name="create">The maker: <c>static () =&gt; new OrderId(Uuid.Create())</c>.</param>
    /// <typeparam name="TId">A typed id over a <see cref="Guid" />.</typeparam>
    /// <remarks>Called by generated code. Naming one id twice keeps the last.</remarks>
    public static void Use<TId>(Func<TId> create)
    {
        ArgumentNullException.ThrowIfNull(create);
        Maker<TId>.Create = create;
        Makers[typeof(TId)] = () => create()!;
    }

    /// <summary>Whether Rask makes the keys of <paramref name="type" />, rather than the store or the caller.</summary>
    internal static bool Makes(Type type) => type == typeof(Guid) || Makers.ContainsKey(type);

    /// <summary>A new key of <paramref name="type" />, one of those Rask <see cref="Makes" />.</summary>
    internal static object Make(Type type) => type == typeof(Guid) ? Uuid.Create() : Makers[type]();

    /// <summary>A new key of <typeparamref name="TId" />, or its default when Rask makes none of that type.</summary>
    /// <typeparam name="TId">The entity's key type.</typeparam>
    internal static TId Make<TId>()
    {
        if (typeof(TId) == typeof(Guid))
        {
            return (TId)(object)Uuid.Create();
        }

        return Maker<TId>.Create is { } create ? create() : default!;
    }

    private static class Maker<TId>
    {
        internal static Func<TId>? Create { get; set; }
    }
}
