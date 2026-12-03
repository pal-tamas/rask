using Rask.Core.Forms;
using Rask.Cqrs;

namespace Rask;

/// <summary>
///     Validates a dispatched request with the validator discovered for it, if there is one — the same validator a
///     <c>Form</c> over that type would use (an <c>AbstractValidator&lt;T&gt;</c>, once the app references
///     Rask.Validation.FluentValidation).
/// </summary>
/// <typeparam name="TRequest">The request being dispatched.</typeparam>
internal sealed class DiscoveredRequestValidator<TRequest> : IRequestValidator<TRequest>
{
    private readonly IServiceProvider _services;

    /// <summary>Creates the validator over the dispatch scope.</summary>
    /// <param name="services">The scope the discovered validator's dependencies come from.</param>
    public DiscoveredRequestValidator(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        _services = services;
    }

    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<RequestValidationError>> Validate(TRequest request)
    {
        if (request is null || !RequestValidationSwitch.Validates)
        {
            return [];
        }

        var errors = new List<RequestValidationError>();
        await Add(errors, request).ConfigureAwait(false);

        // A generated form model the request carries borrows its aggregate's rules: they are asked of what arrived, as
        // its DataAnnotations attributes are, so the wire refuses what the form would have.
        foreach (var node in ModelGraphWalker.Walk(request).Skip(1).Where(static n => DiscoveredValidators.Borrows(n.GetType())))
        {
            await Add(errors, node).ConfigureAwait(false);
        }

        return errors;
    }

    private async Task Add(List<RequestValidationError> errors, object instance)
    {
        foreach (var (field, message) in await DiscoveredValidators.Check(instance, _services, Ambient.CancellationToken)
                     .ConfigureAwait(false))
        {
            errors.Add(new RequestValidationError(field, message));
        }
    }
}
