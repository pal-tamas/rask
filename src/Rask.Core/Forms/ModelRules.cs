using Rask.Cqrs;
using Rask.Values;
using Rask.Wire;

namespace Rask.Core.Forms;

// What a model's own IRules.Rules() says, in the shapes its askers take: a form (RulesFieldValidator), a dispatched
// command (RulesRequestValidator), the browser's check before an [OffThread] hop and an endpoint's (RaskApiValidation).
// One pass, so a rule is asked the same way wherever the model travels. A problem with a condition (Problem.When) counts
// only while it holds, as an aggregate's does.
internal static class ModelRules
{
    /// <summary>Every problem <paramref name="model" />'s rules find, each under the member it names; none for a model with no rules.</summary>
    internal static async ValueTask<IReadOnlyList<FieldFailure>> Of(object? model, CancellationToken cancellationToken)
    {
        if (model is not IRules rules)
        {
            return [];
        }

        List<FieldFailure>? found = null;
        await foreach (var problem in rules.Rules().WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (problem.Holds())
            {
                (found ??= []).Add(new FieldFailure(problem.Message, problem.Field is { } field ? [field] : [], Source: nameof(IRules.Rules)));
            }
        }

        return found ?? [];
    }

    /// <summary>The same, as a request's errors: the member's path, or the empty key for the request as a whole.</summary>
    internal static async ValueTask<IReadOnlyList<RequestValidationError>> ErrorsOf(object? model, CancellationToken cancellationToken)
    {
        var failures = await Of(model, cancellationToken).ConfigureAwait(false);
        return failures.Count == 0
            ? []
            : [.. failures.Select(static failure => new RequestValidationError(failure.Fields is [var field, ..] ? field : string.Empty, failure.Message))];
    }
}
