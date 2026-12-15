using FluentValidation;
using Rask.Core.Forms;

namespace Rask;

// Not in Rask.Jobs or Rask.Core: the two passes need DataAnnotations' reflection and FluentValidation, and only the host
// packages reference every side. Referencing Rask IS the reference set, which is the same reasoning RaskBatteryWiring is
// a plain method rather than a discovery generator.

/// <summary>
///     Checks a job's payload at <c>Jobs.Enqueue</c>, and an <c>[OffThread]</c> argument before it leaves the page, with the
///     same two passes a form runs: its <c>DataAnnotations</c> attributes, then the <c>AbstractValidator&lt;T&gt;</c> written
///     for it — and the rules of every generated form model it carries.
/// </summary>
/// <remarks>Stateless: the scope a rule resolves its services from is the caller's, handed in with the payload.</remarks>
internal sealed class PayloadValidator : IPayloadValidator
{
    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<RequestValidationError>> Validate(object payload, IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(services);

        var errors = new List<RequestValidationError>();

        // The same pass a Form runs, shaped for a caller with no EditContext — its async rules awaited.
        foreach (var entry in await DataAnnotationsFieldValidator.ValidateAwaited(payload, services, Ambient.CancellationToken)
                     .ConfigureAwait(false))
        {
            errors.Add(new RequestValidationError(entry.Field, entry.Message));
        }

        if (RaskValidators.Find(payload.GetType())?.Invoke(services) is IValidator validator)
        {
            await Add(errors, validator, payload).ConfigureAwait(false);
        }

        // A generated form model the payload carries borrows its aggregate's rules (RaskValidators.BorrowsRules): they are
        // asked of what it holds, as its DataAnnotations attributes are, so a job refuses what the form would have.
        foreach (var node in ModelGraphWalker.Walk(payload).Skip(1).Where(static n => RaskValidators.BorrowsRules(n.GetType())))
        {
            if (RaskValidators.Find(node.GetType())?.Invoke(services) is IValidator borrowed)
            {
                await Add(errors, borrowed, node).ConfigureAwait(false);
            }
        }

        return errors;
    }

    private static async Task Add(List<RequestValidationError> errors, IValidator validator, object instance)
    {
        var result = await validator
            .ValidateAsync(new ValidationContext<object>(instance), Ambient.CancellationToken)
            .ConfigureAwait(false);

        foreach (var failure in result.Errors)
        {
            errors.Add(new RequestValidationError(failure.PropertyName ?? string.Empty, failure.ErrorMessage));
        }
    }
}
