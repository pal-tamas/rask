using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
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
    private readonly ConcurrentDictionary<MethodInfo, FieldInfo[][]> _handsOn = new();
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

    // A lambda in a generic helper is another method for every type it is drawn for, and one in the code.
    internal static string KeyOf(MethodInfo handler)
    {
        var written = AsWritten(handler);
        return written.DeclaringType?.FullName + "." + written;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Asked in a test process, or in an app a browser test starts: neither is trimmed.")]
    private static MethodInfo AsWritten(MethodInfo handler) =>
        handler.DeclaringType is { IsConstructedGenericType: true } || handler.IsConstructedGenericMethod
            ? (MethodInfo)handler.Module.ResolveMethod(handler.MetadataToken)!
            : handler;

    /// <summary>A handler enters a callback, or the step of a component.</summary>
    internal static void Given(Delegate handler)
    {
        if (Active is { } record)
        {
            record.Note(record._drawn, DelegateOwner.Written(handler), "drawn");
        }
    }

    /// <summary>A handler is about to run: pressed, or called by the component it was handed to.</summary>
    internal static void Ran(Delegate? handler)
    {
        // A disabled control's is refused as it is pressed, and nothing of the page's runs.
        if (Active is { } record && handler is { Target: not DisabledHandler })
        {
            record.Note(record._ran, DelegateOwner.Written(handler), "ran");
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

    private void Note(ConcurrentDictionary<MethodInfo, byte> known, Delegate handler, string what)
    {
        if (known.TryAdd(handler.Method, 0))
        {
            Told?.Invoke(what, KeyOf(handler.Method));
        }

        foreach (var within in HandedOn(handler))
        {
            Note(known, within, what);
        }
    }

    // A handler a helper was handed and calls in one of its own, `OnCheckedChange(on => set(on))` over `Action<bool> set`: it is drawn and runs with
    // that one. Of what the lambda's closure holds, the one its own code reads. Whether it was reached past an `if` nobody can tell from outside.
    private IEnumerable<Delegate> HandedOn(Delegate handler)
    {
        if (handler.Target is not { } closure || !IsClosure(closure.GetType()))
        {
            return [];
        }

        return _handsOn.GetOrAdd(handler.Method, static (method, type) => HeldBy(type, method), closure.GetType())
            .Select(path => path.Aggregate((object?)closure, static (at, field) => at is null ? null : field.GetValue(at)) as Delegate)
            .OfType<Delegate>()
            .Where(within => within.Method != handler.Method && within.Method.Module == handler.Method.Module);
    }

    private static bool IsClosure(Type type) => type.Name.StartsWith("<>c__DisplayClass", StringComparison.Ordinal);

#pragma warning disable S3011 // a closure's captured fields are compiler-generated and private: reading them IS the lookup
    // How to come from the closure to each delegate the method reads: a field of it, or one of a closure around it.
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Asked in a test process, or in an app a browser test starts: neither is trimmed.")]
    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "As above.")]
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "As above.")]
    private static FieldInfo[][] HeldBy(Type closure, MethodInfo handler)
    {
        // An async lambda's own body only starts its state machine.
        var body = handler.GetCustomAttribute<AsyncStateMachineAttribute>()?.StateMachineType.GetMethod("MoveNext", BindingFlags.Instance | BindingFlags.NonPublic) ?? handler;
        var code = body.GetMethodBody()?.GetILAsByteArray() ?? [];
        return [.. Paths(closure, []).Where(path => Reads(body, code, path[^1]))];

        static IEnumerable<FieldInfo[]> Paths(Type type, FieldInfo[] from)
        {
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                FieldInfo[] path = [.. from, field];
                if (typeof(Delegate).IsAssignableFrom(field.FieldType))
                {
                    yield return path;
                }
                else if (IsClosure(field.FieldType) && path.Length < 5)
                {
                    foreach (var further in Paths(field.FieldType, path))
                    {
                        yield return further;
                    }
                }
            }
        }
    }
#pragma warning restore S3011

    // ldfld and the field's token, in the closure's own type or in the one it is built from.
    private static bool Reads(MethodInfo body, byte[] code, FieldInfo field)
    {
        const byte Ldfld = 0x7B;
        for (var at = 0; at + 4 < code.Length; at++)
        {
            if (code[at] == Ldfld && IsField(body, BitConverter.ToInt32(code, at + 1), field))
            {
                return true;
            }
        }

        return false;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "As above.")]
    private static bool IsField(MethodInfo body, int token, FieldInfo field)
    {
        try
        {
            return body.Module.ResolveField(token, body.DeclaringType?.GenericTypeArguments, null)?.MetadataToken == field.MetadataToken;
        }
        catch (Exception e) when (e is ArgumentException or BadImageFormatException)
        {
            return false; // these bytes were no instruction
        }
    }
}
