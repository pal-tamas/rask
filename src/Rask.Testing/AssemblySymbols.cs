using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Rask.Testing;

/// <summary>An assembly's portable symbols, beside it or inside it.</summary>
internal sealed class AssemblySymbols(PEReader file, MetadataReaderProvider symbols) : IDisposable
{
    public MetadataReader Reader { get; } = symbols.GetMetadataReader();

    public static AssemblySymbols? Open(Assembly assembly)
    {
        if (!File.Exists(assembly.Location))
        {
            return null;
        }

        var file = new PEReader(File.OpenRead(assembly.Location));
        if (file.TryOpenAssociatedPortablePdb(
                assembly.Location, static path => File.Exists(path) ? File.OpenRead(path) : null, out var symbols, out _) && symbols is not null)
        {
            return new AssemblySymbols(file, symbols);
        }

        file.Dispose();
        return null;
    }

    public void Dispose()
    {
        symbols.Dispose();
        file.Dispose();
    }
}
