using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data;

/// <inheritdoc />
/// <typeparam name="TRead">The read face.</typeparam>
internal sealed class UniqueNamer<[DynamicallyAccessedMembers(DataTrimming.Entity)] TRead>(Func<TRead, string> message) : IUniqueNamer
    where TRead : class
{
    [DynamicallyAccessedMembers(DataTrimming.Entity)]
    public Type ReadType => typeof(TRead);

    public string? Say(DbContext read, LambdaExpression where) =>
        ReadFaceRows.First<TRead>(read, where) is { } row ? message(row) : null;

    public async Task<string?> SayAsync(DbContext read, LambdaExpression where, CancellationToken cancellationToken) =>
        await ReadFaceRows.FirstAsync<TRead>(read, where, cancellationToken).ConfigureAwait(false) is { } row ? message(row) : null;
}
