using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Data;

/// <summary>
///     Where a <see cref="Rask.Values.Password" /> column finds its <see cref="IPasswordHashes" />: the work in progress's
///     services, else the one the host set at start.
/// </summary>
/// <remarks>
///     A value converter is built once per model and called with no services to hand, so it asks here. The host's
///     <see cref="Default" /> covers what runs outside any work — a seeder at start, a test.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class PasswordKeeping
{
    private static readonly AsyncLocal<IPasswordHashes?> InFlow = new();

    // The host whose start the flow came from: its own hosted services — a seeder — keep it, whatever host started after.
    private static readonly AsyncLocal<IPasswordHashes?> HostStarted = new();
    private static IPasswordHashes? _default;

    /// <summary>The hasher used when the work in progress has none: set by the host at start, or by a test.</summary>
    public static IPasswordHashes? Default
    {
        get => Volatile.Read(ref _default);
        set => Volatile.Write(ref _default, value);
    }

    /// <summary>
    ///     Makes <paramref name="hashes" /> the one the calling flow hashes with when its work has none, over
    ///     <see cref="Default" />. Test seam; not async, so it sets the flow of whatever calls it.
    /// </summary>
    internal static void UseInFlow(IPasswordHashes? hashes) => InFlow.Value = hashes;

    /// <summary>
    ///     A host starting with <paramref name=\"hashes\" />: what its hosted services run outside any work uses them, over
    ///     <see cref=\"Default\" />. Not async, so it marks the flow of the host's start, which goes on to start the rest of
    ///     its hosted services.
    /// </summary>
    internal static void StartHost(IPasswordHashes hashes)
    {
        HostStarted.Value = hashes;
    }

    /// <summary>The hasher to use now.</summary>
    /// <exception cref="InvalidOperationException">Nothing registered one.</exception>
    internal static IPasswordHashes Current =>
        Ambient.Services?.GetService<IPasswordHashes>() ?? InFlow.Value ?? HostStarted.Value ?? Default ?? throw new InvalidOperationException(
            "A Password column was written or checked, but no IPasswordHashes is registered to hash it with. A Rask.Server host " +
            "registers Rask.Auth's hasher; a host wired by hand registers its own (services.AddSingleton<IPasswordHashes, …>()), " +
            "and a test sets PasswordKeeping.Default.");
}
