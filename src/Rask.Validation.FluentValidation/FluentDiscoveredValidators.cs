using FluentValidation;
using Rask.Core.Forms;

namespace Rask;

/// <summary>
///     The discovered <c>AbstractValidator&lt;T&gt;</c>s, asked of a whole object outside a form — a dispatched request, an
///     API body — through Core's <see cref="DiscoveredValidators" />, so the hosts run them without referencing this package.
/// </summary>
internal sealed class FluentDiscoveredValidators : IDiscoveredValidators
{
    /// <summary>The one instance <see cref="RaskValidators" /> installs.</summary>
    internal static FluentDiscoveredValidators Instance { get; } = new();

    private FluentDiscoveredValidators()
    {
    }

    /// <inheritdoc />
    public bool Borrows(Type type) => RaskValidators.BorrowsRules(type);

    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<KeyValuePair<string, string>>> Check(
        object instance, IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(instance);
        if (RaskValidators.Find(instance.GetType()) is not { } factory || factory(services) is not IValidator validator)
        {
            return [];
        }

        var result = await validator
            .ValidateAsync(new ValidationContext<object>(instance), cancellationToken)
            .ConfigureAwait(false);

        return [.. result.Errors.Select(static failure =>
            new KeyValuePair<string, string>(failure.PropertyName ?? string.Empty, failure.ErrorMessage))];
    }
}
