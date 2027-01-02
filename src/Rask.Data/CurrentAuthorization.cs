namespace Rask.Data;

/// <summary>
///     Whether the principal of the work in flight may do something — <c>await Current.IsAuthorized(product,
///     nameof(Product.Mark))</c> — answered by the very rule the write asks, so what a page offers and what the write
///     refuses never disagree.
/// </summary>
/// <remarks>
///     The rule is the aggregate's <c>[Authorize]</c>: the operation's own, else the aggregate's, else what it inherits.
///     Its roles are asked of the principal, and its policy of the aggregate given as the resource, through ASP.NET's
///     <c>IAuthorizationService</c>. Markup asks the same with <c>Authorize(product, nameof(Product.Mark))[…]</c>.
/// </remarks>
public static class CurrentAuthorization
{
    extension(Current)
    {
        /// <summary>Whether the principal in flight is signed in and holds one of <paramref name="roles" />.</summary>
        /// <param name="roles">The roles, comma-separated as <c>[Authorize(Roles = …)]</c> takes them; any one is enough.</param>
        /// <returns>True when it holds one.</returns>
        public static Task<bool> IsAuthorized(string roles)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(roles);
            return Task.FromResult(WriteAuthorization.InRoles(roles));
        }

        /// <summary>
        ///     Whether the principal in flight may run <paramref name="operation" /> on <paramref name="resource" />:
        ///     <c>await Current.IsAuthorized(product, nameof(Product.Mark))</c>.
        /// </summary>
        /// <typeparam name="TAggregate">The aggregate.</typeparam>
        /// <param name="resource">The aggregate the operation would change, which its policy is asked about.</param>
        /// <param name="operation">The write: a step, a factory, <c>Create</c>, <c>Update</c> or <c>Delete</c>.</param>
        /// <returns>True when the write would be let through.</returns>
        /// <exception cref="ArgumentException">The aggregate has no write named <paramref name="operation" />.</exception>
        public static Task<bool> IsAuthorized<TAggregate>(TAggregate resource, string operation)
            where TAggregate : class, IAggregate
        {
            ArgumentNullException.ThrowIfNull(resource);
            return WriteAuthorization.Allows(typeof(TAggregate), operation, resource);
        }

        /// <summary>
        ///     Whether the principal in flight may run <paramref name="operation" /> with no aggregate in hand —
        ///     <c>await Current.IsAuthorized&lt;Supplier&gt;(nameof(Supplier.Create))</c>; a policy is asked with no
        ///     resource.
        /// </summary>
        /// <typeparam name="TAggregate">The aggregate.</typeparam>
        /// <param name="operation">The write: a step, a factory, <c>Create</c>, <c>Update</c> or <c>Delete</c>.</param>
        /// <returns>True when the write would be let through.</returns>
        /// <exception cref="ArgumentException">The aggregate has no write named <paramref name="operation" />.</exception>
        public static Task<bool> IsAuthorized<TAggregate>(string operation)
            where TAggregate : class, IAggregate =>
            WriteAuthorization.Allows(typeof(TAggregate), operation, resource: null);
    }
}
