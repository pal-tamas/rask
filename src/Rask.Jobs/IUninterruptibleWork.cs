using System.ComponentModel;

namespace Rask.Background;

/// <summary>
///     The uninterruptible work running now (<c>Jobs.Enqueue(job).Uninterruptible()</c>), on any host: what
///     <c>dotnet App.dll rask jobs busy</c> answers, and what <c>rask deploy</c> waits out before it stops the running version.
/// </summary>
/// <remarks>Public for Rask.Server's command alone; an app asks <c>dotnet App.dll rask jobs busy</c>.</remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IUninterruptibleWork
{
    /// <summary>Every uninterruptible job claimed and not yet ended, the earliest started first.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    Task<IReadOnlyList<UninterruptibleRun>> Running(CancellationToken cancellationToken);
}
