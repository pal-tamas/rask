using System.Runtime.CompilerServices;
using Rask.Values;

namespace Rask.Core.Forms;

// The version an entry last saved its aggregate at from the request it was handed, told by the entry to the form that holds
// the request (Rask.Data's GeneratedRequest): the form then knows its own save from somebody else's as its query reads it
// again. Beside the request and not in it, for as long as the request lives.
internal static class SavedRequests
{
    private static readonly ConditionalWeakTable<object, StrongBox<RowVersion>> Versions = new();

    internal static void Note(object request, RowVersion version) => Versions.AddOrUpdate(request, new StrongBox<RowVersion>(version));

    internal static RowVersion? VersionOf(object request) => Versions.TryGetValue(request, out var saved) ? saved.Value : null;
}
