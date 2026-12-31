using System.Collections.Concurrent;
using System.Reflection;
using Rask.Core.Forms;

namespace Rask.Core;

// Which handlers a page handed to its controls, which of them ran, and which endpoints were asked: what Rask.Testing's
// Pressed.Never reads at the end of a test run. Kept only in a test process, where Rask.Testing opens it as the test
// assembly loads; an app has none, and every place that tells it something costs one read of a static field.
internal sealed class HandlerRecord
{
    private readonly ConcurrentDictionary<MethodInfo, byte> _given = new();
    private readonly ConcurrentDictionary<MethodInfo, byte> _ran = new();
    private readonly ConcurrentDictionary<string, byte> _asked = new(StringComparer.Ordinal);

    /// <summary>The run's record, or <c>null</c> in every app.</summary>
    internal static HandlerRecord? Active { get; private set; }

    /// <summary>The endpoints an app maps, as <c>GET /favicon.ico</c>, with the method that answers each: Rask.Server's to say.</summary>
    internal Func<IServiceProvider, IEnumerable<(string Address, MethodInfo Handler)>>? Mapped { get; set; }

    /// <summary>What was handed to a control, as the call site wrote it.</summary>
    internal ICollection<MethodInfo> Drawn => _given.Keys;

    internal bool HasRun(MethodInfo handler) => _ran.ContainsKey(handler);

    /// <summary>Starts the record of this process, once: whether this call did.</summary>
    internal static bool Open()
    {
        if (Active is not null)
        {
            return false;
        }

        Active = new HandlerRecord();
        return true;
    }

    /// <summary>A handler enters a callback, or the step of a component.</summary>
    internal static void Given(Delegate handler)
    {
        if (Active is { } record)
        {
            record._given.TryAdd(DelegateOwner.Written(handler).Method, 0);
        }
    }

    /// <summary>A handler is about to run: pressed, or called by the component it was handed to.</summary>
    internal static void Ran(Delegate? handler)
    {
        // A disabled control's is refused as it is pressed, and nothing of the page's runs.
        if (Active is { } record && handler is { Target: not DisabledHandler })
        {
            record._ran.TryAdd(DelegateOwner.Written(handler).Method, 0);
        }
    }

    /// <summary>A static method a component is handed as it is, with nothing around it to say when it runs: never listed.</summary>
    internal static T Untold<T>(T handler) where T : Delegate
    {
        Ran(handler);
        return handler;
    }

    /// <summary>An endpoint answers a request.</summary>
    internal void Asked(string address) => _asked.TryAdd(address, 0);

    /// <summary>Whether a test asked this endpoint for anything.</summary>
    internal bool WasAsked(string address) => _asked.ContainsKey(address);
}
