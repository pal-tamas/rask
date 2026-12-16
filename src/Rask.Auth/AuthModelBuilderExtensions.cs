using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rask.Data;
using Rask.Jobs;
using Rask.Values;

namespace Rask.Auth;

/// <summary>Model-building helper for the account tables.</summary>
public static class AuthModelBuilderExtensions
{
    /// <summary>
    /// Maps the accounts: the app's user, its sessions, and the instance claim. Call from your context's
    /// <c>OnModelCreating</c>, before <c>ApplyRaskConventions()</c>.
    /// </summary>
    /// <param name="modelBuilder">The model builder.</param>
    /// <returns>The same model builder.</returns>
    public static ModelBuilder AddRaskAuth(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        // The app's user type, found at compile time. Nothing mapped when it declared none: an app with no user has no
        // accounts, and mapping tables for a type that does not exist would be a schema nobody asked for.
        return AuthUser.Binding?.Map(modelBuilder) ?? modelBuilder;
    }

    /// <summary>
    /// Maps the accounts for a named user type, when an app would rather say which than let the generator find it.
    /// </summary>
    /// <typeparam name="TUser">The application's user aggregate.</typeparam>
    /// <param name="modelBuilder">The model builder.</param>
    /// <returns>The same model builder.</returns>
    public static ModelBuilder AddRaskAuth<TUser>(this ModelBuilder modelBuilder)
        where TUser : Aggregate<Guid>, IAccount =>
        modelBuilder.AddRaskAuth<TUser, Guid>();

    /// <summary>
    /// Maps the accounts for a named user type and key, when an app would rather say which than let the generator find
    /// them: <c>modelBuilder.AddRaskAuth&lt;User, string&gt;()</c>.
    /// </summary>
    /// <typeparam name="TUser">The application's user aggregate.</typeparam>
    /// <typeparam name="TKey">
    /// Its key: a <see cref="Guid" />, an <see cref="int" />, a <see cref="long" />, a typed id over one of them, or a
    /// <see cref="string" /> holding a <see cref="Guid" />.
    /// </typeparam>
    /// <param name="modelBuilder">The model builder.</param>
    /// <returns>The same model builder.</returns>
    /// <exception cref="NotSupportedException"><typeparamref name="TKey" /> is none of them.</exception>
    /// <exception cref="InvalidOperationException">The user type's <see cref="SignInNameAttribute">[SignInName]</see> cannot be one.</exception>
    public static ModelBuilder AddRaskAuth<TUser, TKey>(this ModelBuilder modelBuilder)
        where TUser : Aggregate<TKey>, IAccount
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        AccountKey<TKey>.Require(typeof(TUser));
        AccountName<TUser, TKey>.Require();

        modelBuilder.Entity<TUser>(MapUser<TUser, TKey>);
        modelBuilder.Entity<Session>(MapSession);
        modelBuilder.Entity<Passkey>(MapPasskey);

        // A numbered account's sessions and passkeys keep its number, in a column of the key's own type: the user id a
        // device list or a hand-run query reads is the one the users table has. A key over a Guid keeps the Guid column.
        if (AccountKey<TKey>.NumberType is { } number)
        {
            AccountNumberColumn.Map(modelBuilder.Entity<Session>().Property(s => s.UserId), number);
            AccountNumberColumn.Map(modelBuilder.Entity<Passkey>().Property(p => p.UserId), number);
        }
        PruneOrphanedPasskeys<TUser, TKey>(modelBuilder.Entity<Passkey>());

        // The one row that makes "the first account is the administrator" a database guarantee.
        modelBuilder.ApplyConfiguration(new AuthInstanceClaimConfiguration());

        return modelBuilder;
    }

    private static void MapUser<TUser, TKey>(EntityTypeBuilder<TUser> b)
        where TUser : Aggregate<TKey>, IAccount
        where TKey : notnull
    {
        // Its generated stamps and its Version, mapped here too: a context that maps Rask's tables outside its migrations
        // need not call ApplyRaskConventions.
        ValueObjectColumn.MapStamps(b);

        // Unique on the normalized address WITHIN A TENANT: this is what makes "already registered" a
        // database guarantee rather than a check-then-insert race between two registrations arriving
        // together. Without tenants nothing sets TenantId, every row's TenantKey is Guid.Empty, and this
        // means exactly what a unique index on Email alone meant.
        //
        // Rask.Auth maps the tenant ITSELF: the app's User says BelongsTo<Tenant> Tenant, which gives the column the
        // tenant's key and a foreign key to it, but this one table's tenant is optional and never stamped — an
        // administrator belongs to no tenant, and a tenant-scoped row is stamped from the ambient tenant and refused
        // without one, so a tenant-scoped accounts table could not have an admin inserted into it at all.
        //
        // The index is on TenantKey, not TenantId, because NULL in a unique index is not portable: SQLite
        // and PostgreSQL treat two NULLs as distinct, so any number of admins could share one address,
        // while SQL Server treats them as equal, so only one could. TenantKey folds the null to
        // Guid.Empty (kept in step by Rask.Data's auditing interceptor), which is one ordinary index that
        // behaves the same on all three.
        AccountTenant.Map<TUser, TKey>(b);
        // By name: the account's columns are generated into the app's User, and its TenantKey is private there.
        b.Property<string>(nameof(IAccount.Email)).HasMaxLength(256).IsRequired();

        // An account that signs in by name holds the same guarantee on its name instead, and has no address: every row's
        // Email is empty, so a unique index on it would let exactly one account exist. Declared by type and name, as
        // its conversion — a value object such as Username — is the conventions' to add, which run after this.
        // A name whose value object says Unique (`record Username(string Value) : Text(Value), Unique`) has the index its
        // type declares — across every tenant — and no second one here.
        if (AccountName<TUser, TKey>.Property is { } name)
        {
            b.Property(name.PropertyType, name.Name).IsRequired();
            if (!typeof(Rask.Values.Unique).IsAssignableFrom(name.PropertyType))
            {
                b.HasIndex(Columns.TenantKey, name.Name).IsUnique();
            }
        }
        else
        {
            b.HasIndex(Columns.TenantKey, nameof(IAccount.Email)).IsUnique();
        }

        // The column keeps the name it had when the hash was a string, so an existing users table needs no migration.
        var password = b.Property<PasswordHash>(nameof(IAccount.Password))
            .HasConversion(new PasswordHashConverter())
            .HasMaxLength(PasswordHash.MaxLength)
            .IsRequired();
        DeclaredColumn.As(password, PasswordColumn);

        ValueObjectColumn.MapMoment(b.Property<Moment?>(nameof(IAccount.EmailConfirmedAt)));
        ValueObjectColumn.MapMoment(b.Property<Moment?>(nameof(IAccount.PasswordChangedAt)));
        b.PrimitiveCollection<IReadOnlyList<string>>(nameof(IAccount.Roles));
    }

    private static void MapSession(EntityTypeBuilder<Session> b)
    {
        ValueObjectColumn.MapStamps(b);
        // Not plain `sessions`: an app's own Session would claim the same table.
        b.ToTable("auth_sessions");
        b.HasIndex(s => s.UserId);
        b.Property(s => s.IpAddress).HasMaxLength(Session.IpAddressLength);
        b.Property(s => s.UserAgent).HasMaxLength(Session.UserAgentLength);
        ValueObjectColumn.MapMoment(b.Property(s => s.LastSeenAt));
        ValueObjectColumn.MapMoment(b.Property(s => s.ExpiresAt));

        // A session that ended or expired keeps its row a day, so a device list can still say "signed out yesterday", then
        // is pruned — hourly, as the sweep before it ran (Prune:Session; Rask:Jobs:Prune:Session:Keep|Every|Off). Ending
        // a session moves its expiry to now, so one column says both.
        b.Prune((s, keep) => s.ExpiresAt < Moment.At(Clock.Now - keep), keep: SessionGrace)
            .Every(TimeSpan.FromHours(1));
    }

    // A passkey whose account is gone signs in to nothing, and Rask's own account removal takes them with it — so what is left
    // is a row an app's own User.Delete(id), or a hand-run DELETE, left behind: deleted daily at 03:00 (Prune:Passkey,
    // Rask:Jobs:Prune:Passkey:At|Off). Not one NOT EXISTS: a passkey keeps its account as a Guid, and the account's key is
    // stored its own way — text for a string key, which a PostgreSQL uuid will not compare with — so the two columns are
    // never compared. See PasskeyOrphans.
    private static void PruneOrphanedPasskeys<TUser, TKey>(EntityTypeBuilder<Passkey> b)
        where TUser : Aggregate<TKey>, IAccount
        where TKey : notnull =>
        b.Prune(PasskeyOrphans<TUser, TKey>.Which);

    /// <summary>The password hash's column: <c>PasswordHash</c>, as it was before the hash had a type of its own.</summary>
    internal const string PasswordColumn = "PasswordHash";

    /// <summary>How long an ended or expired session's row is kept, unless <c>Rask:Jobs:Prune:Session:Keep</c> says otherwise.</summary>
    internal static readonly TimeSpan SessionGrace = TimeSpan.FromDays(1);

    private static void MapPasskey(EntityTypeBuilder<Passkey> b)
    {
        ValueObjectColumn.MapStamps(b);
        b.ToTable("auth_passkeys");
        b.HasIndex(p => p.UserId);

        // Unique, because a credential id is how an assertion finds its account: two rows claiming one id would make
        // "whose passkey is this?" a question with two answers.
        // Bounded because a unique index needs a bounded column on SQL Server, and because nothing legitimate is
        // larger: 1023 bytes is WebAuthn's own ceiling for a credential id.
        b.Property(p => p.CredentialId).HasMaxLength(Passkey.CredentialIdLength).IsRequired();
        b.Property(p => p.PublicKey).HasMaxLength(Passkey.PublicKeyLength).IsRequired();

        // Named explicitly because they are internal, and EF maps only public properties by convention. Leaving
        // the counter unmapped would have read back as zero on every sign-in, which is clone detection switched
        // off without anything saying so.
        b.Property(p => p.Algorithm);
        b.Property(p => p.SignCount);
        b.HasIndex(p => p.CredentialId).IsUnique();
        b.Property(p => p.Name).HasMaxLength(Passkey.NameLength).IsRequired();
        b.Property(p => p.Transports).HasMaxLength(Passkey.TransportsLength);
        ValueObjectColumn.MapMoment(b.Property(p => p.LastUsedAt));
    }
}
