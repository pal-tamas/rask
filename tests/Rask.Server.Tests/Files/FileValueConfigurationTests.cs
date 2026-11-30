using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Rask.Server.Files;
using Rask.Values;

namespace Rask.Server.Tests.Files;

/// <summary><c>Rask:Uploads:&lt;Name&gt;:MaxSize</c> and <c>:Types</c> over a file value object's declared rules, read once at start.</summary>
public sealed class FileValueConfigurationTests
{
    private static readonly FileRules Declared = FileRules.Declared(10, [".pdf"], null);

    [Fact]
    public void A_value_objects_section_overrides_its_size_and_its_types()
    {
        using var services = Configured(new()
        {
            ["Rask:Uploads:MaxFileSize"] = "1000",
            ["Rask:Uploads:InvoiceScan:MaxSize"] = "2048",
            ["Rask:Uploads:InvoiceScan:Types:0"] = "PNG",
            ["Rask:Uploads:InvoiceScan:Types:1"] = ".jpg",
            ["Rask:Uploads:VehicleDocument:Types"] = "pdf, .JPG",
        });

        try
        {
            FileValueConfiguration.Bind(services);

            var invoice = UploadLimits.Over("InvoiceScan", Declared);
            var vehicle = UploadLimits.Over("vehicledocument", Declared);
            var other = UploadLimits.Over("Other", Declared);

            Assert.Equal(2048, invoice.MaxSize);
            Assert.Equal([".png", ".jpg"], invoice.Types);
            Assert.Equal(10, vehicle.MaxSize);
            Assert.Equal([".pdf", ".jpg"], vehicle.Types);
            Assert.Same(Declared, other);
        }
        finally
        {
            UploadLimits.Set([]);
        }
    }

    [Fact]
    public void A_size_that_is_no_number_of_bytes_stops_the_start_and_names_the_key()
    {
        using var services = Configured(new() { ["Rask:Uploads:InvoiceScan:MaxSize"] = "10MB" });

        var refused = Assert.Throws<InvalidOperationException>(() => FileValueConfiguration.Bind(services));

        Assert.Contains("Rask:Uploads:InvoiceScan:MaxSize", refused.Message, StringComparison.Ordinal);
    }

    private static ServiceProvider Configured(Dictionary<string, string?> values) =>
        new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(values).Build())
            .BuildServiceProvider();
}
