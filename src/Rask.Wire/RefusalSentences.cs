using System.Reflection;

namespace Rask.Wire;

// What the four refusal bases share: the failures a refusal names, else one about the whole request carrying its
// sentence; and a sentence said from failures, each different message once and in order.
internal static class RefusalSentences
{
    internal static IReadOnlyList<FieldFailure> Failures(IReadOnlyList<FieldFailure>? named, string sentence) =>
        named is { Count: > 0 } failures ? failures : [new FieldFailure(sentence, [])];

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
