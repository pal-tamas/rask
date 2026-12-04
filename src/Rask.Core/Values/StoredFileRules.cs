using System.Collections.Concurrent;
using System.Reflection;
using Rask.Core.Forms;

namespace Rask.Values;

/// <summary>
///     What a <see cref="StoredFile{TSelf}" /> type declares — <see cref="AcceptsAttribute" />, <see cref="MaxSizeAttribute" />,
///     <see cref="PublicAttribute" />, <see cref="CompressedAttribute" /> — read once per type, with
///     <c>Rask:Uploads:&lt;Type&gt;</c> over the first two (<see cref="UploadLimits" />).
/// </summary>
internal sealed class StoredFileRules
{
    private static readonly ConcurrentDictionary<Type, StoredFileRules> ByType = new();

    private StoredFileRules(FileRules files, StoredFileTraits traits)
    {
        Files = files;
        Traits = traits;
        Shape = new FieldShape(FieldKind.File)
        {
            Accept = files.Accept,
            MaxSize = files.MaxSize > 0 ? files.MaxSize : null,
            FileRefusal = files.Refusal,
        };
    }

    /// <summary>The rules a file of the type must meet.</summary>
    internal FileRules Files { get; }

    /// <summary>How the type is kept.</summary>
    internal StoredFileTraits Traits { get; }

    /// <summary>What a form field over the type is told.</summary>
    internal FieldShape Shape { get; }

    /// <summary>The rules <paramref name="type" /> declares, with the configuration's word over them.</summary>
    internal static StoredFileRules Of(Type type) => ByType.GetOrAdd(type, Read);

    /// <summary>Forgets every type's rules: the configuration was bound again.</summary>
    internal static void Forget() => ByType.Clear();

    private static StoredFileRules Read(Type type)
    {
        var accepts = type.GetCustomAttribute<AcceptsAttribute>(inherit: true);
        var maxSize = type.GetCustomAttribute<MaxSizeAttribute>(inherit: true);
        var declared = FileRules.Declared(maxSize?.Total ?? 0, accepts?.Extensions, message: null);
        var traits = new StoredFileTraits(
            type.IsDefined(typeof(PublicAttribute), inherit: true),
            type.IsDefined(typeof(CompressedAttribute), inherit: true));
        return new StoredFileRules(UploadLimits.Over(type.Name, declared), traits);
    }
}
