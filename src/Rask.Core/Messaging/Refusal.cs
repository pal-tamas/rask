using System.Reflection;
using Rask.Values;
using Rask.Wire;

namespace Rask.Core.Messaging;

// The app's own code saying no, in sentences written for the person at the screen: the field failures a
// store or a rule throws. A form places what it can under its
// fields and in its own messages; what is left, and all of it from a handler outside a form, is one toast.
internal static class Refusal
{
    /// <summary>The failures <paramref name="thrown" /> refuses with, looking through the wrappers a call adds.</summary>
    // Null for anything else, and for an exception that names no failure: it has told the reader nothing.
    internal static IReadOnlyList<FieldFailure>? Find(Exception thrown) => thrown switch
    {
        IFieldFailures { Failures: { Count: > 0 } failures } => failures,

        // A body a value object refused as it was read, inside what the host wraps a body it could not take in.
        { InnerException: RefusedJsonValueException refused } => refused.Failures,

        AggregateException many => many.Flatten().InnerExceptions.Select(Find).FirstOrDefault(found => found is not null),
        TargetInvocationException { InnerException: { } inner } => Find(inner),
        _ => null,
    };

    /// <summary>The <typeparamref name="T" /> refusal <paramref name="thrown" /> is, looking through the wrappers a call adds.</summary>
    internal static T? Of<T>(Exception thrown)
        where T : Exception => thrown switch
        {
            T refusal => refusal,
            AggregateException many => many.Flatten().InnerExceptions.Select(Of<T>).FirstOrDefault(found => found is not null),
            TargetInvocationException { InnerException: { } inner } => Of<T>(inner),
            _ => null,
        };

    /// <summary>Says <paramref name="failures" /> in one error toast, and whether a session drawing toasts took it.</summary>
    // One toast, each different sentence once and in order: the kit shows a single toast at a time, so a
    // toast per failure would leave only the last one to be read.
    internal static bool Say(IEnumerable<FieldFailure> failures) => Toast.TryError(Sentence(failures));

    /// <summary>What <paramref name="failures" /> say, as one line: each different sentence once and in order.</summary>
    internal static string Sentence(IEnumerable<FieldFailure> failures) =>
        string.Join(' ', failures.Select(failure => failure.Message).Distinct(StringComparer.Ordinal));

    /// <summary>
    ///     What a reader is told of <paramref name="thrown" /> where something could not be drawn: a refusal's own sentence, and of
    ///     anything else that it was recorded, with the reference its log line carries — never an exception's message.
    /// </summary>
    internal static string Told(Exception thrown, string reached) =>
        RefusalSentences.Of(thrown)
        ?? (Find(thrown) is { } failures ? Sentence(failures) : Diagnostics.ErrorReference.Sentence(thrown, reached));

    /// <summary>What each failure came from, for the log: the rule or index it names, else its fields.</summary>
    internal static string Sources(IEnumerable<FieldFailure> failures) =>
        string.Join(", ", failures.Select(failure => failure.Source ?? string.Join('+', failure.Fields ?? [])));
}
