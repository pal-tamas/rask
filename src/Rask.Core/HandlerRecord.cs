using System.Collections.Concurrent;
using System.Reflection;
using Rask.Core.Forms;

namespace Rask.Core;

// Which handlers a page handed to its controls, which of them ran, and which endpoints were asked: what Rask.Testing's
// Pressed.Never reads at the end of a test run. Kept only in a test process, where Rask.Testing opens it as the test
// assembly loads, and in an app a browser test starts, which writes it to the file it is told (Variable). Any other app
// has none, and every place that tells it something costs one read of a static field.
//
// A handler is known by the method behind it, spelled out (KeyOf): two processes, and a Debug and a Release build, say it alike.
internal sealed class HandlerRecord
{
    /// <summary>The environment variable that names the file an app under a browser test writes its record to.</summary>
    internal const string Variable = "RASK_PRESSED_RECORD";

    private readonly ConcurrentDictionary<MethodInfo, byte> _drawn = new();
    private readonly ConcurrentDictionary<MethodInfo, byte> _ran = new();
    private readonly ConcurrentDictionary<string, byte> _asked = new(StringComparer.Ordinal);

    /// <summary>The files the apps this process started for its browser tests write to.</summary>
    internal static ConcurrentBag<string> Hosts { get; } = [];

    /// <summary>Where records are kept between the processes of a test run.</summary>
    internal static string Folder { get; } = Path.Combine(Path.GetTempPath(), "rask-pressed");

    /// <summary>The run's record, or <c>null</c> in every app.</summary>
    internal static HandlerRecord? Active { get; private set; }

    /// <summary>The endpoints an app maps, as <c>GET /favicon.ico</c>, with the method that answers each: Rask.Server's to say.</summary>
    internal Func<IServiceProvider, IEnumerable<(string Address, MethodInfo Handler)>>? Mapped { get; set; }

    /// <summary>Told each thing the first time: what it is, <c>drawn</c>, <c>ran</c> or <c>asked</c>, and the handler's key or the endpoint.</summary>
    internal Action<string, string>? Told { get; set; }

    /// <summary>What was handed to a control, as the call site wrote it.</summary>
    internal ICollection<MethodInfo> Drawn => _drawn.Keys;

    /// <summary>What ran.</summary>
    internal ICollection<MethodInfo> HasRun => _ran.Keys;

    /// <summary>The endpoints that answered a request.</summary>
    internal ICollection<string> WereAsked => _asked.Keys;

    /// <summary>A file for an app about to be started.</summary>
    internal static string ForHost()
    {
        var file = Path.Combine(Directory.CreateDirectory(Path.Combine(Folder, "hosts")).FullName, Guid.NewGuid().ToString("N") + ".txt");
        Hosts.Add(file);
        return file;
    }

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

    internal static string KeyOf(MethodInfo handler) => handler.DeclaringType?.FullName + "." + handler;

    /// <summary>A handler enters a callback, or the step of a component.</summary>
    internal static void Given(Delegate handler)
    {
        if (Active is { } record)
        {
            record.Note(record._drawn, DelegateOwner.Written(handler).Method, "drawn");
        }
    }

    /// <summary>A handler is about to run: pressed, or called by the component it was handed to.</summary>
    internal static void Ran(Delegate? handler)
    {
        // A disabled control's is refused as it is pressed, and nothing of the page's runs.
        if (Active is { } record && handler is { Target: not DisabledHandler })
        {
            record.Note(record._ran, DelegateOwner.Written(handler).Method, "ran");
        }
    }

    /// <summary>A static method a component is handed as it is, with nothing around it to say when it runs: never listed.</summary>
    internal static T Untold<T>(T handler) where T : Delegate
    {
        Ran(handler);
        return handler;
    }

    /// <summary>An endpoint answers a request.</summary>
    internal void Asked(string address)
    {
        if (_asked.TryAdd(address, 0))
        {
            Told?.Invoke("asked", address);
        }
    }

    private void Note(ConcurrentDictionary<MethodInfo, byte> known, MethodInfo handler, string what)
    {
        if (known.TryAdd(handler, 0))
        {
            Told?.Invoke(what, KeyOf(handler));
        }
    }
}
