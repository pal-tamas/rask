using Microsoft.EntityFrameworkCore;
using Rask.Data;

namespace Rask.Auth.TypedId.Tests;

/// <summary>
///     An account that keeps a tenant in a <c>TenantId</c> it declares and says no <c>IBelongsTo&lt;Tenant&gt;</c>: the shape
///     RASK375 refuses, suppressed here so the run-time refusal behind it is what the test meets.
/// </summary>
/// <typeparam name="TShape">Unused: what keeps the type out of the generators.</typeparam>
#pragma warning disable RASK375 // the refused shape, written to meet the run-time refusal behind the diagnostic
public sealed class TenantColumnUser<TShape> : Aggregate<Guid>, IAccount
#pragma warning restore RASK375
{
    /// <summary>The tenant the app wrote, which nothing would keep apart.</summary>
    public Guid? TenantId { get; private set; }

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

    // The generators skip a generic type, so the opener IAccount asks for is written here.
    public new void Delete() => base.Delete();

    void IAccount.Write(AccountWrite write) => Email = write.Email ?? Email;
}

/// <summary>A context that maps only that account, as an app with no tenant aggregate would.</summary>
internal sealed class TenantColumnDb(DbContextOptions<TenantColumnDb> options) : DbContext(options), ITenantScoped
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TenantColumnUser<TenantColumnDb>>();
        modelBuilder.ApplyRaskConventions(this);
        modelBuilder.AddRaskAuth<TenantColumnUser<TenantColumnDb>, Guid>();
    }
}

/// <summary>
///     An account type that declares a tenant without saying whose it is never builds: its users would sign in to their
///     tenant while every tenant read and wrote every other tenant's accounts (RASK375).
/// </summary>
public sealed class TenantColumnAccountTests
{
    [Fact]
    public void An_account_declaring_a_TenantId_without_IBelongsTo_stops_the_model_from_being_built()
    {
        using var db = new TenantColumnDb(new DbContextOptionsBuilder<TenantColumnDb>().UseSqlite("Data Source=:memory:").Options);

        var refused = Assert.Throws<InvalidOperationException>(() => db.Model);

        Assert.Contains("declares a TenantId but says no IBelongsTo<Tenant>", refused.Message, StringComparison.Ordinal);
        Assert.Contains("RASK375", refused.Message, StringComparison.Ordinal);
    }
}
