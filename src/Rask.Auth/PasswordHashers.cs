using Microsoft.Extensions.DependencyInjection;

namespace Rask.Auth;

/// <summary>
/// Where a <see cref="PasswordHash" /> finds the hasher it hashes and checks with: the work in progress's, else the one the
/// host set at start, else PBKDF2 at its default cost.
/// </summary>
/// <remarks>
/// A value object is made with nothing injected, so it asks here. The hasher is the one Rask.Auth's own sign-in uses, built
/// from <see cref="AuthOptions" />, so one rule hashes and checks every password the app holds.
/// </remarks>
internal static class PasswordHashers
{
    private static readonly AsyncLocal<PasswordHasher?> InFlow = new();
    private static readonly Lazy<PasswordHasher> Fallback = new(static () => new PasswordHasher());
    private static PasswordHasher? _atStart;

    /// <summary>The host's hasher, for what runs outside any work — a seeder at start, a hosted service.</summary>
    internal static PasswordHasher? AtStart
    {
        get => Volatile.Read(ref _atStart);
        set => Volatile.Write(ref _atStart, value);
    }

    /// <summary>The hasher to use now.</summary>
    internal static PasswordHasher Current =>
        InFlow.Value ?? Ambient.Services?.GetService<PasswordHasher>() ?? AtStart ?? Fallback.Value;

    /// <summary>
    /// Makes <paramref name="hasher" /> the one the calling flow uses over every other. Test seam; not async, so it sets
    /// the flow of whatever calls it.
    /// </summary>
    internal static void UseInFlow(PasswordHasher? hasher) => InFlow.Value = hasher;
}
