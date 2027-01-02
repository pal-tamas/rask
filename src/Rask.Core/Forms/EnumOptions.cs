using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Rask.Core.Forms;

/// <summary>
///     The options of an enum a select or a radio group offers when nothing else is given: its members, each shown as
///     its <c>[Display(Name = …)]</c>, else its name in words (<c>InProgress</c> → "In progress"), in the order <c>[Display(Order = …)]</c> says — <c>Ui.Select.Bind(() =&gt; f.Kind)</c>
///     with no <c>.Choices(…)</c>.
/// </summary>
/// <remarks>
///     The generator writes each enum's list where the enum is declared and registers it as the assembly loads, so no
///     attribute is read by reflection. An enum no generator registered — one of a library Rask does not build, or one whose names a
///     <c>ResourceType</c> keeps in the reader's language — is read as it is offered.
/// </remarks>
public static class EnumOptions
{
    // As ASP.NET's scaffolding counts a member without one.
    private const int Unordered = 10000;

    private static readonly Lock Gate = new();
    private static readonly ConcurrentDictionary<Type, IReadOnlyList<FieldOption>> Named = new();
    private static readonly ConcurrentDictionary<Type, (object Value, string Name, DisplayAttribute? Display)[]> Read = new();
    private static volatile FrozenDictionary<Type, IReadOnlyList<FieldOption>> _registered = FrozenDictionary<Type, IReadOnlyList<FieldOption>>.Empty;

    /// <summary>
    ///     Registers the options of <paramref name="enumType" />. Called by generated code, from a
    ///     <c>[ModuleInitializer]</c>; registering an enum again replaces what it had.
    /// </summary>
    /// <param name="enumType">The enum.</param>
    /// <param name="options">Its members, each with the words shown for it, in the order they are offered.</param>
    /// <exception cref="ArgumentException"><paramref name="enumType" /> is not an enum.</exception>
    public static void Register(Type enumType, IReadOnlyList<FieldOption> options)
    {
        ArgumentNullException.ThrowIfNull(enumType);
        ArgumentNullException.ThrowIfNull(options);
        if (!enumType.IsEnum)
        {
            throw new ArgumentException($"'{enumType.Name}' is not an enum.", nameof(enumType));
        }

        FieldOption[] kept = [.. options];
        lock (Gate)
        {
            var next = new Dictionary<Type, IReadOnlyList<FieldOption>>(_registered) { [enumType] = kept };
            _registered = next.ToFrozenDictionary();
        }
    }

    /// <summary>
    ///     The options of <paramref name="enumType" />, or of the enum a <c>Nullable&lt;T&gt;</c> holds: what was
    ///     registered for it, else its members as they are declared.
    /// </summary>
    /// <param name="enumType">The enum, or a nullable one.</param>
    /// <returns>One option a member; empty for a type that is no enum.</returns>
    public static IReadOnlyList<FieldOption> Of(Type enumType)
    {
        ArgumentNullException.ThrowIfNull(enumType);
        var type = Nullable.GetUnderlyingType(enumType) ?? enumType;
        if (!type.IsEnum)
        {
            return [];
        }

        if (_registered.TryGetValue(type, out var registered))
        {
            return registered;
        }

        // A name from resources is in the reader's language, which may be another one the next time.
        var members = Read.GetOrAdd(type, Members);
        return members.Any(static m => m.Display?.ResourceType is not null) ? Options(members) : Named.GetOrAdd(type, static (_, read) => Options(read), members);
    }

    private static IReadOnlyList<FieldOption> Options((object Value, string Name, DisplayAttribute? Display)[] members) =>
        [.. members.Select(static m => new FieldOption(m.Value, m.Display?.GetName() is { Length: > 0 } shown ? shown : DisplayNames.Words(m.Name), m.Display?.GetDescription()))];

    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "A trimmed app keeps the fields of an enum it keeps: its names are read off them.")]
    private static (object Value, string Name, DisplayAttribute? Display)[] Members(Type type) =>
        [.. type.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(static field => (field.GetValue(null)!, field.Name, DisplayNames.Declared(field)))
            .OrderBy(static m => m.Item3?.GetOrder() ?? Unordered)];
}
