using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Data;

namespace Rask.Auth;

/// <summary>
/// The application's account type, found at compile time so nothing has to name it.
/// </summary>
/// <remarks>
/// <para>
/// Rask ships no user class of its own. An app declares one — <c>rask new</c> writes
/// <c>public sealed class User : UserAggregate&lt;UserId&gt;</c> into <c>Features/Shared</c> — and a source generator emits a
/// <c>[ModuleInitializer]</c> calling <see cref="Use{TUser,TKey}()" />, so <c>AddRaskAuth()</c> and
/// <c>modelBuilder.AddRaskAuth()</c> work with no type argument and no registration.
/// </para>
/// <para>
/// Generated, not reflected: the binding closes over the user type at compile time, so nothing scans an
/// assembly and a trimmed publish cannot lose the account tables.
/// </para>
/// <para>
/// An app that declares no user type has no accounts, and the auth battery is simply not wired — which
/// is the honest outcome, rather than mapping tables for a user that does not exist.
/// </para>
/// </remarks>
public static class AuthUser
{
    /// <summary>The declared user type, or <c>null</c> when the app has none.</summary>
    public static Type? Type => Binding?.UserType;

    /// <summary>Whether the app declared a user type.</summary>
    public static bool Exists => Binding is not null;

    internal static IAuthUserBinding? Binding { get; private set; }

    /// <summary>Names the application's user type and its key. Called by generated code.</summary>
    /// <typeparam name="TUser">The application's user: the aggregate that derives from <see cref="UserAggregate{TKey}" />.</typeparam>
    /// <typeparam name="TKey">
    /// Its key: a <see cref="Guid" />, an <see cref="int" />, a <see cref="long" />, or a <see cref="string" /> holding a
    /// <see cref="Guid" />. A typed id is named with <see cref="Use{TUser,TKey}(Func{Guid,TKey},Func{TKey,Guid})" />, or its
    /// <see cref="int" /> and <see cref="long" /> siblings.
    /// </typeparam>
    public static void Use<TUser, TKey>()
        where TUser : Aggregate<TKey>, IAccount, new()
        where TKey : notnull
    {
        Binding = new UserBinding<TUser, TKey>();
        TestAccounts.SignIn = TestAccount<TUser, TKey>.SignIn;
    }

    /// <summary>Names the application's user type keyed by a typed id over a <see cref="Guid" />. Called by generated code.</summary>
    /// <typeparam name="TUser">The application's user: the aggregate that derives from <see cref="UserAggregate{TKey}" />.</typeparam>
    /// <typeparam name="TKey">Its key: a typed id over a <see cref="Guid" /> — <c>UserId(Guid Value)</c>.</typeparam>
    /// <param name="wrap">The id holding a value: <c>value =&gt; new UserId(value)</c>.</param>
    /// <param name="unwrap">The value an id holds: <c>id =&gt; id.Value</c>.</param>
    /// <remarks>
    /// Rask carries the signed-in user as the <see cref="Guid" /> the id holds — its sessions, passkeys, claims and events
    /// — so the id's column is the <see cref="Guid" /> one it replaces, and moving a users table from <see cref="Guid" />
    /// to a <c>UserId</c> over one changes no column.
    /// </remarks>
    public static void Use<TUser, TKey>(Func<Guid, TKey> wrap, Func<TKey, Guid> unwrap)
        where TUser : Aggregate<TKey>, IAccount, new()
        where TKey : struct
    {
        ArgumentNullException.ThrowIfNull(wrap);
        ArgumentNullException.ThrowIfNull(unwrap);
        AccountKey<TKey>.Typed(wrap, unwrap);
        Use<TUser, TKey>();
    }

    /// <summary>Names the application's user type keyed by a typed id over an <see cref="int" />. Called by generated code.</summary>
    /// <typeparam name="TUser">The application's user: the aggregate that derives from <see cref="UserAggregate{TKey}" />.</typeparam>
    /// <typeparam name="TKey">Its key: a typed id over an <see cref="int" /> — <c>UserId(int Value)</c>.</typeparam>
    /// <param name="wrap">The id holding a value: <c>(int value) =&gt; new UserId(value)</c>.</param>
    /// <param name="unwrap">The value an id holds: <c>id =&gt; id.Value</c>.</param>
    /// <remarks>
    /// The identity column numbers a new account. Rask carries it as the <see cref="Guid" /> that holds the number, as it
    /// carries a numbered tenant, and its sessions and passkeys keep the number in an <see cref="int" /> column.
    /// </remarks>
    public static void Use<TUser, TKey>(Func<int, TKey> wrap, Func<TKey, int> unwrap)
        where TUser : Aggregate<TKey>, IAccount, new()
        where TKey : struct
    {
        ArgumentNullException.ThrowIfNull(wrap);
        ArgumentNullException.ThrowIfNull(unwrap);
        AccountKey<TKey>.Numbered(wrap, unwrap);
        Use<TUser, TKey>();
    }

    /// <summary>Names the application's user type keyed by a typed id over a <see cref="long" />. Called by generated code.</summary>
    /// <typeparam name="TUser">The application's user: the aggregate that derives from <see cref="UserAggregate{TKey}" />.</typeparam>
    /// <typeparam name="TKey">Its key: a typed id over a <see cref="long" /> — <c>UserId(long Value)</c>.</typeparam>
    /// <param name="wrap">The id holding a value: <c>(long value) =&gt; new UserId(value)</c>.</param>
    /// <param name="unwrap">The value an id holds: <c>id =&gt; id.Value</c>.</param>
    /// <remarks>
    /// The identity column numbers a new account. Rask carries it as the <see cref="Guid" /> that holds the number, as it
    /// carries a numbered tenant, and its sessions and passkeys keep the number in a <see cref="long" /> column.
    /// </remarks>
    public static void Use<TUser, TKey>(Func<long, TKey> wrap, Func<TKey, long> unwrap)
        where TUser : Aggregate<TKey>, IAccount, new()
        where TKey : struct
    {
        ArgumentNullException.ThrowIfNull(wrap);
        ArgumentNullException.ThrowIfNull(unwrap);
        AccountKey<TKey>.Numbered(wrap, unwrap);
        Use<TUser, TKey>();
    }

    /// <summary>Whether the declared user is numbered by the store: keyed by an <see cref="int" />, a <see cref="long" />, or a typed id over one.</summary>
    internal static bool IsNumbered => Binding?.Numbered == true;

    /// <summary>Forgets the declared user type. Test seam.</summary>
    public static void Reset()
    {
        Binding = null;
        TestAccounts.SignIn = null;
    }

    // A generic METHOD on a non-generic interface is what makes this work with no reflection: TUser is
    // closed by the generated call, TContext stays open for the caller, and the compiler emits both.
    private sealed class UserBinding<TUser, TKey> : IAuthUserBinding
        where TUser : Aggregate<TKey>, IAccount, new()
        where TKey : notnull
    {
        public Type UserType => typeof(TUser);

        public bool Numbered => AccountKey<TKey>.IsNumbered;

        public ModelBuilder Map(ModelBuilder modelBuilder) => modelBuilder.AddRaskAuth<TUser, TKey>();

        public IServiceCollection Add<TContext>(IServiceCollection services, Action<AuthOptions>? configure)
            where TContext : DbContext =>
            services.AddRaskAuth<TContext, TUser, TKey>(configure);

        public void AddForTests<TContext>(IServiceCollection services)
            where TContext : DbContext =>
            AuthTestDatabase.Add<TContext, TUser, TKey>(services);
    }
}
