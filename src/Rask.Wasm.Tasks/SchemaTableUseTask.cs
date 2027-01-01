using System;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Rask.Wasm.Tasks;

/// <summary>
///     Whether an app about to be trimmed has a use for <c>SqliteDataReader.GetSchemaTable()</c>, which brings <c>DataTable</c>, <c>DataSet</c> and the XML library
///     along: 608 KB compressed.
/// </summary>
/// <remarks>
///     The trimmer can't tell. EF Core looks up <c>DbDataReader</c>'s methods by name (<c>RelationalTypeMapping.GetDataReaderMethod</c>), and that keeps every one.
///     So the app and its libraries are asked: who names the method, in code or as a text to look it up by, or a type that calls it, keeps it, and so does an
///     assembly that can't be read.
/// </remarks>
public sealed class SchemaTableUseTask : Task
{
    private static readonly string[] Types = { "DataTable", "DataSet", "DataAdapter", "DbDataAdapter" };
    private static readonly string[] Methods = { "GetSchemaTable", "GetSchemaTableAsync", "GetColumnSchema", "GetColumnSchemaAsync", "CanGetColumnSchema" };

    // They name it and are not why it would be needed: the reader itself, EF Core's wrapper around one, and the framework.
    private static readonly string[] Itself = { "Microsoft.Data.Sqlite", "Microsoft.EntityFrameworkCore", "System." };

    /// <summary>The assemblies the trimmer is given.</summary>
    [Required]
    public ITaskItem[] Assemblies { get; set; } = Array.Empty<ITaskItem>();

    /// <summary>The first that has a use for it; empty when none has.</summary>
    [Output]
    public string UsedBy { get; set; } = string.Empty;

    /// <inheritdoc />
    public override bool Execute()
    {
        var asked = Assemblies.Select(item => item.ItemSpec)
            .Where(path => !Itself.Any(known => Path.GetFileName(path).StartsWith(known, StringComparison.Ordinal)))
            .FirstOrDefault(Uses);
        UsedBy = asked is null ? string.Empty : Path.GetFileNameWithoutExtension(asked);
        return true;
    }

    internal static bool Uses(string path)
    {
        try
        {
            var bytes = File.ReadAllBytes(path);
            using var file = new PEReader(new MemoryStream(bytes));
            if (!file.HasMetadata)
            {
                return false; // native code: it calls no .NET method by itself
            }

            var names = file.GetMetadataReader();
            return names.MemberReferences.Any(member => Methods.Contains(names.GetString(names.GetMemberReference(member).Name), StringComparer.Ordinal))
                   || names.TypeReferences.Select(names.GetTypeReference).Any(type =>
                       Types.Contains(names.GetString(type.Name), StringComparer.Ordinal) && names.GetString(type.Namespace).StartsWith("System.Data", StringComparison.Ordinal))
                   || Holds(bytes, Encoding.Unicode.GetBytes("GetSchemaTable"));
        }
        catch (Exception unread) when (unread is IOException or BadImageFormatException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    // A text in code is UTF-16: what reflection looks a method up by.
    private static bool Holds(byte[] bytes, byte[] text) => bytes.AsSpan().IndexOf(text) >= 0;
}
