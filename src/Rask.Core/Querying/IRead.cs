using System.ComponentModel;

namespace Rask.Core;

/// <summary>
///     A read that has not run yet — a Rask.Data read face (<c>Driver.Where(…)</c>) — which a
///     <see cref="Component.Query{T}(System.Func{IRead{T}}, string, int)" /> runs, so the lambda needs no <c>await</c>.
/// </summary>
/// <typeparam name="T">What the read brings back.</typeparam>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IRead<T>
{
    /// <summary>Runs the read.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>What it read.</returns>
    Task<T> Run(CancellationToken cancellationToken);
}
