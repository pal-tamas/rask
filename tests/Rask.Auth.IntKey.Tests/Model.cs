using Rask.Data;

namespace Rask.Auth.IntKey.Tests;

/// <summary>A company the app keeps apart from the others, numbered by the store.</summary>
public sealed class Tenant : Aggregate<int>, ITenant
{
    /// <summary>The company's name.</summary>
    public string Name { get; private set; } = "";

    /// <summary>An empty row, for a test that writes one as a table holds it.</summary>
    /// <returns>A company with nothing set.</returns>
    public static Tenant Blank() => new();
}

/// <summary>A users table older than Rask: <c>User : Aggregate&lt;int&gt;, IUser, IBelongsTo&lt;Tenant&gt;</c>.</summary>
public sealed partial class User : Aggregate<int>, IUser, IBelongsTo<Tenant>
{
    /// <summary>The company the user works for, or none for an administrator.</summary>
    public int? TenantId { get; private set; }

    /// <summary>Moves the user into <paramref name="tenant" />.</summary>
    /// <param name="tenant">The company.</param>
    public void JoinTenant(int tenant) => TenantId = tenant;

    /// <summary>An empty row, for a test that writes one as the app's own users table held it.</summary>
    /// <returns>A user with nothing set.</returns>
    public static User Blank() => new();
}

/// <summary>A note of a company's, signed by the user who wrote it: a tenant's row that names a tenant's user.</summary>
public sealed class Memo : Aggregate<int>, IBelongsTo<Tenant>
{
    /// <summary>What the note says.</summary>
    public string Text { get; private set; } = "";

    /// <summary>Who wrote it: one of the company's users, or an administrator of none.</summary>
    public BelongsTo<User>? Author { get; private set; }

    /// <summary>A note <paramref name="author" /> wrote.</summary>
    /// <param name="author">The user's number.</param>
    /// <param name="text">What it says.</param>
    /// <returns>The note, not yet saved.</returns>
    public static Memo By(int author, string text) => new() { Author = BelongsTo.Of<User, int>(author), Text = text };

    /// <summary>Signs the note over to <paramref name="author" />.</summary>
    /// <param name="author">The user's number.</param>
    public void SignedBy(int author) => Author = BelongsTo.Of<User, int>(author);
}
