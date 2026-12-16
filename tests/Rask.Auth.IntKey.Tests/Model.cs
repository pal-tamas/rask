using Rask.Data;

namespace Rask.Auth.IntKey.Tests;

/// <summary>A company the app keeps apart from the others, numbered by the store.</summary>
public sealed class Tenant : TenantAggregate<int>
{
    /// <summary>The company's name.</summary>
    public string Name { get; private set; } = "";

    /// <summary>An empty row, for a test that writes one as a table holds it.</summary>
    /// <returns>A company with nothing set.</returns>
    public static Tenant Blank() => new();
}

/// <summary>
///     A users table older than Rask: <c>User : UserAggregate&lt;int&gt;</c> with
///     <c>public BelongsTo&lt;Tenant&gt;? Tenant { get; }</c>.
/// </summary>
public sealed class User : UserAggregate<int>
{
    /// <summary>The company the user works for, or none for an administrator. Rask writes it.</summary>
    public BelongsTo<Tenant>? Tenant { get; }

    /// <summary>An empty row, for a test that writes one as the app's own users table held it.</summary>
    /// <returns>A user with nothing set.</returns>
    public static User Blank() => new();
}
