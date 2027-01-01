using Rask.Site.Tests.Infrastructure;
namespace Rask.Site.Tests.Layout;
public sealed class TmpLookTests
{
    [Fact]
    public async Task Writes_the_pages_it_looks_at()
    {
        foreach (var path in new[] { "/docs", "/docs/forms", "/docs/diagnostics", "/docs/components/dialog", "/docs/components/button", "/docs/nothing-here/deeper" })
        {
            var html = await SiteDocument.At(path);
            var file = "/tmp/pages" + path.TrimEnd('/') + "/index.html";
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, html);
        }
        File.WriteAllText("/tmp/pages/search.json", SiteMenus.SearchIndex());
    }
}
