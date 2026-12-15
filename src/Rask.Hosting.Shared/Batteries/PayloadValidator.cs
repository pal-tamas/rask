using Rask.Core.Forms;

namespace Rask;

/// <summary>
///     Checks a job's payload at <c>Jobs.Enqueue</c>, and an <c>[OffThread]</c> argument before it leaves the page, with
///     the rules a form over it asks: its own <c>IRules.Rules()</c>. Its single values are its value objects', which
///     refused a bad one as they were made.
/// </summary>
/// <remarks>Stateless: the rules reach the store through the ambient work, as an aggregate's do.</remarks>
internal sealed class PayloadValidator : IPayloadValidator
{
    /// <inheritdoc />
    public ValueTask<IReadOnlyList<RequestValidationError>> Validate(object payload, IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(services);
        return ModelRules.ErrorsOf(payload, Ambient.CancellationToken);
    }
}
