using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Rask;

/// <summary>
///     The value behind a field that never shows it, and may be taken away: an operation's <c>Change&lt;T?&gt;</c>, <c>Secret?</c> or <c>Attachment?</c>. The request
///     says whether one is stored (<c>{Property}Stored</c>) and is told to clear it (<c>{Property}Cleared</c>).
/// </summary>
internal static class StoredValue
{
    /// <summary>Whether the reader has ticked that it goes: its control takes nothing meanwhile.</summary>
    internal static bool IsCleared(ExpressionAccessor.Accessor bound) =>
        RaskValidation.ClearedByOf(bound) is { } clearedBy && Flag(bound.Target, clearedBy) is { } cleared && (bool)cleared.GetValue(bound.Target)!;

    /// <summary>The member that clears it; <c>null</c> where nothing is stored, or it can only be kept or set.</summary>
    internal static Expression<Func<bool>>? Clearing(ExpressionAccessor.Accessor bound) =>
        RaskValidation.ClearedByOf(bound) is { } clearedBy && Flag(bound.Target, clearedBy) is { } cleared
        && Flag(bound.Target, bound.Property.Name + "Stored") is { } stored && (bool)stored.GetValue(bound.Target)!
            ? Expression.Lambda<Func<bool>>(Expression.Property(Expression.Constant(bound.Target), cleared))
            : null;

    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "GetProperty on the runtime type of a form's model, which the form keeps whole: it is DAM-annotated where it enters the form.")]
    private static PropertyInfo? Flag(object model, string name) =>
        model.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance) is { } found && found.PropertyType == typeof(bool) ? found : null;
}
