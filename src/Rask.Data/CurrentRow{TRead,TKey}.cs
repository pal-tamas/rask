using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data;

/// <summary>
///     A <see cref="CurrentRow" /> read as <typeparamref name="TRead" />, the read face of an aggregate keyed by
///     <typeparamref name="TKey" />.
/// </summary>
/// <remarks>
///     <para>
///         The key is the aggregate's own type, and the framework carries it as a <see cref="Guid" />
///         (<see cref="CurrentKey" />) — a typed id through the value it holds (<see cref="TypedCurrentRowKey{TKey,TValue}" />).
///     </para>
///     <para>
///         The user's row is read across tenants: it is looked up by the signed-in user's own key, which names one
///         row whatever tenant the work is in — an administrator working in another tenant is still themselves, and
///         a user aggregate that belongs to a tenant would otherwise read as gone there.
///     </para>
/// </remarks>
internal sealed class CurrentRow<[DynamicallyAccessedMembers(DataTrimming.Entity)] TRead, TKey>(
    CurrentRowKind kind,
    Type aggregate,
    Func<TKey, Expression<Func<TRead, bool>>> byKey,
    Func<TRead, TKey> keyOf,
    CurrentRowKey<TKey>? key = null) : CurrentRow(kind, aggregate)
    where TRead : class, IReadModel
{
    private readonly CurrentRowKey<TKey> _key = key ?? CurrentRowKey<TKey>.Plain;

    // The face's ArchivedAt: every face of an aggregate that declares one carries it, whether or not the class opens
    // Archive() or Restore() — so the row is archived by its column, never by what the class lets others call.
    private readonly PropertyInfo? _archivedAt =
        typeof(TRead).GetProperty(Columns.ArchivedAt, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

    /// <inheritdoc />
    internal override bool IsNumbered => _key.IsNumber;

    /// <inheritdoc />
    protected override object? Load(Guid key)
    {
        using var across = AcrossForTheUser();
        using var context = ReadDb.CreateContext();

        // Synchronous all the way down — EF's own sync path over the provider's sync ADO.NET — because the caller is a
        // property getter. Never a task waited on: that is a deadlock on a single-threaded host and a starved pool
        // on a busy one.
        return context.Set<TRead>().AsNoTracking().FirstOrDefault(byKey(KeyOf(key)));
    }

    /// <inheritdoc />
    protected override async Task<object?> LoadAsync(Guid key, CancellationToken cancellationToken)
    {
        using var across = AcrossForTheUser();
        using var loading = RowLoading.Read();
        var context = ReadDb.CreateContext();
        await using (context.ConfigureAwait(false))
        {
            return await context.Set<TRead>().AsNoTracking()
                .FirstOrDefaultAsync(byKey(KeyOf(key)), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    internal override bool IsArchived(object row) => _archivedAt?.GetValue(row) is not null;

    /// <inheritdoc />
    internal override async Task<IReadOnlyList<Guid>> Keys(CancellationToken cancellationToken)
    {
        var context = ReadDb.CreateContext();
        await using (context.ConfigureAwait(false))
        {
            // An archived tenant is none to run for: nothing in it may be written. Told by the row's own ArchivedAt, as
            // TenantArchived tells it — the tenant aggregate need not open Archive() or Restore() for it to be archived.
            var rows = await context.Set<TRead>().AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
            return [.. rows.Where(row => !IsArchived(row)).Select(row => Carried(keyOf(row))).OfType<Guid>().Order()];
        }
    }

    /// <inheritdoc />
    protected override bool Owns(object row, Guid key)
    {
        var held = keyOf((TRead)row);

        // A text key compares as the Guid it holds: a column that keeps it in capitals is still the same tenant.
        return typeof(TKey) == typeof(string)
            ? Guid.TryParse((string?)(object?)held, out var parsed) && parsed == key
            : EqualityComparer<TKey>.Default.Equals(held, KeyOf(key));
    }

    /// <inheritdoc />
    protected override bool Names(Guid key)
    {
        // A numbered aggregate's key is a number carried inside the Guid; any other Guid is not one of its keys.
        if (!_key.IsNumber)
        {
            return true;
        }

        try
        {
            _ = KeyOf(key);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    // A key as the Guid the framework carries it in: a text key is the Guid it holds, a number or a typed id what it carries.
    private static Guid? Carried(TKey key)
    {
        if (key is string text)
        {
            return Guid.TryParse(text, out var parsed) ? parsed : null;
        }

        return TenantColumn.Carried(key);
    }

    private IDisposable? AcrossForTheUser() => Kind is CurrentRowKind.User ? TenantInFlight.Across() : null;

    private TKey KeyOf(Guid key) => _key.Of(key, Kind, Aggregate.Name);
}
