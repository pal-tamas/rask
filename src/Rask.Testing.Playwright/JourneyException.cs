namespace Rask.Testing;

/// <summary>
///     A journey's step failed: <see cref="Exception.Message" /> names the step, what the pages met in it and the folder
///     its trace, screenshots, HTML and console were kept in; <see cref="Exception.InnerException" /> is what the step threw.
/// </summary>
public sealed class JourneyException : Exception
{
    /// <summary>A step that failed.</summary>
    public JourneyException()
    {
    }

    /// <summary>A step that failed for <paramref name="message" />.</summary>
    /// <param name="message">What was wrong.</param>
    public JourneyException(string message) : base(message)
    {
    }

    /// <summary>A step that failed for <paramref name="message" />, because of <paramref name="innerException" />.</summary>
    /// <param name="message">What was wrong.</param>
    /// <param name="innerException">What the step threw.</param>
    public JourneyException(string message, Exception innerException) : base(message, innerException)
    {
    }

    internal JourneyException(string message, string step, IReadOnlyCollection<string> problems) : base(message)
    {
        Step = step;
        Problems = problems;
    }

    internal JourneyException(string message, string step, IReadOnlyCollection<string> problems, Exception innerException)
        : base(message, innerException)
    {
        Step = step;
        Problems = problems;
    }

    /// <summary>The step that failed, as the journey named it.</summary>
    public string Step { get; } = "";

    /// <summary>The page errors and failed answers the pages met in the step, but the tolerated ones.</summary>
    public IReadOnlyCollection<string> Problems { get; } = [];
}
