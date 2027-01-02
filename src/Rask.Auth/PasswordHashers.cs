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

    // The host whose start the flow came from: its own hosted services keep its hasher, whatever host started after.
    private static readonly AsyncLocal<PasswordHasher?> HostStarted = new();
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
        InFlow.Value ?? Ambient.Services?.GetService<PasswordHasher>() ?? HostStarted.Value ?? AtStart ?? Fallback.Value;

    /// <summary>
    /// A host starting with <paramref name="hasher" />: its hosted services use it outside any work, over
    /// <see cref="AtStart" />. Not async, so it marks the flow of the host's start.
    /// </summary>
    internal static void StartHost(PasswordHasher hasher) => HostStarted.Value = hasher;

    /// <summary>
    /// Makes <paramref name="hasher" /> the one the calling flow uses over every other. Test seam; not async, so it sets
    /// the flow of whatever calls it.
    /// </summary>
    internal static void UseInFlow(PasswordHasher? hasher) => InFlow.Value = hasher;
}
