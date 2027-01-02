using Microsoft.Extensions.Configuration;
using Rask.Server.Files;

namespace Rask.Server.Tests.Files;

/// <summary>
///     <c>Rask:Uploads:&lt;Name&gt;:MaxSize</c> and <c>:Types</c>, read as the limits over each file value object's declared rules.
///     Read, not bound: every host this assembly maps binds the process-wide limits, so a test of the binding would race them.
/// </summary>
public sealed class FileValueConfigurationTests
{
    [Fact]
    public void A_value_objects_section_says_its_size_and_its_types()
    {
        var configuration = Configured(new()
        {
            ["Rask:Uploads:MaxFileSize"] = "1000",
            ["Rask:Uploads:InvoiceScan:MaxSize"] = "2048",
            ["Rask:Uploads:InvoiceScan:Types:0"] = "PNG",
            ["Rask:Uploads:InvoiceScan:Types:1"] = ".jpg",
            ["Rask:Uploads:VehicleDocument:Types"] = "pdf, .JPG",
        });

        var limits = FileValueConfiguration.Read(configuration).ToDictionary(static l => l.Key, static l => l.Value);

        Assert.Equal(["InvoiceScan", "VehicleDocument"], limits.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(2048, limits["InvoiceScan"].MaxSize);
        Assert.Equal([".png", ".jpg"], limits["InvoiceScan"].Types!);
        Assert.Null(limits["VehicleDocument"].MaxSize);
        Assert.Equal([".pdf", ".jpg"], limits["VehicleDocument"].Types!);
    }

    [Fact]
    public void A_size_that_is_no_number_of_bytes_stops_the_start_and_names_the_key()
    {
        var configuration = Configured(new() { ["Rask:Uploads:InvoiceScan:MaxSize"] = "10MB" });

        var refused = Assert.Throws<InvalidOperationException>(() => FileValueConfiguration.Read(configuration));

        Assert.Contains("Rask:Uploads:InvoiceScan:MaxSize", refused.Message, StringComparison.Ordinal);
    }

    private static IConfiguration Configured(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();
}
