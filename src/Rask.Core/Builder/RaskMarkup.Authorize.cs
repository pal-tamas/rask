using Rask.Core.Components;

namespace Rask.Core;

public abstract partial class RaskMarkup
{
    /// <summary>Shows its content to anyone signed in: <c>Authorize()[accountMenu]</c>.</summary>
    /// <returns>The gate; its content is what the user sees once admitted.</returns>
    protected static Authorize Authorize() => AuthorizeEntry.SignedIn();

    /// <summary>Shows its content to a user in any one of <paramref name="roles" />: <c>Authorize(Role.Admin)[adminPanel]</c>.</summary>
    /// <param name="roles">The roles; any one admits.</param>
    /// <returns>The gate; its content is what the user sees once admitted.</returns>
    /// <exception cref="ArgumentException">No role is given, or one has no name.</exception>
    protected static Authorize Authorize(params Role[] roles) => AuthorizeEntry.InRoles(roles);

    /// <summary>
    ///     Shows its content to whoever the aggregate's write <paramref name="operation" /> admits, its <c>[Authorize]</c>
    ///     asked of <paramref name="resource" />: <c>Authorize(product, nameof(Product.Mark))[markButton]</c>.
    /// </summary>
    /// <param name="resource">The aggregate the write would run on; a resource policy is asked about it.</param>
    /// <param name="operation">The write's name, <c>nameof(Product.Mark)</c>.</param>
    /// <typeparam name="T">The aggregate.</typeparam>
    /// <returns>The gate; its content is what the user sees once admitted.</returns>
    /// <exception cref="ArgumentException"><typeparamref name="T" /> has no write named <paramref name="operation" />.</exception>
    protected static Authorize Authorize<T>(T resource, string operation)
        where T : class =>
        AuthorizeEntry.To(resource, operation);

    /// <summary>
    ///     Shows its content to whoever the aggregate's write <paramref name="operation" /> admits, with no instance to
    ///     ask about — a create: <c>Authorize&lt;Supplier&gt;(nameof(Supplier.Create))[newButton]</c>.
    /// </summary>
    /// <param name="operation">The write's name, <c>nameof(Supplier.Create)</c>.</param>
    /// <typeparam name="T">The aggregate.</typeparam>
    /// <returns>The gate; its content is what the user sees once admitted.</returns>
    /// <exception cref="ArgumentException"><typeparamref name="T" /> has no write named <paramref name="operation" />.</exception>
    protected static Authorize Authorize<T>(string operation)
        where T : class =>
        AuthorizeEntry.To<T>(operation);
}
