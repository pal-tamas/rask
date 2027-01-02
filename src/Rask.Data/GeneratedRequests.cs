using System.ComponentModel;
using Rask.Core.Forms;

namespace Rask.Data;

/// <summary>
///     What generated code tells Rask of an entry's request as it reads one off the store —
///     <c>await Company.UpdateRequest.Of(id)</c> — so the entry it is handed to can tell what changed since. Written by
///     generated code only, not an API to write against.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class GeneratedRequests
{
    /// <summary>Remembers what <paramref name="request" /> was read as, before anybody has written to it.</summary>
    /// <typeparam name="TRequest">The request.</typeparam>
    /// <param name="key">The id of the aggregate it was read off.</param>
    /// <param name="request">The request, filled from the aggregate at its version.</param>
    /// <returns>The same request.</returns>
    public static TRequest Read<TRequest>(object key, TRequest request)
        where TRequest : class, IStoredFields
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(request);
        RequestReading.Remember(request, new RequestReading(key, request.Version, StoredFields.Of(request)!, Committed: true));
        return request;
    }
}
