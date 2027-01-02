using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Rask.Core.Authorization;
using Rask.Core.Live;

namespace Rask;

/// <summary>
///     Whether a user may: <c>await user.IsAuthorized(Roles.Admin)</c>,
///     <c>await user.IsAuthorized(product, nameof(Product.Mark))</c>.
/// </summary>
/// <remarks>
///     The same evaluation the <c>Authorize(…)</c> gate and an aggregate's own write ask, so a check in code, a hidden
///     button and a refused write can never disagree. A policy is asked through the authorization services of the work
///     in progress — the event handler, the render — and refuses where there are none.
/// </remarks>
public static class PrincipalAccess
{
    extension(ClaimsPrincipal principal)
    {
        /// <summary>Whether the user is signed in and in any one of <paramref name="roles" />.</summary>
        /// <param name="roles">The roles, comma-separated as <c>[Authorize(Roles = …)]</c> takes them; any one admits.</param>
        /// <returns>True when the roles admit the user.</returns>
        public Task<bool> IsAuthorized(string roles)
        {
            ArgumentNullException.ThrowIfNull(principal);
            ArgumentException.ThrowIfNullOrWhiteSpace(roles);
            return AccessRule.Allows(principal, [new AuthorizeAttribute { Roles = roles }], resource: null, AmbientServices.Current)
                .AsTask();
        }

        /// <summary>
        ///     Whether the aggregate's write <paramref name="operation" /> admits the user on <paramref name="resource" />:
        ///     its <c>[Authorize]</c>, a resource policy asked about that instance.
        /// </summary>
        /// <param name="resource">The aggregate the write would run on.</param>
        /// <param name="operation">The write's name, <c>nameof(Product.Mark)</c>.</param>
        /// <typeparam name="T">The aggregate.</typeparam>
        /// <returns>True when the write would run for the user.</returns>
        /// <exception cref="ArgumentException"><typeparamref name="T" /> has no write named <paramref name="operation" />.</exception>
        public Task<bool> IsAuthorized<T>(T resource, string operation)
            where T : class
        {
            ArgumentNullException.ThrowIfNull(principal);
            ArgumentNullException.ThrowIfNull(resource);
            return AccessRule.Allows(principal, OperationRules.Of(typeof(T), operation), resource, AmbientServices.Current).AsTask();
        }

        /// <summary>
        ///     Whether the aggregate's write <paramref name="operation" /> admits the user with no instance to ask about —
        ///     a create: <c>await user.IsAuthorized&lt;Supplier&gt;(nameof(Supplier.Create))</c>.
        /// </summary>
        /// <param name="operation">The write's name, <c>nameof(Supplier.Create)</c>.</param>
        /// <typeparam name="T">The aggregate.</typeparam>
        /// <returns>True when the write would run for the user.</returns>
        /// <exception cref="ArgumentException"><typeparamref name="T" /> has no write named <paramref name="operation" />.</exception>
        public Task<bool> IsAuthorized<T>(string operation)
            where T : class
        {
            ArgumentNullException.ThrowIfNull(principal);
            return AccessRule.Allows(principal, OperationRules.Of(typeof(T), operation), resource: null, AmbientServices.Current)
                .AsTask();
        }
    }
}
