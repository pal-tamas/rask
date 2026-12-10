using Microsoft.Extensions.DependencyInjection;
using Rask.Data;

namespace Rask.Auth;

/// <summary>
///     What a Rask host contributes to the accounts battery.
/// </summary>
public interface IAuthHostServices
{
    /// <summary>
    ///     Adds the host's own auth services for <typeparamref name="TUser" />.
    /// </summary>
    /// <typeparam name="TUser">The application's user entity.</typeparam>
    /// <typeparam name="TKey">Its key: a <see cref="Guid" />, or a <see cref="string" /> holding one.</typeparam>
    /// <param name="services">The service collection <c>AddRaskAuth</c> is populating.</param>
    void Register<TUser, TKey>(IServiceCollection services)
        where TUser : Aggregate<TKey>, IAccount, new()
        where TKey : notnull;
}
