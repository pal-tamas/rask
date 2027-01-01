using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Rask.Web.Types;

namespace Rask.Web.Tests;

/// <summary>
///     The JSON context each web type has of its own, so that an app downloads the metadata of the types it uses. Every one knows all that its type holds, and no
///     call names one that lacks it: each was in one context with all the others before.
/// </summary>
public sealed class WebWiresTests
{
    private static readonly Assembly Web = typeof(MediaStreamConstraints).Assembly;
    private static readonly Type Wired = Web.GetType("Rask.Web.IWired", throwOnError: true)!;

    public static TheoryData<string> Records() => new(Web.GetTypes().Where(static type => type.IsClass && !type.IsAbstract && Wired.IsAssignableFrom(type)).Select(static type => type.FullName!));

    [Theory]
    [MemberData(nameof(Records))]
    public void A_records_own_context_knows_it_and_everything_in_it(string record)
    {
        var type = Web.GetType(record, throwOnError: true)!;
        var wire = (JsonSerializerContext)Wired.GetProperty("Wire")!.GetValue(RuntimeHelpers.GetUninitializedObject(type))!;

        Assert.Equal($"Rask.Web.Wire.{type.Name}Json", wire.GetType().FullName);
        Knows(wire, type, []);
    }

    // A call that takes a record with no context of its own would throw in the app that makes it.
    [Fact]
    public void Every_record_a_call_takes_has_one()
    {
        var taken = Web.GetExportedTypes()
            .SelectMany(static type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Where(static method => !method.IsSpecialName && method.ReturnType.Name.StartsWith("ValueTask", StringComparison.Ordinal) || method.ReturnType.Namespace == "Rask.Web.Types")
            .SelectMany(static method => method.GetParameters()).Select(static parameter => parameter.ParameterType)
            .Where(static type => type.Assembly == Web && type.GetMethod("<Clone>$") is not null && !type.IsGenericType)
            .Distinct().ToList();

        Assert.NotEmpty(taken);
        Assert.DoesNotContain(taken, static type => !Wired.IsAssignableFrom(type));
    }

    [Fact]
    public async Task A_record_handed_over_where_its_base_is_asked_for_crosses_whole()
    {
        var browser = new FakeBrowser().Answers("\"available\"");

        using (browser.Enter())
        {
            await Summarizer.Availability(new SummarizerCreateOptions { SharedContext = "tea" });
        }

        Assert.Contains("\"sharedContext\":\"tea\"", browser.Steps(0), StringComparison.Ordinal);
    }

    private static void Knows(JsonSerializerContext wire, Type type, HashSet<Type> seen)
    {
        if (!seen.Add(type))
        {
            return;
        }

        var info = wire.GetTypeInfo(type);
        Assert.True(info is not null, $"{wire.GetType().Name} does not know {type}");
        foreach (var property in info.Kind == JsonTypeInfoKind.Object ? info.Properties : [])
        {
            // What a converter of ours reads and writes, it asks the context for.
            var converted = property.CustomConverter?.GetType() is { IsGenericType: true } converter ? converter.GetGenericArguments() : [];
            foreach (var inner in converted.Append(property.PropertyType))
            {
                Knows(wire, inner, seen);
            }
        }

        if (info.ElementType is { } item)
        {
            Knows(wire, item, seen);
        }
    }
}
