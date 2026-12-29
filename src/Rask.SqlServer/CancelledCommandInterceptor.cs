using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Rask.SqlServer;

/// <summary>
/// Makes a command cancelled by its own token end in an <see cref="OperationCanceledException"/>, as on every other database.
/// Registered by <c>UseRaskSqlServer(...)</c>.
/// </summary>
/// <remarks>
/// EF Core knows such a command for a cancelled one and logs it at Debug, but lets SqlClient's own <c>SqlException</c>
/// ("Operation cancelled by user.") through: a reader who closed the page, or a select whose question was superseded, was a
/// fault to whoever caught it.
/// </remarks>
internal sealed class CancelledCommandInterceptor : DbCommandInterceptor
{
    /// <inheritdoc />
    public override Task CommandCanceledAsync(
        DbCommand command, CommandEndEventData eventData, CancellationToken cancellationToken = default)
    {
        // Thrown in the exception's place: EF Core rethrows its own only once this has returned.
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }
}
