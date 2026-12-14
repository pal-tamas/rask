namespace Rask;

/// <summary>
///     One thing wrong with a payload: the field it is about, and what to say about it.
/// </summary>
/// <param name="Field">
///     The payload property the failure belongs to. Empty for a rule about the payload as a whole.
/// </param>
/// <param name="Message">The message, written for whoever sent the payload.</param>
internal readonly record struct RequestValidationError(string Field, string Message);
