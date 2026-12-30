using Rask.Core.Live;
using Rask.Site.Kit;

namespace Rask.Site.Features.Components;

/// <summary>Tells the prerender pass every page of the kit: its route takes a name, which the pass can't guess.</summary>
public sealed class KitPrerenderPaths : IPrerenderPaths
{
    public IEnumerable<string> Paths() => KitPages.All.Select(page => (string)Routes.KitComponentPage(page.Address));
}
