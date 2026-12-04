using System.Reflection;

namespace Rask.Wire;

// What the four refusal bases share: a sentence said from failures, each different message once and in order. (A base's
// Failures asks its Sentence only when it names none, so a case that says its Sentence from its Failures never loops.)
internal static class RefusalSentences
{
    internal static string Said(IEnumerable<FieldFailure> failures, string otherwise)
    {
        var said = string.Join(' ', failures.Select(static failure => failure.Message).Distinct(StringComparer.Ordinal));
        return said.Length > 0 ? said : otherwise;
    }

    /// <summary>
    ///     The sentence of the refusal <paramref name="thrown" /> is, or wraps — a Conflict, NotFound,
    ///     UnprocessableContent or Forbidden — or null for any other failure.
    /// </summary>
    internal static string? Of(Exception thrown)
    {
        for (var at = thrown; at is not null; at = at is AggregateException or TargetInvocationException ? at.InnerException : null)
        {
            switch (at)
            {
                case Conflict conflict: return conflict.Sentence;
                case NotFound missing: return missing.Sentence;
                case UnprocessableContent refused: return refused.Sentence;
                case Forbidden forbidden: return forbidden.Sentence;
            }
        }

        return null;
    }
}
