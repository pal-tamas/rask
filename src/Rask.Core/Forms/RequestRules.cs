using System.ComponentModel;
using Rask.Wire;

namespace Rask.Core.Forms;

/// <summary>
///     What an entry's request is refused for by rules of its own, as the entry is called with it — the generated
///     overload asks this before it makes the request into the entry's arguments: the request's own
///     <c>IRules.Rules()</c>, the same rules its form asked as it was filled in. Its single values are its value objects',
///     which refused a bad one as they were made.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class RequestRules
{
    /// <summary>Every failure of the request's own rules, under the member it names (<c>Parts[1].Quantity</c> for a row's).</summary>
    /// <param name="request">The request the entry is called with.</param>
    /// <param name="cancellationToken">Cancels an asynchronous rule.</param>
    /// <returns>The failures; empty when its rules let it through.</returns>
    public static ValueTask<IReadOnlyList<FieldFailure>> Check(object request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ModelRules.Of(request, cancellationToken);
    }
}
