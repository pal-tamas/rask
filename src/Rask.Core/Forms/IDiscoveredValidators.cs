namespace Rask.Core.Forms;

/// <summary>What an integration package installs in <see cref="DiscoveredValidators" />.</summary>
internal interface IDiscoveredValidators
{
    /// <summary>Whether <paramref name="type" /> borrows its aggregate's rules.</summary>
    /// <param name="type">The type to ask about.</param>
    bool Borrows(Type type);

    /// <summary>Runs the validator discovered for <paramref name="instance" />'s type; none found answers no failures.</summary>
    /// <param name="instance">The object to check.</param>
    /// <param name="services">The scope the validator's own dependencies come from.</param>
    /// <param name="cancellationToken">Cancels the rules in flight.</param>
    ValueTask<IReadOnlyList<KeyValuePair<string, string>>> Check(
        object instance, IServiceProvider services, CancellationToken cancellationToken);
}
