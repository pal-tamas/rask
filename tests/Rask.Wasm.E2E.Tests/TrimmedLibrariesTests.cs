using System.Text;
using Rask.Wasm.E2E.Tests.Infrastructure;

namespace Rask.Wasm.E2E.Tests;

/// <summary>What a trimmed publish leaves out: libraries the app calls nothing of, which one reference inside Rask or SQLite once kept.</summary>
public sealed class TrimmedLibrariesTests
{
    // The fixture stores its rows in SQLite and names GetSchemaTable nowhere, which alone kept DataSet, and DataSet the XML library (SchemaTableUseTask).
    [Fact]
    public void An_app_with_SQLite_does_not_carry_DataSet()
    {
        var published = Published();

        Assert.Contains(published, static file => file.Name.StartsWith("Microsoft.Data.Sqlite.", StringComparison.Ordinal));
        var data = Assert.Single(published, static file => file.Name.StartsWith("System.Data.Common.", StringComparison.Ordinal));
        Assert.False(Holds(File.ReadAllBytes(data.FullName), "XmlDataLoader"), $"{data.Name} is {data.Length} bytes");
    }

    // ProbePage asks how much the browser will store: that answer's metadata comes along, and not that of every other web type, which was 885 KB. Compressed it is
    // 20,742 bytes on 2027-01-01; the ceiling leaves room for the chain itself to grow, not for a second web type's metadata by accident.
    [Fact]
    public void An_app_that_makes_one_web_call_carries_the_wire_format_of_that_one()
    {
        var web = Assert.Single(Published(), static file => file.Name.StartsWith("Rask.Web.", StringComparison.Ordinal)).FullName;
        var carried = File.ReadAllBytes(web);
        var downloaded = new FileInfo(web + ".gz").Length;

        Assert.True(Holds(carried, "StorageEstimateJson"));
        Assert.False(Holds(carried, "MediaStreamConstraintsJson"));
        Assert.True(downloaded <= 24_000, $"{downloaded} bytes");
    }

    // What a visitor's browser downloads of it, compressed: 7,481,576 bytes on 2027-01-02, as the gate publishes it, with the runtime linked anew. The
    // ceiling is that and two percent, as the scripts' is (client-bundle-size.csv): a change that goes past it says why.
    [Fact]
    public void Its_assemblies_are_downloaded_in_the_size_they_were_cut_to()
    {
        var bytes = Published().Sum(static file => new FileInfo(file.FullName + ".gz").Length);

        Assert.True(bytes <= 7_631_000, $"{bytes} bytes");
    }

    // An app of one page with a number and a button: what every browser app downloads, and nothing of what it does not use. Compressed it is 2,705,806 bytes on
    // 2027-01-02, the runtime among them, and was about 180 KB more when each app carried all countries, currencies, cultures and big numbers, and the JSON of every
    // browser type. The ceiling is that and two percent.
    [Fact]
    public void An_app_of_one_page_downloads_what_it_uses()
    {
        var published = Published("Rask.Wasm.Fixture.OnePage");
        var core = File.ReadAllBytes(Assert.Single(published, static file => file.Name.StartsWith("Rask.Core.", StringComparison.Ordinal)).FullName);
        var bytes = published.Sum(static file => new FileInfo(file.FullName + ".gz").Length);

        Assert.DoesNotContain(published, static file => file.Name.StartsWith("System.Runtime.Numerics.", StringComparison.Ordinal));
        Assert.False(Holds(core, "DOMRectJson"));
        Assert.False(Holds(core, "get_HUF"));
        Assert.True(bytes <= 2_760_000, $"{bytes} bytes");
    }

    // The files the runtime is told to load: an older publish's stay in the folder beside them.
    private static List<FileInfo> Published(string app = "Rask.Wasm.Fixture.Wasm")
    {
        var files = new DirectoryInfo(Path.Combine(SignInHost.PublishOf(app), "_framework")).GetFiles();
        var loader = files.Where(static file => file.Name.StartsWith("dotnet.", StringComparison.Ordinal) && file.Name.EndsWith(".js", StringComparison.Ordinal)
                && !file.Name.Contains(".native.", StringComparison.Ordinal) && !file.Name.Contains(".runtime.", StringComparison.Ordinal))
            .MaxBy(static file => file.LastWriteTimeUtc)!;
        var told = File.ReadAllText(loader.FullName);
        return [.. files.Where(file => file.Extension == ".wasm" && told.Contains(file.Name, StringComparison.Ordinal))];
    }

    // A type's name in the metadata is UTF-8.
    private static bool Holds(byte[] assembly, string name) => assembly.AsSpan().IndexOf(Encoding.UTF8.GetBytes(name)) >= 0;
}
