using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Caching;

#pragma warning disable RASK014 // the test owns the page it renders; there is no parent to build it

namespace Rask.Core.Tests.Components;

/// <summary>A cached fragment in a keyed row shows what is stored under the key it has now, whichever instance the row keeps.</summary>
public sealed partial class CachedInRowsTests
{
    [Fact]
    public void What_a_row_varies_by_now_decides_what_it_shows()
    {
        var services = new ServiceCollection().AddSingleton<IFragmentStore>(new MemoryFragmentStore(new CachedOptions(), TimeProvider.System)).BuildServiceProvider();
        var page = Rendered.Render(new Shelf { Rows = [("a", 1)] }, services);
        Assert.Equal("a1", page.TextOf("li"));
        // A later visit, whose fragment comes out of the store.
        page = Rendered.Render(new Shelf { Rows = [("a", 1)] }, services);
        Assert.Equal("a1", page.TextOf("li"));

        foreach (var rows in new (string, int)[][] { [("a", 2)], [("b", 1), ("a", 3)], [("a", 3), ("b", 2)], [("a", 1)] })
        {
            page.Instance.Change(() => page.Instance.Rows = rows);
            page.Render();
            Assert.Equal(rows.Select(static row => row.Item1 + row.Item2), page.FindAll("li").Select(static li => li.TextContent));
        }
    }

    public sealed partial class Shelf : Component
    {
        public (string Name, int Version)[] Rows { get; set; } = [];

        public void Change(Action change) => change();

        protected override bool BypassRenderCache => true;

        protected override Component? Render() =>
            Ul[Rows.Select(row => (Component)Li.Key(row.Name)[Cached.Name("shelf").VaryBy(row.Name + row.Version)[Span[row.Name + row.Version]]])];
    }
}
