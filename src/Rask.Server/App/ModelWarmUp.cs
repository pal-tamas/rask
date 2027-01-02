using Microsoft.EntityFrameworkCore;
using Rask.Core;

namespace Rask;

/// <summary>
///     Builds <typeparamref name="TContext" />'s model at start (<see cref="Server.RaskWarmUp" />), which EF Core otherwise
///     builds for the first query that context runs. It needs no database: the model is made from the code.
/// </summary>
internal sealed class ModelWarmUp<TContext>(IDbContextFactory<TContext> contexts) : IWarmUp
    where TContext : DbContext
{
    public string Name => $"the {typeof(TContext).Name} model";

    public async Task WarmUp(CancellationToken cancellationToken)
    {
        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            _ = db.Model;
        }
    }
}
