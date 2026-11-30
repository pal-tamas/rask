using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data;

/// <summary>What <c>IsUnique(taken =&gt; …)</c> says of the row a value collided with, read as its read face.</summary>
internal interface IUniqueNamer
{
    /// <summary>The read face the row is read as.</summary>
    [DynamicallyAccessedMembers(DataTrimming.Entity)]
    Type ReadType { get; }

    /// <summary>The sentence for the first row <paramref name="where" /> keeps, or null when it keeps none.</summary>
    string? Say(DbContext read, LambdaExpression where);

    /// <inheritdoc cref="Say" />
    Task<string?> SayAsync(DbContext read, LambdaExpression where, CancellationToken cancellationToken);
}
