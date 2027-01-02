using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Rask.Data;

/// <summary>
///     Turns a refusal of the database's that the model has a sentence for into the failure a validator
///     produces, for every save through the context — Rask's own and plain EF Core's: the violation of a unique
///     index (a <c>Unique</c> value), of an exclusive range, and the delete of a row that is still referenced
///     (<c>OnDelete(behavior, "…")</c>, else the built-in sentence), a row a form's list added whose key points
///     nowhere (<c>ActivityIds</c>), and any other row inserted or changed with a reference to no row ("No such vehicle.").
/// </summary>
/// <remarks>
///     <para>
///         It also tells the context's <see cref="ViolationLogging" /> when a save starts and ends, and — as a
///         command interceptor too, the same instance in both roles — which exception a failed command threw: that
///         is what keeps EF Core's own errors for exactly the refusal it translated out of the log. A refused
///         <c>ExecuteDelete</c> or <c>ExecuteUpdate</c>, which no save surrounds, is answered there too, with the same
///         sentence a save's delete or a save's duplicate gets.
///     </para>
///     <para>
///         Registered LAST by <c>AddRaskData</c>: it replaces the exception by throwing, and EF Core would not tell an
///         interceptor after it that the save failed — so, before it throws, it tells each one itself (a test database
///         puts the keeper of its own context there, <see cref="FixtureContextKeeper" />).
///     </para>
/// </remarks>
internal sealed class ViolationMessageInterceptor : SaveChangesInterceptor, IDbCommandInterceptor
{
    /// <summary>
    ///     The validation failure <paramref name="failure" /> stands for, when the model has a sentence for it;
    ///     otherwise null.
    /// </summary>
    internal static Exception? Translation(DbContext? context, Exception? failure)
    {
        // Each kind says it in its own type — an InUse beside an UnprocessableContent — so the first that answers wins.
        Exception? said = UniqueViolation.Translate(context, failure);
        said ??= NoOverlapViolation.Translate(context, failure);
        said ??= ReferencedDelete.Translate(context, failure);
        said ??= HeldRowReference.Translate(context, failure);
        said ??= MissingReference.Translate(context, failure);
        return said;
    }

    /// <inheritdoc />
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Starting(eventData);
        return base.SavingChanges(eventData, result);
    }

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Starting(eventData);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    /// <inheritdoc />
    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        Ended(eventData);
        return base.SavedChanges(eventData, result);
    }

    /// <inheritdoc />
    public override ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        Ended(eventData);
        return base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    /// <inheritdoc />
    public override void SaveChangesCanceled(DbContextEventData eventData)
    {
        Ended(eventData);
        base.SaveChangesCanceled(eventData);
    }

    /// <inheritdoc />
    public override Task SaveChangesCanceledAsync(
        DbContextEventData eventData, CancellationToken cancellationToken = default)
    {
        Ended(eventData);
        return base.SaveChangesCanceledAsync(eventData, cancellationToken);
    }

    /// <inheritdoc />
    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        if (Translate(eventData) is { } violation)
        {
            LaterSaveInterceptors.TellFailed(this, eventData);

            // A synchronous save has no other way to ask the database which row it met.
            throw NamedAsync(eventData, violation, CancellationToken.None).GetAwaiter().GetResult();
        }

        base.SaveChangesFailed(eventData);
    }

    /// <inheritdoc />
    public override async Task SaveChangesFailedAsync(
        DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        if (Translate(eventData) is { } violation)
        {
            await LaterSaveInterceptors.TellFailedAsync(this, eventData, cancellationToken).ConfigureAwait(false);

            throw await NamedAsync(eventData, violation, cancellationToken).ConfigureAwait(false);
        }

        await base.SaveChangesFailedAsync(eventData, cancellationToken).ConfigureAwait(false);
    }

    // The refusal naming the row the save met: the unique value's holder, or the range the save's range overlaps.
    private static async Task<Exception> NamedAsync(DbContextErrorEventData eventData, Exception violation, CancellationToken cancellationToken)
    {
        var named = await UniqueViolation.NamedAsync(eventData.Context, eventData.Exception, violation, cancellationToken).ConfigureAwait(false);
        return await NoOverlapViolation.NamedAsync(eventData.Context, eventData.Exception, named, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void CommandFailed(DbCommand command, CommandErrorEventData eventData)
    {
        if (Failed(command, eventData) is { } refused)
        {
            throw refused;
        }
    }

    /// <inheritdoc />
    public Task CommandFailedAsync(
        DbCommand command, CommandErrorEventData eventData, CancellationToken cancellationToken = default) =>
        Failed(command, eventData) is { } refused ? Task.FromException(refused) : Task.CompletedTask;

    // A save's failed command is only named here, and translated when the save fails. An ExecuteDelete or an
    // ExecuteUpdate has no save around it, so a refused one is answered here, in its place.
    private static Exception? Failed(DbCommand command, CommandErrorEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(eventData);
        ViolationLogging.Of(eventData.Context)?.CommandFailed(eventData.Exception);

        return eventData.CommandSource switch
        {
            CommandSource.ExecuteDelete => ReferencedDelete.Translate(eventData.Context, command, eventData.Exception),
            CommandSource.ExecuteUpdate => UniqueViolation.TranslateCommand(eventData.Context, eventData.Exception)
                ?? NoOverlapViolation.TranslateCommand(eventData.Context, eventData.Exception),
            _ => null,
        };
    }

    private static void Starting(DbContextEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(eventData);

        if (eventData.Context is { } context)
        {
            ViolationLogging.Of(context)?.SaveStarting(context);
        }
    }

    private static void Ended(DbContextEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        ViolationLogging.Of(eventData.Context)?.SaveEnded(translated: null);
    }

    private static Exception? Translate(DbContextErrorEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(eventData);

        var logging = ViolationLogging.Of(eventData.Context);
        var violation = logging?.TranslationOf(eventData.Exception) ?? Translation(eventData.Context, eventData.Exception);
        logging?.SaveEnded(violation is null ? null : eventData.Exception);
        return violation;
    }
}
