using Rask.Wire;

namespace Rask.Core;

/// <summary>The app's rules refused the command's last run (<see cref="CommandState" />).</summary>
/// <param name="Failures">What was refused, each under the fields it is about.</param>
/// <param name="Sentence">Why, written for the reader.</param>
public sealed record Refused(IReadOnlyList<FieldFailure> Failures, string Sentence);
