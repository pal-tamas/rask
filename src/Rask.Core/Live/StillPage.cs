using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Rask.Core.Routing;

namespace Rask.Core.Live;

/// <summary>
///     Whether a prerendered page is finished as it is written: nothing in it hears a press, reads data, runs code of its own or knows who is looking, so starting
///     the app would draw the same page again. Such a page never starts it.
/// </summary>
/// <remarks>
///     Said the other way round, and on the side of starting: any one reason keeps the page live, a component or a service this does not know is a reason, and a page
///     wrongly started costs a download where one wrongly left still would be broken.
/// </remarks>
[UnconditionalSuppressMessage("Trimming", "IL2070", Justification = AtThePublish)]
[UnconditionalSuppressMessage("Trimming", "IL2075", Justification = AtThePublish)]
internal static class StillPage
{
    private const string AtThePublish = "Asked by the publish that draws the pages, an untrimmed build of the app; the browser's build only reads the answer.";

#pragma warning disable S3011 // read, never called or set: whether a component wrote a moment of its own
    private const BindingFlags Own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
#pragma warning restore S3011

    private static readonly string[] Moments = ["OnMount", "OnUpdated", "OnFirstRender", "OnRendered", "OnUnmount"];

    private static readonly ConcurrentDictionary<Type, string?> Reasons = new();

    /// <summary>Why the page has to start the app, in words for the build's output; null when it does not.</summary>
    /// <param name="html">The page as it is written.</param>
    /// <param name="components">Every component that drew it.</param>
    /// <param name="waves">How many times it was drawn again for work it had begun.</param>
    internal static string? WhyLive(string html, IEnumerable<Component> components, int waves)
    {
        if (html.Contains(" data-rask-on-", StringComparison.Ordinal))
        {
            return "it answers what a reader does";
        }

        foreach (var component in components)
        {
            if (component.HasQueriesInternal)
            {
                return $"{Name(component.GetType())} reads data";
            }

            if (Reasons.GetOrAdd(component.GetType(), WhyLive) is { } reason)
            {
                return reason;
            }
        }

        return waves > 0 ? "it waits for work of its own" : null;
    }

    private static string? WhyLive(Type type)
    {
        if (type.GetCustomAttribute<DrawnOnceAttribute>() is not null)
        {
            return null;
        }

        if (LiveEvents.Any && LiveEvents.Of(type) is not null)
        {
            return $"{Name(type)} hears events";
        }

        if (Array.Find(Moments, moment => IsWritten(type, moment)) is { } written)
        {
            return $"{Name(type)} has an {written}";
        }

        if (typeof(IDisposable).IsAssignableFrom(type) || typeof(IAsyncDisposable).IsAssignableFrom(type))
        {
            return $"{Name(type)} has something to let go of";
        }

        if (Fields(type).Any(IsRunning))
        {
            return $"{Name(type)} has a timer";
        }

        // Filled from the address as the router binds the page, which nobody sees: at the publish there is no query yet.
        return type.GetProperties(Own).FirstOrDefault(static property => property.IsDefined(typeof(QueryParamAttribute))) is { } asked
            ? $"{Name(type)} reads {asked.Name} from the address's query"
            : null;
    }

    private static bool IsWritten(Type type, string moment)
    {
        for (var at = type; at is not null && at != typeof(Component); at = at.BaseType)
        {
            if (at.GetMethod(moment, Own | BindingFlags.DeclaredOnly, Type.EmptyTypes) is not null)
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<FieldInfo> Fields(Type type)
    {
        for (var at = type; at is not null && at != typeof(Component); at = at.BaseType)
        {
            foreach (var field in at.GetFields(Own | BindingFlags.DeclaredOnly))
            {
                yield return field;
            }
        }
    }

    private static bool IsRunning(FieldInfo field) =>
        field.FieldType == typeof(Timer) || field.FieldType == typeof(PeriodicTimer) || field.FieldType == typeof(CancellationTokenSource)
        || field.FieldType == typeof(System.Timers.Timer) || typeof(ITimer).IsAssignableFrom(field.FieldType) || typeof(Task).IsAssignableFrom(field.FieldType);

    private static string Name(Type type) => type.Name.Split('`')[0];
}
