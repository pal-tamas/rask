using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     What the save asking an aggregate's rules writes of it: whether it inserts it, and which of its members it changes —
///     what <c>IsNew</c> and <c>IsChanged(…)</c> answer inside its <c>Validate()</c> and <c>ValidateDelete()</c>.
/// </summary>
/// <remarks>
///     <para>
///         A member is the aggregate's own, by the name it is written with: a column, a <c>BelongsTo</c> (<c>HeldBy</c>, not its
///         column <c>HeldById</c>), a value object, or a collection of children — changed when a row of it is added, changed or
///         removed. The key, the version, the stamps and the tenant are the save's own bookkeeping, never a change.
///     </para>
///     <para>
///         Read only when a rule asks, so a rule that never does costs the save nothing. A delete changes no member: the
///         aggregate goes whole.
///     </para>
/// </remarks>
internal sealed class RulesAsked
{
    private readonly EntityEntry _root;
    private readonly IReadOnlyCollection<EntityEntry> _rows;
    private HashSet<string>? _members;

    /// <summary>What the save writes of the aggregate <paramref name="root" />.</summary>
    /// <param name="root">The aggregate's entry.</param>
    /// <param name="rows">The rows of the aggregate the save writes beside its root: its children's entries.</param>
    internal RulesAsked(EntityEntry root, IReadOnlyCollection<EntityEntry> rows)
    {
        _root = root;
        _rows = rows;
    }

    /// <summary>Whether the save inserts the aggregate.</summary>
    internal bool IsNew => _root.State == EntityState.Added;

    /// <summary>Whether the save changes <paramref name="member" />: every member of a new aggregate, none of a deleted one.</summary>
    internal bool Changed(string member) => IsNew || Members.Contains(member);

    /// <summary>Whether the save changes a member other than <paramref name="except" />.</summary>
    internal bool ChangedExcept(HashSet<string> except) => IsNew || Members.Any(m => !except.Contains(m));

    private HashSet<string> Members => _members ??= Read();

    private HashSet<string> Read()
    {
        var members = new HashSet<string>(StringComparer.Ordinal);
        if (_root.State == EntityState.Deleted)
        {
            return members;
        }

        members.UnionWith(MemberDiff.Properties(_root).Select(static p => p.Member));
        members.UnionWith(MemberDiff.Complex(_root).Select(static c => c.Metadata.Name));
        members.UnionWith(TenantValues.ChangedMembers(_root));
        foreach (var row in _rows)
        {
            if (MemberDiff.NavigationTo(_root.Metadata, row.Metadata.ClrType) is { } navigation)
            {
                members.Add(navigation);
            }
        }

        return members;
    }
}
