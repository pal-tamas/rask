namespace Rask.Core.Forms;

/// <summary>
///     The validator an integration package discovered for a type — Rask.Validation.FluentValidation's
///     <c>AbstractValidator&lt;T&gt;</c> — asked of a whole object outside a form: a dispatched request, an API body.
/// </summary>
/// <remarks>
///     The hosts reach it through here, so they need not reference the package: it installs itself from its
///     <c>[ModuleInitializer]</c> once the app references it. With none installed no type has a discovered validator,
///     and the DataAnnotations pass is the whole check.
/// </remarks>
internal static class DiscoveredValidators
{
    private static volatile IDiscoveredValidators? _source;

    /// <summary>Installs the package's validators, replacing what was installed.</summary>
    /// <param name="source">The validators.</param>
    internal static void Use(IDiscoveredValidators source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _source = source;
    }

    /// <summary>
    ///     Whether <paramref name="type" /> is a generated form model that borrows its aggregate's rules, so a request
    ///     carrying it is asked them too.
    /// </summary>
    /// <param name="type">The type to ask about.</param>
    internal static bool Borrows(Type type) => _source?.Borrows(type) == true;

    /// <summary>
    ///     Runs the validator discovered for <paramref name="instance" />'s type, its async rules awaited.
    /// </summary>
    /// <param name="instance">The object to check.</param>
    /// <param name="services">The scope the validator's own dependencies come from.</param>
    /// <param name="cancellationToken">Cancels the rules in flight.</param>
    /// <returns>Each failure as its field path and message; none when no validator is discovered for the type.</returns>
    internal static ValueTask<IReadOnlyList<KeyValuePair<string, string>>> Check(
        object instance, IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(instance);
        return _source is { } source
            ? source.Check(instance, services, cancellationToken)
            : new ValueTask<IReadOnlyList<KeyValuePair<string, string>>>([]);
    }
}
