using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Rask.Core.Forms;

// A plain form's model is the component that draws it (Ui.Form.OnSubmit(() => …)), and its fields are the component's own
// members: a field (`decimal Amount;`) or a property of any accessibility. A refusal names its member by the entry's
// parameter (`amount`), so it is found case aside; a row is reached through a member holding a list of them.
internal static class ComponentMembers
{
    private const BindingFlags Own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    private static readonly ConcurrentDictionary<FieldInfo, FieldProperty> Wrapped = new();

    // Which value-type members of which component the reader wrote: a number nobody typed stays empty, never a 0 nobody chose.
    private static readonly ConditionalWeakTable<object, HashSet<string>> Written = new();

    /// <summary>The field as the property every binding reads and writes.</summary>
    internal static PropertyInfo Of(FieldInfo field) => Wrapped.GetOrAdd(field, static f => new FieldProperty(f));

    /// <summary>The component's own member of that name — a field or a property of any accessibility, case aside.</summary>
    internal static PropertyInfo? Find(Component component, string name) => Find(component.GetType(), name, ignoreCase: true);

    /// <summary>The same on a component type, the name matched as asked.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2070",
        Justification = "The members a plain form binds are referenced by its bind expressions, which keeps them.")]
    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "The same lookup on the component's base types.")]
    internal static PropertyInfo? Find(Type component, string name, bool ignoreCase)
    {
        var flags = ignoreCase ? Own | BindingFlags.IgnoreCase : Own;
        for (var type = component; type is not null && type != typeof(Component) && typeof(Component).IsAssignableFrom(type); type = type.BaseType)
        {
            if (type.GetProperty(name, flags) is { } property && property.GetIndexParameters().Length == 0)
            {
                return property;
            }

            if (type.GetField(name, flags) is { IsStatic: false } field && !IsBackingField(field))
            {
                return Of(field);
            }
        }

        return null;
    }

    /// <summary>What a plain form's walk follows on its component: the members holding a model of the app's, or rows of one.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "The members a plain form binds are referenced by its bind expressions, which keeps them.")]
    internal static IEnumerable<object?> Children(Component component)
    {
        for (var type = component.GetType(); type is not null && type != typeof(Component); type = type.BaseType)
        {
            foreach (var field in type.GetFields(Own))
            {
                if (!IsBackingField(field) && Holds(field.FieldType))
                {
                    yield return field.GetValue(component);
                }
            }
        }
    }

    /// <summary>Whether a value-type member is still unset: at its default and never written by the reader.</summary>
    internal static bool IsUnset(object target, PropertyInfo member, object? value)
    {
        if (target is not Component || member is not FieldProperty || !Unsettable(member.PropertyType) || value is null || !IsDefault(value))
        {
            return false;
        }

        lock (Written)
        {
            return !(Written.TryGetValue(target, out var written) && written.Contains(member.Name));
        }
    }

    /// <summary>Notes that the reader wrote this member.</summary>
    internal static void Wrote(object target, PropertyInfo member)
    {
        if (target is Component && member is FieldProperty && Unsettable(member.PropertyType))
        {
            lock (Written)
            {
                Written.GetOrCreateValue(target).Add(member.Name);
            }
        }
    }

    // A number, a day or an enum the entry may not be without; a bool is always a choice, and a typed id has its own unset.
    private static bool Unsettable(Type type) =>
        type.IsValueType && Nullable.GetUnderlyingType(type) is null && type != typeof(bool) && type != typeof(char) && !TypedIds.Is(type)
        && (type.IsPrimitive || type.IsEnum || type == typeof(decimal) || type == typeof(DateOnly) || type == typeof(TimeOnly)
            || type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(TimeSpan));

    private static bool IsDefault(object value) => value switch
    {
        DateOnly day => day == default,
        TimeOnly time => time == default,
        DateTime moment => moment == default,
        DateTimeOffset moment => moment == default,
        TimeSpan span => span == TimeSpan.Zero,
        IConvertible number => number.ToDecimal(CultureInfo.InvariantCulture) == 0m,
        _ => false,
    };

    private static bool IsBackingField(FieldInfo field) => field.Name.StartsWith('<');

    // The app's own model types and lists of them; never a service, a delegate, a component or a framework type.
    private static bool Holds(Type type)
    {
        if (ModelGraphWalker.IsLeaf(type) || typeof(Delegate).IsAssignableFrom(type) || typeof(Component).IsAssignableFrom(type))
        {
            return false;
        }

        if (type.IsArray)
        {
            return IsAppModel(type.GetElementType()!);
        }

        if (type.IsGenericType && typeof(IEnumerable).IsAssignableFrom(type))
        {
            return type.GetGenericArguments() is [var item] && IsAppModel(item);
        }

        return IsAppModel(type);
    }

    // A row or a model is made with `new()`; a service is handed what it needs.
    [UnconditionalSuppressMessage("Trimming", "IL2070",
        Justification = "A row type the form binds is made by the app with new(), which keeps its constructor.")]
    private static bool IsAppModel(Type type) =>
        type is { IsClass: true, IsAbstract: false } && !typeof(Delegate).IsAssignableFrom(type) && !typeof(Component).IsAssignableFrom(type)
        && type.Assembly.GetName().Name is { } assembly
        && !assembly.StartsWith("System", StringComparison.Ordinal)
        && !assembly.StartsWith("Microsoft", StringComparison.Ordinal)
        && !typeof(IDisposable).IsAssignableFrom(type)
        && type.GetConstructor(Type.EmptyTypes) is not null;
}
