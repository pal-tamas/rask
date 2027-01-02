using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     Holds a project's events to its <c>events.manifest</c> — the stable names its outbox rows may carry, one per line.
///     RASK210: a listed name no event is stored under any more, whose rows may still wait. RASK211: an event not listed
///     yet, so its deletion would go unnoticed.
/// </summary>
/// <remarks>
///     <para>
///         An event is stored under its <c>[Event("…")]</c> name, or its full type name. A row stored under a name no type
///         answers to fails until it dead-letters — what deleting or renaming an event that still had rows waiting does.
///         The manifest is the memory of what was stored: the project's own file, committed,
///         read as an <c>AdditionalFiles</c> item (the Rask package's build props add it when it exists).
///     </para>
///     <para>
///         No manifest, no check: a project starts one by adding an empty <c>events.manifest</c>, and RASK211 then names
///         each line to add. Blank lines and lines starting with <c>#</c> are ignored.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class EventManifestAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The file a project lists its stored event names in.</summary>
    internal const string FileName = "events.manifest";

    /// <summary>RASK210: An event in events.manifest is gone, and its rows may still wait.</summary>
    /// <example>
    ///     <code lang="text"><![CDATA[
    /// events.manifest
    /// Orders.OrderPlaced
    /// order.closed
    /// Cart.ItemsMerged      // RASK210: no event is stored as 'Cart.ItemsMerged' any more
    ///     ]]></code>
    ///     <code lang="text"><![CDATA[
    /// events.manifest
    /// Orders.OrderPlaced
    /// order.closed
    /// Cart.ItemsMerged
    ///
    /// Cart.cs
    /// [Event("Cart.ItemsMerged")]
    /// public sealed record CartsMerged(Guid Cart) : IEvent;
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask210 = new(
        "RASK210",
        "An event in events.manifest is gone, and its rows may still wait",
        "No event is stored as '{0}' any more, but events.manifest lists it, so outbox rows may still wait for it — keep an "
        + "event named [Event(\"{0}\")] with a no-op handler until the outbox has no row of it, then delete this line "
        + "(renamed? put [Event(\"{0}\")] on the new type)",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "An event is stored in the outbox under its [Event] name or its full type name, and read back by it. "
                     + "Deleting or renaming the type strands every row still waiting under the old name: each fails "
                     + "until it dead-letters. Rename with [Event(\"old.name\")] on the new type; delete by keeping a no-op "
                     + "handler of an event with that name until the outbox is empty (the dashboard shows it), then delete "
                     + "the type and the line.",
        helpLinkUri: DiagnosticHelp.Link("RASK210"),
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    /// <summary>RASK211: An event is not in events.manifest.</summary>
    /// <example>
    ///     <code lang="text"><![CDATA[
    /// events.manifest
    /// Orders.OrderPlaced
    ///
    /// OrderClosed.cs
    /// [Event("order.closed")]   // RASK211: events.manifest does not list 'order.closed'
    /// public sealed record OrderClosed(Guid Order) : IEvent;
    ///     ]]></code>
    ///     <code lang="text"><![CDATA[
    /// events.manifest
    /// Orders.OrderPlaced
    /// order.closed
    ///
    /// OrderClosed.cs
    /// [Event("order.closed")]
    /// public sealed record OrderClosed(Guid Order) : IEvent;
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask211 = new(
        "RASK211",
        "An event is not in events.manifest",
        "'{0}' is stored as '{1}', which events.manifest does not list — add the line '{1}', so deleting it later warns while rows may still wait",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "events.manifest lists every name the project's events are stored under, so deleting one is caught "
                     + "(RASK210). A new event is added to it as one line.",
        helpLinkUri: DiagnosticHelp.Link("RASK211"),
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask210, Rask211);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();

        // Generated events count (an aggregate's lifecycle events are), but nothing is reported in generated code.
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName("Rask.IEvent") is not { } eventInterface ||
                start.Options.AdditionalFiles.FirstOrDefault(static f => string.Equals(Path.GetFileName(f.Path), FileName, StringComparison.OrdinalIgnoreCase)) is not { } manifest)
            {
                return;
            }

            var events = new ConcurrentDictionary<string, (string Type, Location Location)>(StringComparer.Ordinal);
            start.RegisterSymbolAction(
                symbol =>
                {
                    if (StoredName((INamedTypeSymbol)symbol.Symbol, eventInterface) is { } name)
                    {
                        events.TryAdd(name, (symbol.Symbol.Name, symbol.Symbol.Locations.FirstOrDefault() ?? Location.None));
                    }
                },
                SymbolKind.NamedType);
            start.RegisterCompilationEndAction(end => Compare(end, manifest, events));
        });
    }

    /// <summary>The name an event is stored under — its <c>[Event]</c>'s, or its full type name — or null for no event.</summary>
    internal static string? StoredName(INamedTypeSymbol type, INamedTypeSymbol eventInterface)
    {
        if (type.IsAbstract || type.IsGenericType || type.TypeKind is not (TypeKind.Class or TypeKind.Struct) ||
            !type.AllInterfaces.Contains(eventInterface, SymbolEqualityComparer.Default))
        {
            return null;
        }

        var named = type.GetAttributes().FirstOrDefault(static a =>
            a.AttributeClass is { Name: "EventAttribute" } attribute &&
            string.Equals(attribute.ContainingNamespace?.ToDisplayString(), "Rask", StringComparison.Ordinal));
        return named?.ConstructorArguments.FirstOrDefault().Value is string { Length: > 0 } name ? name : type.ToDisplayString();
    }

    private static void Compare(
        CompilationAnalysisContext context, AdditionalText manifest, ConcurrentDictionary<string, (string Type, Location Location)> events)
    {
        if (manifest.GetText(context.CancellationToken) is not { } text)
        {
            return;
        }

        var listed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in text.Lines)
        {
            var name = line.ToString().Trim();
            if (name.Length == 0 || name[0] == '#' || !listed.Add(name) || events.ContainsKey(name))
            {
                continue;
            }

            context.ReportDiagnostic(Diagnostic.Create(Rask210, Location.Create(manifest.Path, line.Span, text.Lines.GetLinePositionSpan(line.Span)), name));
        }

        foreach (var pair in events.Where(pair => !listed.Contains(pair.Key)).OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            context.ReportDiagnostic(Diagnostic.Create(Rask211, pair.Value.Location, pair.Value.Type, pair.Key));
        }
    }
}
