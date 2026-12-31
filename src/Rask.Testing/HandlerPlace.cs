using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;

namespace Rask.Testing;

/// <summary>Where a handler is written: its file and line, out of the symbols beside its assembly, and the method it stands in.</summary>
internal sealed record HandlerPlace(string File, int Line, string Name)
{
    /// <summary>Written by a source generator, so no test owes it a press.</summary>
    public bool IsGenerated => File.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase);

    public override string ToString() => File.Length == 0 ? Name : $"{File}:{Line} {Name}";

    public static HandlerPlace Of(MethodInfo method)
    {
        var (file, line) = Written(method);
        return new HandlerPlace(file, line, NameOf(method));
    }

    // OrderList.Render for a lambda in it (the compiler's <Render>b__3_0 of <>c__DisplayClass3_0), OrderList.Remove for a method.
    private static string NameOf(MethodInfo method)
    {
        var type = method.DeclaringType;
        while (type is { DeclaringType: { } outer } && type.Name.StartsWith('<'))
        {
            type = outer;
        }

        var end = method.Name.IndexOf('>', StringComparison.Ordinal);
        return $"{type?.Name}.{(method.Name.StartsWith('<') && end > 1 ? method.Name[1..end] : method.Name)}";
    }

    private static (string File, int Line) Written(MethodInfo method)
    {
        // An async method's own body only starts its state machine: the lines are the machine's.
        var body = method.GetCustomAttribute<StateMachineAttribute>()?.StateMachineType
            .GetRuntimeMethods().First(static of => of.Name.Equals("MoveNext", StringComparison.Ordinal)) ?? method;
        using var symbols = Open(method.Module.Assembly.Location, out var file);
        using (file)
        {
            if (symbols?.GetMetadataReader() is not { } reader)
            {
                return ("", 0);
            }

            var row = MetadataTokens.MethodDefinitionHandle(body.MetadataToken).ToDebugInformationHandle();
            foreach (var point in reader.GetMethodDebugInformation(row).GetSequencePoints())
            {
                if (!point.IsHidden)
                {
                    return (Short(reader.GetString(reader.GetDocument(point.Document).Name), method.Module.Assembly), point.StartLine);
                }
            }

            return ("", 0);
        }
    }

    private static MetadataReaderProvider? Open(string assembly, out PEReader? file)
    {
        file = null;
        if (!System.IO.File.Exists(assembly))
        {
            return null;
        }

        file = new PEReader(System.IO.File.OpenRead(assembly));
        return file.TryOpenAssociatedPortablePdb(assembly, static path => System.IO.File.Exists(path) ? System.IO.File.OpenRead(path) : null, out var symbols, out _)
            ? symbols
            : null;
    }

    // From the project's own folder on, which carries its assembly's name; the file's name alone in a folder named otherwise.
    private static string Short(string path, Assembly assembly)
    {
        path = path.Replace('\\', '/');
        var folder = $"/{assembly.GetName().Name}/";
        var at = path.LastIndexOf(folder, StringComparison.Ordinal);
        return at < 0 ? path[(path.LastIndexOf('/') + 1)..] : path[(at + folder.Length)..];
    }
}
