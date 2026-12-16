using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Rask.Core.Forms;

// A typed id (`readonly partial record struct CompanyId(int Value)`, docs/domain.md#strongly-typed-ids) a hand-written
// model holds without `?`. A struct cannot be null, so it starts at its default — CompanyId(0), Guid.Empty, a null
// string — which names no row: no store numbers a row 0 and no factory mints Guid.Empty. That default is read as unset:
// a control bound to it shows nothing, and its field, required by its type, says so until something is picked. A
// generated model needs none of this; it says which of its members are unset itself (IUnsetMembers).
internal static class TypedIds
{
    // Per type: how many bytes the id's one field takes, or 0 for a type that is no typed id.
    private static readonly ConcurrentDictionary<Type, int> Sizes = new();

    /// <summary>Whether <paramref name="value" /> is a typed id still at its default, which names no row.</summary>
    /// <remarks>
    ///     Read on every render of a bound control, so it allocates nothing: the boxed id is not unboxed through
    ///     reflection (which would box its held value again) — its one field's bytes are read in place, and a default
    ///     is all zeros (0, 0L, <see cref="Guid.Empty" />, a null string).
    /// </remarks>
    internal static bool IsUnset(object? value) =>
        value is not null && value.GetType() is { IsValueType: true } type && Size(type) is > 0 and var size && IsZero(value, size);

    /// <summary>Whether a member of <paramref name="type" /> holds a typed id that may be unset: a typed id, not nullable.</summary>
    internal static bool Is(Type type) => type.IsValueType && Size(type) > 0;

    // A boxed struct's fields start right after the object header, where a class's first field would: read as one.
    private static bool IsZero(object boxed, int size) =>
        !MemoryMarshal.CreateReadOnlySpan(ref Unsafe.As<RawBox>(boxed).Data, size).ContainsAnyExcept((byte)0);

    // Asked once per type; primitives, enums and the BCL's own structs (DateOnly, decimal, …) are never one.
    private static int Size(Type type) => Sizes.GetOrAdd(type, static type => Find(type));

    [UnconditionalSuppressMessage("Trimming", "IL2070",
        Justification = "Reads the one public Value property and the one field of a typed id a form binds; the id's "
                        + "generated members (Parse, ToString, the JSON converter) read them too, so they are never trimmed away.")]
    private static int Find(Type type)
    {
        if (type.IsPrimitive || type.IsEnum || type.IsGenericType || !type.Name.EndsWith("Id", StringComparison.Ordinal)
            || type.Namespace?.StartsWith("System", StringComparison.Ordinal) == true)
        {
            return 0;
        }

        // One public Value and nothing else held: the struct is exactly that value, so its bytes are the value's.
        var properties = type.GetProperties(BindingFlags.Instance | BindingFlags.Public);
#pragma warning disable S3011 // the id's backing field is private: counting it is how "nothing else held" is known
        var fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
#pragma warning restore S3011
        if (properties is not [{ Name: "Value", PropertyType: var held }] || fields is not [{ FieldType: var stored }] || stored != held)
        {
            return 0;
        }

        if (held == typeof(int))
        {
            return sizeof(int);
        }

        if (held == typeof(long))
        {
            return sizeof(long);
        }

        if (held == typeof(Guid))
        {
            return 16;
        }

        return held == typeof(string) ? IntPtr.Size : 0;
    }

    // Stands in for any boxed struct: its one field sits where the struct's data begins.
    private sealed class RawBox
    {
#pragma warning disable CS0649 // never written: only its address is taken, over a boxed struct's own bytes
        internal byte Data;
#pragma warning restore CS0649
    }
}
