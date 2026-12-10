using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Auth;

internal interface IAuthUserBinding
{
    Type UserType { get; }

    ModelBuilder Map(ModelBuilder modelBuilder);

    IServiceCollection Add<TContext>(IServiceCollection services, Action<AuthOptions>? configure)
        where TContext : DbContext;

    /// <summary>Adds the accounts to a <c>TestDatabase</c>'s services, as the app has them (<see cref="AuthTestDatabase" />).</summary>
    void AddForTests<TContext>(IServiceCollection services)
        where TContext : DbContext;
}
