namespace Rask.Core;

/// <summary>
///     A piece of the work a host does the first time something is used, done at start instead: the server's warm-up
///     runs every one registered before the host listens, so its health check answers once it has been done.
/// </summary>
/// <remarks>
///     A step must not need a database with data, nor one with a schema: an E2E host makes its schema after it answers.
///     It reads only when the schema is there, and writes nothing. A step that fails is reported, and the start goes on.
/// </remarks>
internal interface IWarmUp
{
    /// <summary>What the step warms, as the log names it.</summary>
    string Name { get; }

    /// <summary>Does the first-use work.</summary>
    Task WarmUp(CancellationToken cancellationToken);
}
