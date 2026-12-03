using System.ComponentModel;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Data;

/// <summary>
///     Where a <see cref="Secret" /> column finds the key ring it is encrypted with: the work in progress's
///     <see cref="IDataProtectionProvider" />, else the one the host set at start.
/// </summary>
/// <remarks>
///     A value converter is built once per model and called with no services to hand, so it asks here. The host's
///     <see cref="Default" /> covers what runs outside any work — a seeder at start, a migration's data step, a test.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class SecretKeeping
{
    /// <summary>What every secret's purpose starts with, so its ciphertext is no cookie, token or link of the host's.</summary>
    internal const string Purpose = "Rask.Values.Secret";

    private static readonly AsyncLocal<IDataProtectionProvider?> InFlow = new();
    private static IDataProtectionProvider? _default;

    /// <summary>The key ring used when the work in progress has none: set by the host at start, or by a test.</summary>
    public static IDataProtectionProvider? Default
    {
        get => Volatile.Read(ref _default);
        set => Volatile.Write(ref _default, value);
    }

    /// <summary>
    ///     Makes <paramref name="provider" /> the key ring the calling flow encrypts with when its work has none, over
    ///     <see cref="Default" /> — the test that calls it and what it awaits, so tests side by side each keep their own.
    ///     Test seam; not async, so it sets the flow of whatever calls it.
    /// </summary>
    internal static void UseInFlow(IDataProtectionProvider? provider) => InFlow.Value = provider;

    /// <summary>The protector a secret of type <typeparamref name="T" /> is encrypted with now.</summary>
    /// <typeparam name="T">The secret.</typeparam>
    /// <returns>The protector, under Rask's purpose and the secret's own.</returns>
    /// <exception cref="InvalidOperationException">No key ring is registered.</exception>
    internal static IDataProtector Protector<T>()
        where T : Secret, IStoredSecret<T> =>
        Current.CreateProtector(Purpose, T.Purpose);

    private static IDataProtectionProvider Current =>
        Ambient.Services?.GetService<IDataProtectionProvider>() ?? InFlow.Value ?? Default ?? throw new InvalidOperationException(
            "A Secret column was written or read, but no Data Protection key ring is registered to encrypt it with. A Rask.Server " +
            "host registers one; a host wired by hand calls services.AddDataProtection(), and a test sets SecretKeeping.Default.");
}
