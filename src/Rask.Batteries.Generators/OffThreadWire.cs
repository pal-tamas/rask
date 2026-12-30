using System.Text;
using Microsoft.CodeAnalysis;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>
///     What an <c>[OffThread]</c> call's wire codec needs beyond <see cref="WireCodecEmitter" />: RASK053 for a shape it
///     cannot encode, the sentence a missing required argument is refused with, what only the page has, and the adapter
///     that hands a method an <c>IRaskFile</c> for a file the page sent.
/// </summary>
internal static class OffThreadWire
{
    /// <summary>RASK053: [OffThread] call has no wire encoding.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public interface ISheet
    /// {
    ///     int Rows { get; }
    /// }
    ///
    /// public static class Sheets
    /// {
    ///     [OffThread]
    ///     public static Task<int> Count(ISheet sheet) => Task.FromResult(sheet.Rows);   // RASK053
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed record SheetRows(int Rows);
    ///
    /// public static class Sheets
    /// {
    ///     [OffThread]
    ///     public static Task<int> Count(SheetRows sheet) => Task.FromResult(sheet.Rows);
    /// }
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask053 = new(
        "RASK053",
        "[OffThread] call has no wire encoding",
        "'{0}' cannot be sent to the [OffThread] worker: {1}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "An [OffThread] method's arguments and result cross to a Web Worker by being encoded, and the encoder is "
                     + "generated at compile time rather than discovered by reflection — so a shape it cannot express has to "
                     + "be reported now rather than failing on the wire. Supported: the primitive types, string, Guid, the "
                     + "date/time types, Uri, enums, byte[], nullable versions of those, arrays and lists of them, "
                     + "string-keyed dictionaries, value objects and typed ids, and records or classes composed of the same.",
        helpLinkUri: DiagnosticHelp.Link("RASK053"));

    /// <summary>
    ///     The sentence a missing required member is refused with: the one a form's required field says (Rask.Rules, from
    ///     the app's catalog), else the value objects' own (Rask.Data, worded by the same catalog once the app wires it),
    ///     else the English both of them fall back to.
    /// </summary>
    internal static string RequiredSentence(Compilation compilation)
    {
        if (compilation.GetTypeByMetadataName("Rask.Rules") is { DeclaredAccessibility: Accessibility.Public })
        {
            return "global::Rask.Rules.Required";
        }

        return compilation.GetTypeByMetadataName("Rask.Values.GeneratedValueRules") is { DeclaredAccessibility: Accessibility.Public }
            ? "global::Rask.Values.GeneratedValueRules.Required()[0]"
            : WireCodecEmitter.EnglishRequired;
    }

    /// <summary>
    ///     What only the page has: the JavaScript bridge, a rendered element, and the UI kit's services. An
    ///     <c>[OffThread]</c> method's worker has none of them (OffThreadShape).
    /// </summary>
    internal static string? PageOnly(ITypeSymbol type)
    {
        var named = type as INamedTypeSymbol;
        var ns = type.ContainingNamespace?.ToDisplayString();
        var assembly = type.ContainingAssembly?.Name;
        var pageOnly = ns is "Microsoft.JSInterop"
                       || (named?.OriginalDefinition.Name is "ElementRef" && ns is "Rask.Core" or "Rask")
                       || assembly is "Rask.Old";
        return pageOnly ? type.ToDisplayString() : null;
    }

    /// <summary>
    ///     The adapter that lets a method's argument speak in <c>IRaskFile</c> while the wire speaks in <c>RemoteFile</c>,
    ///     emitted into the calling compilation: the method receives exactly what a component would hand it in-process.
    /// </summary>
    internal static void AppendUploadedFileAdapter(StringBuilder sb, string name)
    {
        sb.AppendLine($"internal sealed class {name} : global::Rask.Core.Forms.IRaskFile");
        sb.AppendLine("{");
        sb.AppendLine("    private readonly global::Rask.Wire.RemoteFile _wire;");
        sb.AppendLine();
        sb.AppendLine($"    public {name}(global::Rask.Wire.RemoteFile wire) {{ _wire = wire; }}");
        sb.AppendLine();
        sb.AppendLine("    public string Name => _wire.Name;");
        sb.AppendLine();
        sb.AppendLine("    public long Size => _wire.Size;");
        sb.AppendLine();
        sb.AppendLine("    public string ContentType => _wire.ContentType;");
        sb.AppendLine();
        sb.AppendLine(
            "    public global::System.DateTimeOffset LastModified => "
            + "_wire.LastModified ?? global::System.DateTimeOffset.UnixEpoch;");
        sb.AppendLine();
        sb.AppendLine("    // The ceiling is honoured exactly as a browser-backed IRaskFile honours it, so a");
        sb.AppendLine("    // method written against one behaves the same against the other. Size is unknown");
        sb.AppendLine("    // (-1) for a stream whose length the sender never declared, and an unknown size");
        sb.AppendLine("    // cannot be checked against a ceiling - the transport's own cap bounds it instead.");
        sb.AppendLine(
            "    public global::System.IO.Stream OpenReadStream("
            + "long maxAllowedSize = 512 * 1024, "
            + "global::System.Threading.CancellationToken cancellationToken = default)");
        sb.AppendLine("    {");
        sb.AppendLine("        if (_wire.Size >= 0 && _wire.Size > maxAllowedSize)");
        sb.AppendLine("        {");
        sb.AppendLine(
            "            throw new global::System.IO.IOException($\"File '{_wire.Name}' is {_wire.Size} bytes, "
            + "exceeds maxAllowedSize of {maxAllowedSize}.\");");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine("        return _wire.OpenReadStream(cancellationToken);");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine();
    }
}
