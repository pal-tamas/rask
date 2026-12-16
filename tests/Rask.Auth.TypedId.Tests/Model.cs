using Rask.Data;

namespace Rask.Auth.TypedId.Tests;

/// <summary>The tenant's id: a typed id over a Guid, as TA's and Eszaf's are once they move off their own.</summary>
/// <param name="Value">The Guid it holds.</param>
public readonly partial record struct TenantId(Guid Value);

/// <summary>The account's id: a typed id over a Guid.</summary>
/// <param name="Value">The Guid it holds.</param>
public readonly partial record struct UserId(Guid Value);

/// <summary>A company the app keeps apart from the others — and archives once it leaves.</summary>
public sealed class Tenant : TenantAggregate<TenantId>
{
    /// <summary>When the company left, or none while it is with us.</summary>
    public Rask.Values.Moment? ArchivedAt { get; }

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

/// <summary>
///     The owner-approved shape: <c>User : UserAggregate&lt;UserId&gt;</c> with
///     <c>public BelongsTo&lt;Tenant&gt;? Tenant { get; }</c>.
/// </summary>
public sealed class User : UserAggregate<UserId>
{
    /// <summary>The company the user works for, or none for an administrator. Rask writes it.</summary>
    public BelongsTo<Tenant>? Tenant { get; }
}
