using Rask.Values;
using Rask.Wire;

namespace Rask.Core.Forms;

// What a form over an IRules model registers by itself: the model's Rules(), asked as a field is committed — each problem
// about that field shown under it — and on submit, every problem under the member it names. A problem about the model as
// a whole, or about a member nothing is bound to, is the form's own message (Validation.Summary shows it). The rules may
// ask the store, so EditContext keeps them from a value still being typed, as it does a store's.
internal sealed class RulesFieldValidator : IAsyncFieldValidator
{
    /// <summary>Whether a form over <paramref name="model" /> asks rules of its own.</summary>
    internal static bool Applies(object model) => model is IRules;

    public async ValueTask Validate(EditContext context, CancellationToken cancellationToken)
    {
        foreach (var failure in await ModelRules.Of(context.Model, cancellationToken).ConfigureAwait(false))
        {
            context.AddValidationMessage(Under(context, failure), failure.Message);
        }
    }

    public async ValueTask ValidateField(EditContext context, FieldIdentifier field, CancellationToken cancellationToken)
    {
        var failures = await ModelRules.Of(context.Model, cancellationToken).ConfigureAwait(false);
        foreach (var failure in failures.Where(failure => Under(context, failure).Equals(field)))
        {
            context.AddValidationMessage(field, failure.Message);
        }
    }

    // `Lines[2].Quantity` is Quantity on the row at that index, as the model holds it now.
    private static FieldIdentifier Under(EditContext context, FieldFailure failure) =>
        failure.Fields is [var path, ..] && ModelGraphWalker.Resolve(context.Model, path) is var (owner, property)
            ? new FieldIdentifier(owner, property)
            : new FieldIdentifier(context.Model, string.Empty);
}
