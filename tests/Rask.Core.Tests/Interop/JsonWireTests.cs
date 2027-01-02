using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Rask.Core.Browser;
using Rask.Core.ScopedAssets;

namespace Rask.Core.Tests.Interop;

/// <summary>
///     The JSON context each browser value of Rask's has of its own, so that an app downloads the metadata of the values it uses. Every one knows all that its
///     value holds, and no call hands over or answers with one that names none: a trimmed app would fail at it.
/// </summary>
public sealed class JsonWireTests
{
    // What the browser host's runtime has (WasmJSRuntime), less the reflection a trimmed app cannot count on.
    private static JsonSerializerOptions Options() => new(JsonSerializerDefaults.Web)
    {
        TypeInfoResolver = JsonTypeInfoResolver.Combine(
            new JsonWireResolver(), BrowserJson.TextMapsJson.Default, ScopedScriptJsonContext.Default, RaskDomJsonContext.Default)
    };

    public static TheoryData<Type> Values() => new(typeof(Component).Assembly.GetTypes().Where(static type => type.IsDefined(typeof(JsonWireAttribute), inherit: false)));

    [Theory]
    [MemberData(nameof(Values))]
    public void A_value_and_everything_in_it_is_known(Type value) => Knows(Options(), value, []);

    [Theory]
    [MemberData(nameof(Values))]
    public void A_list_of_values_and_one_that_may_be_missing_are_known_where_a_call_has_them(Type value)
    {
        var asked = Crossing().Where(type => Item(type) == value).Distinct();

        Assert.All(asked, type => Knows(Options(), type, []));
    }

    // Every type a member of an element reference, or a browser service, takes or answers with.
    [Fact]
    public void Every_value_a_call_hands_over_or_answers_with_names_its_context()
    {
        var crossing = Crossing().Select(Item).Where(static type => type.Assembly == typeof(Component).Assembly)
            .Where(static type => type.IsEnum || type.GetMethod("<Clone>$") is not null).Where(static type => !Keeps(type)).Distinct().ToList();

        Assert.Contains(typeof(DOMRect), crossing);
        Assert.Contains(typeof(PublicKeyCredentialCreationOptions), crossing);
        Assert.Contains(typeof(RtcMessageWire), crossing);
        Assert.DoesNotContain(crossing, static type => !type.IsDefined(typeof(JsonWireAttribute), inherit: false));
    }

    // Two calls at once in a page: both contexts stay known.
    [Fact]
    public void Values_first_asked_for_at_once_are_all_kept()
    {
        for (var turn = 0; turn < 50; turn++)
        {
            var resolver = new JsonWireResolver();
            var options = Options();
            var values = Values().Select(static row => row.Data).ToList();

            Parallel.ForEach(values, value => Assert.NotNull(resolver.GetTypeInfo(value, options)));

            Assert.All(values, value => Assert.NotNull(resolver.GetTypeInfo(value, options)));
        }
    }

    // What a page keeps for itself: the handlers of a connection never cross.
    private static bool Keeps(Type type) => type.GetProperties().Any(static property => typeof(Delegate).IsAssignableFrom(property.PropertyType));

    private static IEnumerable<Type> Crossing()
    {
        const BindingFlags own = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var browser = typeof(Component).Assembly.GetTypes().Where(static type =>
            type == typeof(WebRtcInterop) || (type.IsInterface && string.Equals(type.Namespace, typeof(IWebRtc).Namespace, StringComparison.Ordinal)));
        var members = typeof(ElementRefMembers).GetMethods(own).Concat(browser.SelectMany(static type => type.GetMethods(own)))
            .Where(static method => !method.IsPrivate && !method.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false));
        return members.SelectMany(static method => method.GetParameters().Select(static parameter => parameter.ParameterType).Append(method.ReturnType)).Select(Answer);
    }

    // ValueTask<X> → X.
    private static Type Answer(Type type) =>
        type.IsGenericType && (type.GetGenericTypeDefinition() == typeof(ValueTask<>) || type.GetGenericTypeDefinition() == typeof(Task<>)) ? type.GetGenericArguments()[0] : type;

    private static Type Item(Type type) => (type.IsArray ? type.GetElementType() : Nullable.GetUnderlyingType(type)) is { } inner ? Item(inner) : type;

    private static void Knows(JsonSerializerOptions options, Type type, HashSet<Type> seen)
    {
        if (!seen.Add(type))
        {
            return;
        }

        var info = options.GetTypeInfo(type);
        foreach (var property in info.Kind == JsonTypeInfoKind.Object ? info.Properties : [])
        {
            Knows(options, property.PropertyType, seen);
        }

        if (info.ElementType is { } item)
        {
            Knows(options, item, seen);
        }
    }
}
