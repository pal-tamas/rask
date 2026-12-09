using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Auth;

internal interface IAuthUserBinding
{
    Type UserType { get; }

    /// <summary>Whether the user is numbered by the store: keyed by an <c>int</c>, a <c>long</c>, or a typed id over one.</summary>
    bool IsNumbered { get; }

    ModelBuilder Map(ModelBuilder modelBuilder);

    IServiceCollection Add<TContext>(IServiceCollection services, Action<AuthOptions>? configure)
        where TContext : DbContext;

    /// <summary>Adds the accounts to a <c>TestDatabase</c>'s services, as the app has them (<see cref="AuthTestDatabase" />).</summary>
    void AddForTests<TContext>(IServiceCollection services)
        where TContext : DbContext;
}
