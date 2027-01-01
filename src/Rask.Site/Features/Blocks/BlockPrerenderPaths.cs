using Rask.Core.Live;
using Rask.Site.Kit;

namespace Rask.Site.Pages;

/// <summary>Every kind of block and every block has its page written.</summary>
public sealed class BlockPrerenderPaths : IPrerenderPaths
{
    /// <inheritdoc />
    public IEnumerable<string> Paths() => [.. BlocksView.Kinds.Select(static kind => "/blocks/" + kind), .. KitBlocks.All.Select(static block => "/blocks/view/" + block.Name)];
}
