using System.Text;
using Rask.Wasm.E2E.Tests.Infrastructure;

namespace Rask.Wasm.E2E.Tests;

/// <summary>What a trimmed publish leaves out: libraries the app calls nothing of, which one reference inside Rask or SQLite once kept.</summary>
public sealed class TrimmedLibrariesTests
{
    // The fixture stores its rows in SQLite, whose GetSchemaTable alone kept DataSet, and DataSet the XML library.
    [Fact]
    public void An_app_with_SQLite_does_not_carry_DataSet()
    {
        var published = Published();

        Assert.Contains(published, static file => file.Name.StartsWith("Microsoft.Data.Sqlite.", StringComparison.Ordinal));
        var data = Assert.Single(published, static file => file.Name.StartsWith("System.Data.Common.", StringComparison.Ordinal));
        Assert.False(Holds(File.ReadAllBytes(data.FullName), "XmlDataLoader"), $"{data.Name} is {data.Length} bytes");
    }

    // It remembers the reader's language in a cookie, and that write must not bring the wire format of every web type.
    [Fact]
    public void An_app_that_calls_no_web_API_does_not_carry_their_wire_format() =>
        Assert.DoesNotContain(Published(), static file =>
            file.Name.StartsWith("Rask.Web.", StringComparison.Ordinal) && Holds(File.ReadAllBytes(file.FullName), "RaskWebJsonContext"));

    // An app drawn with Rask.Ui: what the host would draw with the old kit stands in one method, and goes with it.
    [Fact]
    public void An_app_drawn_with_the_new_kit_does_not_carry_what_the_host_draws_with_the_old_one()
    {
        var host = Assert.Single(Published(), static file => file.Name.StartsWith("Rask.Wasm.", StringComparison.Ordinal) && !file.Name.Contains("Fixture", StringComparison.Ordinal));

        Assert.True(Holds(File.ReadAllBytes(host.FullName), "RaskDocument"));
        Assert.False(Holds(File.ReadAllBytes(host.FullName), "WithOldKit"));
    }

    // What a visitor's browser downloads of it, compressed: 7,463,682 bytes on 2026-12-31, after the three cuts above took 1.5 MB. The ceiling is that and two
    // percent, as the scripts' is (client-bundle-size.csv): a change that goes past it says why.
    [Fact]
    public void Its_assemblies_are_downloaded_in_the_size_they_were_cut_to()
    {
        var bytes = Published().Sum(static file => new FileInfo(file.FullName + ".gz").Length);

        Assert.True(bytes <= 7_612_000, $"{bytes} bytes");
    }

    // The files the runtime is told to load: an older publish's stay in the folder beside them.
    private static List<FileInfo> Published()
    {
        var files = new DirectoryInfo(Path.Combine(SignInHost.Published, "_framework")).GetFiles();
        var loader = files.Where(static file => file.Name.StartsWith("dotnet.", StringComparison.Ordinal) && file.Name.EndsWith(".js", StringComparison.Ordinal)
                && !file.Name.Contains(".native.", StringComparison.Ordinal) && !file.Name.Contains(".runtime.", StringComparison.Ordinal))
            .MaxBy(static file => file.LastWriteTimeUtc)!;
        var told = File.ReadAllText(loader.FullName);
        return [.. files.Where(file => file.Extension == ".wasm" && told.Contains(file.Name, StringComparison.Ordinal))];
    }

    // A type's name in the metadata is UTF-8.
    private static bool Holds(byte[] assembly, string name) => assembly.AsSpan().IndexOf(Encoding.UTF8.GetBytes(name)) >= 0;
}
