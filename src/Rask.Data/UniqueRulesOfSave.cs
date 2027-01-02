using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     The declared unique rules (a property holding a <c>Unique</c> value) the rows of one save would break — between two rows of the save,
///     and against a stored row — asked as queries (<see cref="DeclaredUniqueRules" />), a chunk of rows per rule at a
///     time.
/// </summary>
/// <remarks>
///     What a dry run asks of a save it never makes (<see cref="DryRun" />), so a form says "already taken" as the field
///     is left. A save never asks it: the database's index decides, and its violation is translated after the fact. A rule is touched by a new row, and by a changed row whose change is to a column the rule names —
///     or to any column, for a rule filtered with <c>Where(…)</c>, whose rows a change can move in or out of.
/// </remarks>
internal static class UniqueRulesOfSave
{
    /// <summary>Each row of the save, with the declared unique rules its change touches; a row that touches none is left out.</summary>
    internal static List<(EntityEntry Row, List<IIndex> Rules)> Touched(DbContext context)
    {
        var touched = new List<(EntityEntry, List<IIndex>)>();

        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified))
            {
                continue;
            }

            var rules = DeclaredUniqueRules.Rules(entry.Metadata).Where(rule => Touches(entry, rule)).ToList();
            if (rules.Count > 0)
            {
                touched.Add((entry, rules));
            }
        }

        return touched;
    }

    /// <summary>The failures the touched rows cause: one per rule two of them, or one and a stored row, both satisfy.</summary>
    /// <param name="context">The context to ask through — its filters decide which rows count.</param>
    /// <param name="rows">What <see cref="Touched" /> found.</param>
    /// <param name="valueOf">A row's value for one of its properties, by name, as it will be written.</param>
    /// <param name="placeOf">What leads to a row on its aggregate's form — <c>""</c> for the root, <c>Parts[1].</c> for a child.</param>
    /// <param name="cancellationToken">Cancels the queries.</param>
    /// <remarks>
    ///     The rows are asked per rule, <see cref="DeclaredUniqueRules.RowsPerQuery" /> at a time
    ///     (<see cref="DeclaredUniqueRules.MaybeTakenAsync" />): a save of N new rows costs ⌈N/2000⌉ queries per rule, and
    ///     only a row a stored one may collide with is asked on its own. The failures come in the order the form shows the
    ///     rows, and of two rows of the save that hold one value the later is told.
    /// </remarks>
    internal static async Task<List<FieldFailure>> FailuresAsync(
        DbContext context,
        List<(EntityEntry Row, List<IIndex> Rules)> rows,
        Func<EntityEntry, string, object?> valueOf,
        Func<EntityEntry, string> placeOf,
        CancellationToken cancellationToken)
    {
        // One place per failure a row and rule can cause, in the order the form shows the rows; a stored collision fills
        // its place later.
        var places = new List<FieldFailure?>();
        var inThisSave = new Dictionary<IIndex, HashSet<object?[]>>();
        var compared = SavedValues.For(context);
        var asks = new Dictionary<(IEntityType Type, IIndex Rule), List<Ask>>();

        // In the form's order, so of two rows of the save holding one value it is always the later — the one entered
        // second — that is told, whatever order the change tracker lists them in.
        foreach (var (row, rules) in rows.Select(r => (r.Row, r.Rules, Place: placeOf(r.Row)))
                     .OrderBy(static r => r.Place, RowPlaces.Order)
                     .Select(static r => (r.Row, r.Rules)))
        {
            Func<string, object?> value = name => valueOf(row, name);
            var key = row.State == EntityState.Modified ? KeyOf(row) : null;

            foreach (var rule in rules)
            {
                // A NULL never collides, and a row a filtered rule leaves out is not held by it.
                var values = rule.Properties.Select(p => value(p.Name)).ToList();
                if (values.Contains(null) || !DeclaredUniqueRules.Kept(rule, value))
                {
                    continue;
                }

                // Two rows of one save can break a rule between them, and neither is in the database to be found: compared as
                // the store compares them, case aside where its collation sets it aside.
                if (!inThisSave.TryGetValue(rule, out var held))
                {
                    inThisSave[rule] = held = new HashSet<object?[]>(compared);
                }

                if (!held.Add([.. values]))
                {
                    // Neither row is stored to be named.
                    places.Add(UniqueViolation.FailureOf(rule, [placeOf(row)]));
                    continue;
                }

                if (!asks.TryGetValue((row.Metadata, rule), out var asked))
                {
                    asks[(row.Metadata, rule)] = asked = [];
                }

                asked.Add(new Ask(row, value, key, places.Count));
                places.Add(null);
            }
        }

        await AskStoredAsync(context, asks, places, placeOf, cancellationToken).ConfigureAwait(false);
        return [.. places.OfType<FieldFailure>()];
    }

    // Each rule asked of the stored rows, a chunk of the save's rows at a time; a row a stored one holds the value of
    // fills the place it was given.
    private static async Task AskStoredAsync(
        DbContext context,
        Dictionary<(IEntityType Type, IIndex Rule), List<Ask>> asks,
        List<FieldFailure?> places,
        Func<EntityEntry, string> placeOf,
        CancellationToken cancellationToken)
    {
        foreach (var ((type, rule), asked) in asks)
        {
            var maybe = await DeclaredUniqueRules.MaybeTakenAsync(context, type, rule, [.. asked.Select(a => a.ValueOf)], cancellationToken)
                .ConfigureAwait(false);

            for (var i = 0; i < asked.Count; i++)
            {
                var (row, value, key, place) = asked[i];
                if (maybe[i] &&
                    await DeclaredUniqueRules.TakenAsync(context, type, rule, value, key, cancellationToken, rowValueOf: value).ConfigureAwait(false))
                {
                    // The stored row named, where the value says its own sentence of it.
                    var said = await UniqueHolders.SentenceAsync(context, rule, value, key, cancellationToken).ConfigureAwait(false);
                    places[place] = said is null
                        ? UniqueViolation.FailureOf(rule, [placeOf(row)])
                        : UniqueViolation.FailureOf(rule, [placeOf(row)], said);
                }
            }
        }
    }

    // A new row touches every rule; a changed one those whose columns it changes — any of them, for a filtered rule.
    private static bool Touches(EntityEntry entry, IIndex rule) =>
        entry.State == EntityState.Added ||
        (FilteredRows.Of(rule) is null
            ? rule.Properties.Any(p => Changed(entry.Property(p.Name)))
            : entry.Properties.Any(Changed));

    private static bool Changed(PropertyEntry property) =>
        property.IsModified && !Equals(property.OriginalValue, property.CurrentValue);

    private static List<object?>? KeyOf(EntityEntry row) =>
        row.Metadata.FindPrimaryKey()?.Properties.Select(p => row.Property(p.Name).CurrentValue).ToList();

    // A row a rule asks about, and the place its failure takes among the save's.
    private readonly record struct Ask(EntityEntry Row, Func<string, object?> ValueOf, List<object?>? Key, int Place);
}
