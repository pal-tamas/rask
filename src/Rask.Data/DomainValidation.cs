using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Rask.Core.Forms;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     The save's one domain step: before anything is written, every rule the aggregates and entities of the save
///     declare (<see cref="GeneratedDomainRules" />) is asked, and the save is refused with one
///     <see cref="UnprocessableContent" /> naming each failure under its field.
/// </summary>
/// <remarks>
///     <para>
///         For each row the save adds or changes, in this order: its bare columns — a text column's length, a decimal
///         column's digits, a NOT NULL text column's null (<see cref="ColumnFacets" />) — of every column on a new row,
///         but of an existing row only the columns this save changes, so an old row that a rule tightened since can
///         still be opened and saved for another field; then its <c>Saving()</c>, then — a row the save inserts — its <c>Creating()</c>, or — a stored one it changes — its
///         <c>Updating(changed)</c>, told what changes. The root of an aggregate is asked whenever anything in it changes,
///         a child removed included, because a rule over the rows is the root's — and its lists that hold one at least
///         (<see cref="OneOrManyCheck" />) are asked then, too.
///         An aggregate the save deletes is asked its <c>Deleting()</c> instead, and so is a child the save lets go
///         of — refused under the collection it went from. Last, each declared lock (<see cref="LockedByBuilderExtensions" />) of a row
///         the save writes, or of an aggregate whose child it writes, asks the store for the row's old and new parent.
///     </para>
///     <para>
///         The failures are named as the aggregate's form model names its fields — <c>Title</c>, <c>Lines[2].Quantity</c>
///         — and worded as its generated <c>Create(model)</c> words them, so a form shows them under the same fields.
///     </para>
/// </remarks>
internal static class DomainValidation
{
    /// <summary>Asks every rule of the save <paramref name="context" /> is about to run.</summary>
    /// <param name="context">The context being saved.</param>
    /// <param name="cancellationToken">Cancels the rules in flight.</param>
    /// <exception cref="UnprocessableContent">A rule refused what the save would write.</exception>
    internal static async Task CheckAsync(DbContext context, CancellationToken cancellationToken)
    {
        var changed = context.ChangeTracker.Entries()
            .Where(static e => e.Entity is IEntity &&
                               e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToList();
        if (changed.Count == 0)
        {
            return;
        }

        using var principals = TrackedPrincipals.During(context);
        var save = new Save(context, cancellationToken);
        foreach (var entry in changed)
        {
            await save.Row(entry).ConfigureAwait(false);
        }

        await save.Roots().ConfigureAwait(false);
        await save.EmptyLists().ConfigureAwait(false);
        await save.Locks(changed).ConfigureAwait(false);

        // What a delete's Deleting() says is why the row may not go — in use, a Conflict; anything else the save
        // breaks is its content, refused at the fields.
        if (save.Failures.Count > 0)
        {
            throw new FieldsRefused([.. save.DeletionFailures, .. save.Failures]);
        }

        if (save.DeletionFailures.Count > 0)
        {
            throw new InUse(save.DeletionFailures);
        }
    }

    private sealed class Save(DbContext context, CancellationToken cancellationToken)
    {
        // Each root the save touches, once, in the order it was first touched.
        private readonly List<EntityEntry> _roots = [];
        private readonly HashSet<object> _seen = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<object, RowPaths> _paths = new(ReferenceEqualityComparer.Instance);

        // The rows of each root the save writes beside it: the child collections its Updating(changed) is told of.
        private readonly Dictionary<object, List<EntityEntry>> _rows = new(ReferenceEqualityComparer.Instance);

        internal List<FieldFailure> Failures { get; } = [];

        // What the Deleting() of the roots it deletes said.
        internal List<FieldFailure> DeletionFailures { get; } = [];

        internal async Task Row(EntityEntry entry)
        {
            var root = entry.Entity is IAggregate ? entry : RootOf(entry);
            if (root is not null && _seen.Add(root.Entity))
            {
                _roots.Add(root);
            }

            if (root is not null && !ReferenceEquals(root.Entity, entry.Entity))
            {
                RowOf(root, entry);
            }

            var rules = GeneratedDomainRules.Of(entry.Entity.GetType());
            if (entry.State == EntityState.Deleted)
            {
                // A root's Deleting() is asked with its other rules, below; a child's here, as it is let go.
                if (rules?.Deleting is { } letGo && (root is null || !ReferenceEquals(root.Entity, entry.Entity)))
                {
                    await LetGo(entry, root, letGo).ConfigureAwait(false);
                }

                return;
            }

            var path = root is null ? "" : PathOf(root, entry.Entity);
            RefuseNewCodes(entry, path);
            Columns(entry, path);
            if (rules is null)
            {
                return;
            }

            // A root's own rules are asked once, below, however many of its rows changed; a child's are its own — its
            // Creating() when the save adds it, its Updating(changed) when it changes a stored one.
            if (root is null || !ReferenceEquals(root.Entity, entry.Entity))
            {
                await Whole(entry.Entity, rules, path).ConfigureAwait(false);
                await Hook(entry, rules, [], path).ConfigureAwait(false);
            }
        }

        // A child row the save writes, kept beside its root for the root's Updating(changed).
        private void RowOf(EntityEntry root, EntityEntry entry)
        {
            if (!_rows.TryGetValue(root.Entity, out var rows))
            {
                _rows[root.Entity] = rows = [];
            }

            rows.Add(entry);
        }

        internal async Task Roots()
        {
            foreach (var root in _roots)
            {
                if (GeneratedDomainRules.Of(root.Entity.GetType()) is not { } rules)
                {
                    continue;
                }

                if (root.State == EntityState.Deleted)
                {
                    if (rules.Deleting is { } deleting)
                    {
                        DeletionFailures.AddRange(await Taken(() => Told(deleting(root.Entity), "")).ConfigureAwait(false));
                    }

                    continue;
                }

                var place = SavedRows.PlaceOf(context, root.Entity);
                await Whole(root.Entity, rules, place).ConfigureAwait(false);
                await Hook(root, rules, _rows.TryGetValue(root.Entity, out var rows) ? rows : [], place).ConfigureAwait(false);
            }
        }

        // The lists that may not be left empty (HasOneOrMany, BelongsToOneOrMany) of every aggregate the save keeps.
        internal async Task EmptyLists() =>
            Failures.AddRange(await OneOrManyCheck.FailuresAsync(context, _roots, cancellationToken).ConfigureAwait(false));

        // The hook of the path the save takes with a row it keeps: Creating() for one it inserts, Updating(changed) for a
        // stored one — a root is among the roots only when something in it changes, a child among the rows only when it does.
        private async Task Hook(EntityEntry entry, DomainRules rules, IReadOnlyCollection<EntityEntry> rows, string path)
        {
            if (entry.State == EntityState.Added)
            {
                if (rules.Creating is { } creating)
                {
                    await Told(creating(entry.Entity), path).ConfigureAwait(false);
                }
            }
            else if (rules.Updating is { } updating)
            {
                await Told(updating(entry.Entity, ChangesOf(entry, rows)), path).ConfigureAwait(false);
            }
        }

        // What the save changes of a stored row, for its Updating(changed): its own values, and — of a root — each child
        // collection a row of which it writes: the answer its XUpdated carries after the save.
        private static Changes ChangesOf(EntityEntry entry, IReadOnlyCollection<EntityEntry> rows)
        {
            var children = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in rows)
            {
                if (MemberDiff.NavigationTo(entry.Metadata, row.Metadata) is { } navigation)
                {
                    children.Add(navigation);
                }
            }

            var (members, before) = ChangedMembers.Of(entry, children);
            return new Changes(entry.Metadata.ClrType, members, before);
        }

        // A child the save lets go of: what its Deleting() says is refused under the collection it went from — a
        // change the form made to its rows — or, as the delete of its aggregate is, when that goes too.
        private async Task LetGo(EntityEntry child, EntityEntry? root, Func<object, IAsyncEnumerable<Problem>> rules)
        {
            var told = await Taken(() => Told(rules(child.Entity), "")).ConfigureAwait(false);
            if (told.Count == 0)
            {
                return;
            }

            if (root is null || root.State == EntityState.Deleted)
            {
                DeletionFailures.AddRange(told);
                return;
            }

            string[] under = MemberDiff.NavigationTo(root.Metadata, child.Metadata) is { } held ? [held] : [];
            Failures.AddRange(told.Select(failure => failure with { Fields = under }));
        }

        // The failures `ask` adds, taken back out of Failures for the caller to place.
        private async Task<List<FieldFailure>> Taken(Func<Task> ask)
        {
            var before = Failures.Count;
            await ask().ConfigureAwait(false);
            var told = Failures.GetRange(before, Failures.Count - before);
            Failures.RemoveRange(before, told.Count);
            return told;
        }

        // The declared locks (LockedBy) of each row the save writes, and of each aggregate a write to a child of it
        // touches: its parent's state is asked of the store, one query per lock for all the rows of the save.
        internal async Task Locks(List<EntityEntry> changed)
        {
            if (!ParentLocks.Any)
            {
                return;
            }

            var written = new HashSet<object>(changed.Select(static e => e.Entity), ReferenceEqualityComparer.Instance);
            var rows = changed.Concat(_roots.Where(r => !written.Contains(r.Entity)));
            foreach (var type in rows.GroupBy(static e => e.Metadata.ClrType))
            {
                var locks = ParentLocks.Of(type.Key);
                if (locks.IsEmpty)
                {
                    continue;
                }

                var writes = type.Select(e => new LockTarget(e, PlaceOf(e))).ToList();
                foreach (var rule in locks)
                {
                    Failures.AddRange(await rule.Check(context, writes, cancellationToken).ConfigureAwait(false));
                }
            }
        }

        // Where a row sits in its aggregate's form; a deleted row holds no place, nor a root but in a save of many.
        private string PlaceOf(EntityEntry entry)
        {
            if (entry.State == EntityState.Deleted)
            {
                return "";
            }

            var root = entry.Entity is IAggregate ? entry : RootOf(entry);
            return root is null ? "" : PathOf(root, entry.Entity);
        }

        // Up its foreign key; a row a save let go is a detached copy whose parent key nobody kept, so its root says.
        private EntityEntry? RootOf(EntityEntry entry) =>
            AuditingInterceptor.RootOf(context, entry) ??
            (ChildWrites.RootThatLetGo(entry.Entity) is { } root ? context.Entry(root) : null);

        // A retired or unknown code the row writes anew, under the field of the row it is on.
        private void RefuseNewCodes(EntityEntry entry, string under)
        {
            if (NewCodes.Refused(entry) is not { Count: > 0 } refused)
            {
                return;
            }

            Failures.AddRange(refused.Select(failure => failure with { Fields = [.. failure.Fields.Select(field => under + field)] }));
        }

        // Where a row's fields are named: its place on its aggregate's form, under the aggregate's own in a save of many.
        private string PathOf(EntityEntry root, object row)
        {
            var place = SavedRows.PlaceOf(context, root.Entity);
            if (ReferenceEquals(root.Entity, row))
            {
                return place;
            }

            if (!_paths.TryGetValue(root.Entity, out var paths))
            {
                _paths[root.Entity] = paths = RowPaths.Of(root.Metadata, root.Entity);
            }

            return place + paths.Of(row);
        }

        // What the row's bare columns refuse of the values it writes (ColumnFacets).
        private void Columns(EntityEntry entry, string path)
        {
            foreach (var (property, message) in ColumnFacets.Refused(entry))
            {
                Failures.Add(new FieldFailure(message, [path + property]));
            }
        }

        // The rule about the row as a whole: its Saving().
        private async Task Whole(object entity, DomainRules rules, string path)
        {
            if (rules.Saving is { } saving)
            {
                await Told(saving(entity), path).ConfigureAwait(false);
            }
        }

        private async Task Told(IAsyncEnumerable<Problem> problems, string path)
        {
            await foreach (var problem in problems.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                // Problem.When(…): a problem only while its condition holds of the row the rules were asked of.
                if (!problem.Holds())
                {
                    continue;
                }

                Failures.Add(new FieldFailure(problem.Message, problem.Field is { } field ? [path + field] : Row(path)));
            }
        }

        // A failure about a row as a whole is shown under the row; one about the root, under no field.
        private static string[] Row(string path) => path.Length == 0 ? [] : [path.TrimEnd('.')];
    }
}
