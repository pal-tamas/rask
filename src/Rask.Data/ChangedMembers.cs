using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Rask.Data;

/// <summary>
///     What a save really changes of an aggregate (<see cref="MemberDiff" />, the same answer its rules' <c>IsChanged(…)</c>
///     gives), with what each changed column or value object held before: an <c>XUpdated</c>'s
///     <see cref="Changes{TAggregate}" />.
/// </summary>
/// <remarks>
///     A <c>BelongsTo</c> and a child collection are named as changed and carry no old value: the reference's old target and
///     the old rows are another aggregate's and the children's business, which a handler reloads.
/// </remarks>
internal static class ChangedMembers
{
    /// <summary>The changed members of <paramref name="root" />, and the old value of each that has one.</summary>
    /// <param name="root">The aggregate's entry.</param>
    /// <param name="children">The child collections the save changes.</param>
    internal static (List<string> Members, Dictionary<string, object?> Before) Of(EntityEntry root, HashSet<string> children)
    {
        var members = new List<string>();
        var before = new Dictionary<string, object?>(StringComparer.Ordinal);

        foreach (var (member, property) in MemberDiff.Properties(root))
        {
            members.Add(member);

            // A column under its own name; a BelongsTo is named for its reference, whose key is no value of it.
            if (string.Equals(member, property.Metadata.Name, StringComparison.Ordinal))
            {
                before[member] = property.OriginalValue;
            }
        }

        object? old = null;
        foreach (var complex in MemberDiff.Complex(root).Select(static c => c.Metadata))
        {
            old ??= Original(root);
            members.Add(complex.Name);
            before[complex.Name] = old is null ? null : complex.PropertyInfo?.GetValue(old);
        }

        // A tenant's own values, named for their references as a BelongsTo is.
        members.AddRange(TenantValues.ChangedMembers(root));

        // In the order the aggregate declares them, after its own values.
        members.AddRange(root.Metadata.GetNavigations().Select(static n => n.Name).Where(children.Contains));

        return (members, before);
    }

    // The aggregate as it was read, to take a value object's old value from: EF builds it from the original values.
    private static object? Original(EntityEntry root)
    {
        try
        {
            return root.OriginalValues.ToObject();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
