using Rask.Web.Types;

namespace Rask.Web.Tests;

/// <summary>
/// A field MDN types as a string or a number (an animation's duration, a Bluetooth filter's services) is a string in C#:
/// text that reads as a number crosses as the number, and a number the browser answers with comes back as its text.
/// </summary>
public sealed class StringOrNumberTests
{
    [Fact]
    public async Task A_duration_written_as_a_number_crosses_as_one_and_a_number_answered_comes_back_as_its_text()
    {
        var browser = new HostedBrowser { Answer = """{"duration":250}""" };

        EffectTiming timing;
        using (FakeBrowser.Enter(browser))
        {
            timing = await Window.StructuredClone<EffectTiming, EffectTiming>(new EffectTiming { Duration = "500" });
        }

        Assert.Contains("\"duration\":500", browser.Calls[0].ArgsJson, StringComparison.Ordinal);
        Assert.Equal("250", timing.Duration);
    }

    [Fact]
    public async Task A_duration_answered_as_a_name_comes_back_as_the_name()
    {
        var browser = new HostedBrowser { Answer = """{"duration":"auto"}""" };

        EffectTiming timing;
        using (FakeBrowser.Enter(browser))
        {
            timing = await Window.StructuredClone<EffectTiming, EffectTiming>(new EffectTiming { Duration = "auto" });
        }

        Assert.Contains("\"duration\":\"auto\"", browser.Calls[0].ArgsJson, StringComparison.Ordinal);
        Assert.Equal("auto", timing.Duration);
    }

    [Fact]
    public async Task A_list_of_services_reads_back_each_item_as_it_crossed()
    {
        var browser = new HostedBrowser { Answer = """{"services":["battery_service",6159]}""" };

        BluetoothLEScanFilterInit filter;
        using (FakeBrowser.Enter(browser))
        {
            filter = await Window.StructuredClone<BluetoothLEScanFilterInit, BluetoothLEScanFilterInit>(
                new BluetoothLEScanFilterInit { Services = ["battery_service", "6159"] });
        }

        Assert.Contains("\"services\":[\"battery_service\",6159]", browser.Calls[0].ArgsJson, StringComparison.Ordinal);
        Assert.Equal(["battery_service", "6159"], filter.Services!);
    }

    [Fact]
    public async Task An_empty_list_of_services_reads_back_empty()
    {
        var browser = new HostedBrowser { Answer = """{"services":[]}""" };

        BluetoothLEScanFilterInit filter;
        using (FakeBrowser.Enter(browser))
        {
            filter = await Window.StructuredClone<BluetoothLEScanFilterInit, BluetoothLEScanFilterInit>(
                new BluetoothLEScanFilterInit { Services = [] });
        }

        Assert.Contains("\"services\":[]", browser.Calls[0].ArgsJson, StringComparison.Ordinal);
        Assert.Empty(filter.Services!);
    }
}
