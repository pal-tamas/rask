using Rask.Values;
using Rask.Wire;

namespace Rask;

/// <summary>
///     A step's refusal with every problem it finds at once, as a <c>Saving()</c> tells them:
///     <c>UnprocessableContent.When(Problems(from, to));</c> over the step's own <c>IEnumerable&lt;Problem&gt;</c>.
/// </summary>
public static class ProblemsRefused
{
    extension(UnprocessableContent)
    {
        /// <summary>
        ///     Refuses with every problem given, together — each under the field it names, a <c>Problem.Whole("…")</c> above
        ///     the form — and lets the step go on when it is given none: <c>UnprocessableContent.When(Problems(from, to));</c>,
        ///     or <c>UnprocessableContent.When(first, second)</c> for problems already known.
        /// </summary>
        /// <param name="problems">What the step breaks; a <c>Problem.When(…)</c> counts only while its condition holds.</param>
        /// <exception cref="UnprocessableContent">When <paramref name="problems" /> holds any.</exception>
        /// <remarks>
        ///     A <c>throw new X()</c> of a refusal of the app's own stops at the first case; this tells them all, as an
        ///     aggregate's <c>Saving()</c> and a value object's <c>Rules()</c> do — the same <see cref="Problem" />, so a rule
        ///     reads the same wherever it is written.
        /// </remarks>
        public static void When(params IEnumerable<Problem> problems)
        {
            if (Failures(problems) is { } failures)
            {
                throw new FieldsRefused(failures);
            }
        }

        /// <summary>
        ///     The refusal of every problem given — <c>throw UnprocessableContent.Of(problems);</c> — for a step that has
        ///     already decided it refuses.
        /// </summary>
        /// <param name="problems">What the step breaks; at least one that holds.</param>
        /// <returns>The refusal, each problem under the field it names.</returns>
        /// <exception cref="ArgumentException"><paramref name="problems" /> holds none: there is nothing to refuse.</exception>
        public static UnprocessableContent Of(params IEnumerable<Problem> problems) =>
            Failures(problems) is { } failures
                ? new FieldsRefused(failures)
                : throw new ArgumentException("No problem holds, so there is nothing to refuse: use UnprocessableContent.When(problems).", nameof(problems));
    }

    // The failures of the problems that hold, or null for none.
    private static List<FieldFailure>? Failures(IEnumerable<Problem> problems)
    {
        ArgumentNullException.ThrowIfNull(problems);
        List<FieldFailure>? failures = null;
        foreach (var problem in problems)
        {
            if (problem.Holds())
            {
                string[] fields = problem.Field is { } field ? [field] : [];
                (failures ??= []).Add(new FieldFailure(problem.Message, fields));
            }
        }

        return failures;
    }
}
