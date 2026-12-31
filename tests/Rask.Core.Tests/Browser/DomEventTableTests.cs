using System.Text.Json;
using Rask.Core.Tests.Dom;

namespace Rask.Core.Tests.Browser;

/// <summary>
///     The event table every page downloads says each fact once. Put together in the browser it is MDN's data again, and what the C#
///     event types read: a field missing there would be a property that is always empty.
/// </summary>
public sealed class DomEventTableTests
{
    private static JsonElement Table => ScriptFixture.Run("DomEventTableFixture");

    [Fact]
    public void Every_event_has_mdns_interface_and_bubbles_as_mdn_says()
    {
        // The typed controls' own (DomEventEmitter.OwnedEvents).
        string[] owned = ["input", "change", "submit", "formdata"];
        var mdn = MdnSnapshot.Root.GetProperty("events").EnumerateArray().Where(e => !owned.Contains(e.GetProperty("type").GetString()))
            .Select(e => $"{e.GetProperty("type").GetString()} {e.GetProperty("interface").GetString()} {e.TryGetProperty("bubbles", out var bubbles) && bubbles.GetBoolean()}");

        var table = Table.GetProperty("events").EnumerateArray().Select(row => $"{row[0].GetString()} {row[1].GetString()} {row[2].GetBoolean()}");

        Assert.Equal(mdn.Order(StringComparer.Ordinal), table.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_events_rask_prevents_and_the_ones_that_bring_their_target_are_marked()
    {
        var rows = Table.GetProperty("events").EnumerateArray().ToDictionary(row => row[0].GetString()!, StringComparer.Ordinal);

        Assert.Equal(["contextmenu", "dragover", "drop"], rows.Where(row => row.Value[3].GetBoolean()).Select(row => row.Key).Order(StringComparer.Ordinal));
        Assert.Equal(["scroll", "scrollend"], rows.Where(row => row.Value[4].GetInt32() == 1).Select(row => row.Key).Order(StringComparer.Ordinal));
        Assert.Equal((2, 2, 0), (rows["timeupdate"][4].GetInt32(), rows["play"][4].GetInt32(), rows["click"][4].GetInt32()));
    }

    [Fact]
    public void Each_interface_sends_the_fields_its_csharp_type_reads_its_parents_first()
    {
        var fields = Table.GetProperty("fields");

        foreach (var it in fields.EnumerateObject())
        {
            var type = typeof(MouseEvent).Assembly.GetType("Rask.Core." + it.Name, throwOnError: true)!;
            var read = type.GetProperties().Select(property => property.Name).Where(static name => name != "Target");
            var sent = it.Value.EnumerateArray().Select(static field => field.ValueKind == JsonValueKind.String ? field.GetString()! : field[0].GetString()!).ToList();

            Assert.Equal(read.Order(StringComparer.OrdinalIgnoreCase), sent.Order(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
        }

        Assert.Equal(["type", "detail", "clientX", "pointerId"], fields.GetProperty("PointerEvent").EnumerateArray().Select(static field => field.GetString()!).Where(static name => name is "type" or "detail" or "clientX" or "pointerId"));
        Assert.Equal(0, Table.GetProperty("unknown").GetArrayLength());
        Assert.True(Table.GetProperty("again").GetBoolean());
    }
}
