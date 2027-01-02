using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data;

/// <summary>
///     Why the work in progress may write more than one aggregate in one save without a <c>Db.Transaction(…,
///     manyAggregates:)</c> of its own: tooling that is no write of the domain — a migration's data steps, a test's setup
///     context — says so here, and <see cref="OneAggregatePerTransactionInterceptor" /> lets it through.
/// </summary>
internal static class AcrossAggregates
{
    private static readonly AsyncLocal<string?> Reason = new();
    private static readonly ConditionalWeakTable<DbContext, string> Contexts = [];

    /// <summary>
    ///     Lets every save of this flow write several aggregates until disposed, for <paramref name="reason" />. Set in a
    ///     synchronous call, so it holds for the caller's flow after it returns.
    /// </summary>
    internal static IDisposable Allow(string reason)
    {
        var outer = Reason.Value;
        Reason.Value = reason;
        return new Restore(outer);
    }

    /// <summary>Lets every save of <paramref name="context" /> write several aggregates, for <paramref name="reason" />.</summary>
    internal static void AllowOn(DbContext context, string reason) => Contexts.AddOrUpdate(context, reason);

    /// <summary>The reason a save of <paramref name="context" /> may write several aggregates, or <see langword="null" />.</summary>
    internal static string? Of(DbContext? context) =>
        Reason.Value ?? (context is not null && Contexts.TryGetValue(context, out var reason) ? reason : null);

    private sealed class Restore(string? outer) : IDisposable
    {
        public void Dispose() => Reason.Value = outer;
    }
}
