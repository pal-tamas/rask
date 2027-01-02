using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Configuration;
using Rask.Data;
using Rask.SqlServer;

namespace Rask.Auth.TypedId.Tests;

/// <summary>
///     The account as an app had it before moving to typed ids: keyed by a Guid, its tenant the <c>Guid?</c> column Rask.Auth
///     maps on every account (an account that declared it without <c>IBelongsTo&lt;Tenant&gt;</c> is RASK375).
///     Generic, so no generator takes it for this project's user or a second tenant.
/// </summary>
/// <typeparam name="TShape">Unused: what keeps the type out of the generators.</typeparam>
public sealed class GuidUser<TShape> : Aggregate<Guid>, IAccount
{
    public global::Rask.Values.Moment CreatedAt { get; }
    public global::Rask.Values.Moment UpdatedAt { get; }

    // The account's members as the build generates them into a user: a generic class gets none, so they are written here.
    public string Email { get; private set; } = "";

    public PasswordHash Password { get; private set; } = PasswordHash.None;

    public Rask.Values.Moment? EmailConfirmedAt { get; private set; }

    public Rask.Values.Moment? PasswordChangedAt { get; private set; }

    public IReadOnlyList<string> Roles { get; private set; } = [];

    public bool IsEmailConfirmed => EmailConfirmedAt is not null;

    private Guid TenantKey { get; set; }

    Guid IAccount.TenantKey => TenantKey;

    Guid IAccount.AccountId => Id;

    public bool IsInRole(Role role) => Roles.Contains(role.Name, StringComparer.Ordinal);

    public void GrantRole(Role role) => Roles = [.. Roles, role.Name];

    IEnumerable<System.Security.Claims.Claim> IAccount.Claims() => [];

    void IAccount.Write(AccountWrite write) => Email = write.Email ?? Email;

    public new void Delete() => base.Delete();
}

/// <summary>The tenant as the app had it: keyed by a Guid.</summary>
/// <typeparam name="TShape">Unused: what keeps the type out of the generators.</typeparam>
public sealed class GuidTenant<TShape> : Aggregate<Guid>
{
    /// <summary>The company's name.</summary>
    public string Name { get; private set; } = "";
}

/// <summary>
///     The model of the app before the move: the same Rask context, its typed tables swapped for the Guid-keyed ones
///     under the same names.
/// </summary>
internal sealed class BeforeTypedIds(DbContextOptions<BeforeTypedIds> options) : RaskDbContext(options)
{
    /// <summary>The tables Rask names <see cref="Tenant" /> and <see cref="User" />: snake case, plural.</summary>
    internal const string Tenants = "tenants";

    /// <inheritdoc cref="Tenants" />
    internal const string Users = "users";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // The app's own tables first, so the Rask conventions the base applies reach them as they reach the app's
        // generated ones; then the account tables, after the base, as RaskApp's context maps them.
        modelBuilder.Entity<GuidTenant<BeforeTypedIds>>().ToTable(Tenants);
        modelBuilder.Entity<GuidUser<BeforeTypedIds>>().ToTable(Users);
        base.OnModelCreating(modelBuilder);
        modelBuilder.Ignore<User>();
        modelBuilder.Ignore<Tenant>();
        modelBuilder.AddRaskAuth<GuidUser<BeforeTypedIds>, Guid>();
    }
}

/// <summary>
///     Moving <c>User : Aggregate&lt;Guid&gt;, IUser</c> to <c>User : Aggregate&lt;UserId&gt;, IUser, IBelongsTo&lt;Tenant&gt;</c> (and the
///     tenant to a <c>TenantId</c>) changes no column: a typed id over a Guid is stored as that Guid, so the account's key,
///     its sessions' and passkeys' <c>UserId</c> and its <c>TenantId</c> keep their store types. The tenant adds its foreign
///     key, and the index over <c>tenant_id</c> every table its filter reads by gets.
/// </summary>
public sealed class TypedIdMigrationTests
{
    // What the generated registration of a non-generic account says: the account's generated CreatedAt and UpdatedAt,
    // its Version and its public Delete().
    static TypedIdMigrationTests() =>
        ConventionRegistry.Declare(
            typeof(GuidUser<BeforeTypedIds>),
            TraitSet.Created | TraitSet.Updated | TraitSet.Versioned | TraitSet.Deletable);

    [Fact]
    public void Moving_the_account_and_its_tenant_to_typed_ids_over_a_guid_only_adds_the_tenant_s_index_and_foreign_key()
    {
        using var before = new BeforeTypedIds(SqlServer<BeforeTypedIds>());
        using var after = new TypedDb(SqlServer<TypedDb>());

        // The tenant declares an ArchivedAt for the archive tests (TypedAccountTests): its column is no part of the move.
        var operations = after.GetService<IMigrationsModelDiffer>().GetDifferences(
            before.GetService<IDesignTimeModel>().Model.GetRelationalModel(),
            after.GetService<IDesignTimeModel>().Model.GetRelationalModel())
            .Where(static o => o is not AddColumnOperation { Name: "archived_at" })
            .ToList();

        // The account of a tenant is filtered by it on every read, so it is indexed by it as every table of the tenant is.
        Assert.Equal(2, operations.Count);
        var index = Assert.Single(operations.OfType<CreateIndexOperation>());
        Assert.Equal(BeforeTypedIds.Users, index.Table);
        Assert.Equal(["tenant_id"], index.Columns);
        var added = Assert.Single(operations.OfType<AddForeignKeyOperation>());
        Assert.Equal((BeforeTypedIds.Users, BeforeTypedIds.Tenants), (added.Table, added.PrincipalTable));
        Assert.Equal(["tenant_id"], added.Columns);
    }

    // SQL Server, where a Guid is a uniqueidentifier and text is not: the provider that would show a key that changed type.
    private static DbContextOptions<TContext> SqlServer<TContext>()
        where TContext : DbContext =>
        new DbContextOptionsBuilder<TContext>().UseRaskSqlServer(Configured(), o => o.CompatibilityLevel = 160).Options;

    private static IServiceProvider Configured() =>
        new ConfigurationServices(new ConfigurationBuilder()
            .AddInMemoryCollection([new KeyValuePair<string, string?>("Rask:ConnectionStrings:App", "Server=localhost;Database=Rask")])
            .Build());

    // Just the configuration: all UseRaskSqlServer asks the provider for.
    private sealed class ConfigurationServices(IConfiguration configuration) : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType == typeof(IConfiguration) ? configuration : null;
    }
}
