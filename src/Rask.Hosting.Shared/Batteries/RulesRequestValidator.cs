using Rask.Core.Forms;
using Rask.Cqrs;

namespace Rask;

/// <summary>
///     Validates a dispatched request with its own <c>IRules.Rules()</c>, each problem under the member it names — the
///     same rules a <c>Form</c> over that type asks, and an endpoint that binds it.
/// </summary>
/// <typeparam name="TRequest">The request being dispatched.</typeparam>
internal sealed class RulesRequestValidator<TRequest> : IRequestValidator<TRequest>
{
    /// <inheritdoc />
    public ValueTask<IReadOnlyList<RequestValidationError>> Validate(TRequest request) =>
        ModelRules.ErrorsOf(request, Ambient.CancellationToken);
}
