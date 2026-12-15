using Rask.Data;

namespace Rask.Auth.TypedId.Tests;

/// <summary>The tenant's id: a typed id over a Guid, as TA's and Eszaf's are once they move off their own.</summary>
/// <param name="Value">The Guid it holds.</param>
public readonly partial record struct TenantId(Guid Value);

/// <summary>The account's id: a typed id over a Guid.</summary>
/// <param name="Value">The Guid it holds.</param>
public readonly partial record struct UserId(Guid Value);

/// <summary>A company the app keeps apart from the others — and archives once it leaves.</summary>
public sealed class Tenant : Aggregate<TenantId>, ITenant
{
    /// <summary>When the company left, or none while it is with us.</summary>
    public Rask.Values.Timestamp? ArchivedAt { get; }

    /// <summary>Archives the company: its users can no longer sign in.</summary>
    public new void Archive() => base.Archive();

    /// <summary>Brings the company back.</summary>
    public new void Restore() => base.Restore();

    /// <summary>The company's name.</summary>
    public string Name { get; private set; } = "";

    /// <summary>An empty row, for a test that writes one as a table holds it.</summary>
    /// <returns>A company with nothing set.</returns>
    public static Tenant Blank() => new();
}

/// <summary>The owner-approved shape: <c>User : Aggregate&lt;UserId&gt;, IUser, IBelongsTo&lt;Tenant&gt;</c>.</summary>
public sealed partial class User : Aggregate<UserId>, IUser, IBelongsTo<Tenant>
{
    /// <summary>The company the user works for, or none for an administrator.</summary>
    public TenantId? TenantId { get; private set; }

    /// <summary>Moves the user into <paramref name="tenant" />.</summary>
    /// <param name="tenant">The company.</param>
    public void JoinTenant(TenantId tenant) => TenantId = tenant;
}
