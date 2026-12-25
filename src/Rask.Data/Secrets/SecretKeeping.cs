using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Data;

/// <summary>
///     Where a <see cref="Rask.Values.Secret" /> column finds its <see cref="ISecrets" />: the work in progress's
///     services, else the one the host set at start.
/// </summary>
/// <remarks>
///     A value converter is built once per model and called with no services to hand, so it asks here. The host's
///     <see cref="Default" /> covers what runs outside any work — a seeder at start, a test.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class SecretKeeping
{
    private static readonly AsyncLocal<ISecrets?> InFlow = new();

    // The host whose start the flow came from: its own hosted services — a seeder — keep it, whatever host started after.
    private static readonly AsyncLocal<ISecrets?> HostStarted = new();
    private static ISecrets? _default;

    /// <summary>The secrets used when the work in progress has none: set by the host at start, or by a test.</summary>
    public static ISecrets? Default
    {
        get => Volatile.Read(ref _default);
        set => Volatile.Write(ref _default, value);
    }

    /// <summary>
    ///     Makes <paramref name="secrets" /> the ones the calling flow encrypts with when its work has none, over
    ///     <see cref="Default" /> — the test that calls it and what it awaits, so tests side by side each keep their own.
    ///     Test seam; not async, so it sets the flow of whatever calls it.
    /// </summary>
    internal static void UseInFlow(ISecrets? secrets) => InFlow.Value = secrets;

    /// <summary>
    ///     A host starting with <paramref name=\"secrets\" />: what its hosted services run outside any work uses them, over
    ///     <see cref=\"Default\" />. Not async, so it marks the flow of the host's start, which goes on to start the rest of
    ///     its hosted services.
    /// </summary>
    internal static void StartHost(ISecrets secrets)
    {
        HostStarted.Value = secrets;
    }

    /// <summary>The secrets to encrypt with now.</summary>
    /// <exception cref="InvalidOperationException">Nothing registered any.</exception>
    internal static ISecrets Current =>
        Ambient.Services?.GetService<ISecrets>() ?? InFlow.Value ?? HostStarted.Value ?? Default ?? throw new InvalidOperationException(
            "A Secret column was written or read, but no ISecrets is registered to encrypt it with. A Rask.Server host " +
            "registers one over its Data Protection key ring; a host wired by hand registers its own " +
            "(services.AddSingleton<ISecrets, …>()), and a test sets SecretKeeping.Default.");
}
