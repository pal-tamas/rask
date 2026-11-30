using Microsoft.EntityFrameworkCore;
using Rask.Data;

namespace Rask.Auth.Tests;

/// <summary>An account of an app that signs its people in itself: a name and the hash of a password.</summary>
public sealed class Member : Aggregate<Guid>
{
    private Member() { }

    public string Name { get; private set; } = "";

    public PasswordHash Password { get; private set; } = null!;

    public static Member Join(string name, string password) => new() { Id = Guid.NewGuid(), Name = name, Password = PasswordHash.Of(password) };

    /// <summary>A member brought over from another system with the hash it had there.</summary>
    internal static Member CarriedOver(string name, PasswordHash password) => new() { Id = Guid.NewGuid(), Name = name, Password = password };

    /// <summary>Whether <paramref name="typed" /> is the password — renewing a hash made the old way on the way.</summary>
    public bool SignsInWith(string typed)
    {
        if (!Password.Accepts(typed))
        {
            return false;
        }

        if (Password.NeedsRehash)
        {
            Password = PasswordHash.Of(typed);
        }

        return true;
    }
}

/// <summary>A key a partner calls the API with: handed out once, kept as its hash.</summary>
public sealed class ApiKey : Aggregate<Guid>
{
    private ApiKey() { }

    public string Label { get; private set; } = "";

    public SecretToken Token { get; private set; } = null!;

    public static (ApiKey Key, string Token) Issue(string label)
    {
        var (token, stored) = SecretToken.Create();
        return (new ApiKey { Id = Guid.NewGuid(), Label = label, Token = stored }, token);
    }
}

/// <summary>A context of the app's own over the two, with the conversions the generated model registers.</summary>
public sealed class HashedValuesContext(DbContextOptions<HashedValuesContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Member>().ToTable("members");
        modelBuilder.Entity<ApiKey>().ToTable("api_keys");
    }
}
