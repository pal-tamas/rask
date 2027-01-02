using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Rask.Values;

namespace Rask.Core.Forms;

// What a form's model held at one moment, value by value, so it can be compared once the reader has typed into the model.
// Values are compared by their own equality: one that has none is another one each time it is read, and so counts as changed.
internal sealed class StoredFields
{
    private readonly List<object?> _shown = [];
    private readonly List<object?> _unread = [];

    private StoredFields()
    {
    }

    private StoredFields(IStoredFields model) => model.Tell(_shown, _unread);

    /// <summary>What <paramref name="model" /> holds now, or null for a model that is not read from a versioned aggregate.</summary>
    internal static StoredFields? Of(object? model) => model is IStoredFields fields ? new StoredFields(fields) : null;

    /// <summary>Whether <paramref name="other" /> was read with every value this one was.</summary>
    internal bool ShowsAs(StoredFields other) => _shown.SequenceEqual(other._shown);

    /// <summary>Whether what <paramref name="other" /> gives for the values the form cannot read is what this one started with.</summary>
    internal bool GivesAs(StoredFields other) => _unread.SequenceEqual(other._unread);

    /// <summary>Whether <paramref name="other" /> holds every value this one does, those neither could read included.</summary>
    internal bool IsAs(StoredFields other) => ShowsAs(other) && GivesAs(other);

    /// <summary>
    ///     What any model holds now: what it tells itself, or, for one of the page's own, every value its public properties
    ///     lead to, a list by its length and its items in their order.
    /// </summary>
    internal static StoredFields OfAny(object model) => Of(model) ?? Read(model, leavesOut: null);

    /// <summary>
    ///     What a row shows of an aggregate: every value its public properties lead to but the versions, which every save
    ///     moves — nor, on a <paramref name="whole" /> aggregate or read face, the time of its last save, which it carries
    ///     whether the page draws it or not. A row the app projected holds what the page asked for, and all of it counts.
    /// </summary>
    internal static StoredFields OfRow(object row, bool whole) => Read(row, whole ? IsMovedByASave : IsVersion);

    private static bool IsVersion(PropertyInfo property) =>
        (Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType) == typeof(RowVersion);

    private static bool IsMovedByASave(PropertyInfo property) =>
        IsVersion(property) || string.Equals(property.Name, "UpdatedAt", StringComparison.Ordinal);

    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "GetProperties on the runtime type of each object of a form's model: the same constraint as for " +
                        "ModelGraphWalker, whose walk this is.")]
    private static StoredFields Read(object model, Func<PropertyInfo, bool>? leavesOut)
    {
        var fields = new StoredFields();
        foreach (var node in ModelGraphWalker.Walk(model, leavesOut))
        {
            if (node is IEnumerable items)
            {
                var values = items.Cast<object?>().ToList();
                fields._shown.Add(values.Count);
                fields._shown.AddRange(values.Where(static v => v is null || ModelGraphWalker.IsLeaf(v.GetType())));
                continue;
            }

            foreach (var property in node.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public))
            {
                if (!property.CanRead || property.GetIndexParameters().Length > 0 || leavesOut?.Invoke(property) == true)
                {
                    continue;
                }

                if (ModelGraphWalker.IsLeaf(property.PropertyType))
                {
                    fields._shown.Add(ValueOf(property, node));
                }
                else if (!UnloadedNavigation.Is(node, property))
                {
                    // What it leads to is walked on its own; that it leads nowhere is said here, or a value moved from one
                    // member to another of its type would read the same. A number held as an object — the id of a reference —
                    // leads nowhere either: it is the value.
                    var held = ValueOf(property, node);
                    fields._shown.Add(held is not null && ModelGraphWalker.IsLeaf(held.GetType()) ? held : held is null);
                }
            }
        }

        return fields;
    }

    // A getter of the page's own that throws holds nothing, as the walk over the same model takes it.
    private static object? ValueOf(PropertyInfo property, object owner)
    {
        try
        {
            return property.GetValue(owner);
        }
        catch (TargetInvocationException)
        {
            return null;
        }
    }
}
