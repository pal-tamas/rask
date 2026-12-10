using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Rask.Core.Forms;

// A typed id (`readonly partial record struct CompanyId(int Value)`, docs/domain.md#strongly-typed-ids) a hand-written
// model holds without `?`. A struct cannot be null, so it starts at its default — CompanyId(0), Guid.Empty, a null
// string — which names no row: no store numbers a row 0 and no factory mints Guid.Empty. That default is read as unset:
// a control bound to it shows nothing, and its field, required by its type, says so until something is picked. A
// generated model needs none of this; it says which of its members are unset itself (IUnsetMembers).
internal static class TypedIds
{
    private static readonly ConcurrentDictionary<Type, PropertyInfo?> Held = new();

    /// <summary>Whether <paramref name="value" /> is a typed id still at its default, which names no row.</summary>
    internal static bool IsUnset(object? value) =>
        value is not null && value.GetType() is { IsValueType: true } type && HeldBy(type) is { } held && IsDefault(held.GetValue(value));

    /// <summary>Whether a member of <paramref name="type" /> holds a typed id that may be unset: a typed id, not nullable.</summary>
    internal static bool Is(Type type) => type.IsValueType && HeldBy(type) is not null;

    private static bool IsDefault(object? held) => held switch
    {
        null => true,
        int number => number == 0,
        long number => number == 0,
        Guid guid => guid == Guid.Empty,
        _ => false,
    };

    // The `Value` a typed id holds, or null for any other type. Asked once per type; primitives, enums and the BCL's
    // own structs (DateOnly, decimal, …) are never one.
    private static PropertyInfo? HeldBy(Type type) => Held.GetOrAdd(type, static type => Find(type));

    [UnconditionalSuppressMessage("Trimming", "IL2070",
        Justification = "Reads the one public Value property of a typed id a form binds; the id's generated members "
                        + "(Parse, ToString, the JSON converter) read it too, so it is never trimmed away.")]
    private static PropertyInfo? Find(Type type)
    {
        if (type.IsPrimitive || type.IsEnum || type.IsGenericType || !type.Name.EndsWith("Id", StringComparison.Ordinal)
            || type.Namespace?.StartsWith("System", StringComparison.Ordinal) == true)
        {
            return null;
        }

        var properties = type.GetProperties(BindingFlags.Instance | BindingFlags.Public);
        return properties is [{ Name: "Value", PropertyType: var held } value]
               && (held == typeof(int) || held == typeof(long) || held == typeof(Guid) || held == typeof(string))
            ? value
            : null;
    }
}
