using System.Reflection;
using Rask.Site.Features;
using Rask.Site.Tests.Infrastructure;

#pragma warning disable RASK014 // test renders the demo component directly as a root

namespace Rask.Site.Tests.Pages;

// The keyed-lists reorder demo (folded into the Composition guide from its former standalone page). It
// keys rows by a stable id so a reorder preserves the survivors' DOM state; the keys-off branch shows
// positional reconciliation instead.
public sealed class KeyedListsPageTests
{
    [Fact]
    public void The_demo_renders_seeded_rows_keyed_by_default()
    {
        var html = Rendered.Render(new KeyedListsReorderDemo(), TestServices.Default()).Html;

        Assert.Contains("Apple", html);
        Assert.Contains("Elderberry", html);
        Assert.Contains("kl-list", html);
        // Keyed by default — each row carries its stable identity.
        Assert.Contains("data-rask-key=\"1\"", html);
    }

    [Fact]
    public void With_keys_on_by_default_each_row_emits_a_data_rask_key()
    {
        var html = RenderRows(true);

        Assert.Contains("data-rask-key=\"1\"", html);
        Assert.Contains("data-rask-key=\"5\"", html);
        Assert.Contains("Apple", html);
    }

    [Fact]
    public void With_keys_off_rows_omit_data_rask_key_but_still_render()
    {
        var html = RenderRows(false);

        Assert.DoesNotContain("data-rask-key", html);
        Assert.Contains("Apple", html);
    }

    // Render just the list rows (which have no DI dependencies) by invoking the demo's private
    // BuildRows() — rendering the whole demo through CodeSample would require a live render context.
    private static string RenderRows(bool useKeys)
    {
        var demo = new KeyedListsReorderDemo();
        typeof(KeyedListsReorderDemo)
            .GetField("_useKeys", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(demo, useKeys);

        var rows = (List<Component>)typeof(KeyedListsReorderDemo)
            .GetMethod("BuildRows", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(demo, null)!;

        return string.Concat(rows.Select(r => r.ToHtml()));
    }
}
