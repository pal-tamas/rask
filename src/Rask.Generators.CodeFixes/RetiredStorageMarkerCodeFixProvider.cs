using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK365 — takes a retired storage marker off (<c>IVersioned</c>, <c>IInfrastructure</c>, and the timestamp markers, for
///     which it declares <c>public Timestamp CreatedAt { get; }</c> / <c>UpdatedAt { get; }</c> where the class does not), and
///     takes the setter off a stamp: <c>{ get; private set; }</c> becomes <c>{ get; }</c>.
/// </summary>
/// <remarks>
///     Fix all: each fix writes at a place of its own — a marker's removal on the base list, the stamps after the class's
///     opening brace by the first timestamp marker the class says alone, a setter inside its own property — so the fixes of one
///     class never touch the same text.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RetiredStorageMarkerCodeFixProvider))]
[Shared]
public sealed class RetiredStorageMarkerCodeFixProvider : CodeFixProvider
{
    private const string Marker = "Marker";
    private const string StampSetter = "set";
    private const string Timestamps = "IHasTimestamps";
    private const string CreatedAtMarker = "IHasCreatedAt";
    private const string UpdatedAtMarker = "IHasUpdatedAt";
    private const string CreatedAt = "CreatedAt";
    private const string UpdatedAt = "UpdatedAt";

    private static readonly string[] TimestampMarkers = [Timestamps, CreatedAtMarker, UpdatedAtMarker];

    /// <inheritdoc />
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK365"];

    /// <inheritdoc />
    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    /// <inheritdoc />
    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var diagnostic = context.Diagnostics[0];
        if (root is null || !diagnostic.Properties.TryGetValue(Marker, out var marker) || marker is null)
        {
            return;
        }

        var node = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true);
        if (string.Equals(marker, StampSetter, StringComparison.Ordinal))
        {
            if (node.FirstAncestorOrSelf<AccessorDeclarationSyntax>() is { } setter)
            {
                context.RegisterCodeFix(
                    CodeAction.Create("Declare the stamp '{ get; }'", ct => WithoutSetterAsync(context.Document, setter, ct), "RASK365_StampSetter"),
                    diagnostic);
            }

            return;
        }

        if (node.FirstAncestorOrSelf<SimpleBaseTypeSyntax>() is { } baseType)
        {
            context.RegisterCodeFix(
                CodeAction.Create($"Take '{marker}' off", ct => WithoutMarkerAsync(context.Document, baseType, ct), "RASK365_RetiredMarker"),
                diagnostic);
        }
    }

    // `{ get; private set; }` → `{ get; }`: the setter and the space before it.
    private static async Task<Document> WithoutSetterAsync(Document document, AccessorDeclarationSyntax setter, CancellationToken cancellationToken)
    {
        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        var start = setter.GetFirstToken().GetPreviousToken().Span.End;
        return document.WithText(text.WithChanges(new TextChange(TextSpan.FromBounds(start, setter.Span.End), "")));
    }

    private static async Task<Document> WithoutMarkerAsync(Document document, SimpleBaseTypeSyntax node, CancellationToken cancellationToken)
    {
        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        if (node.Parent is not BaseListSyntax list || list.Parent is not TypeDeclarationSyntax declaration || NameOf(node.Type) is not { } name)
        {
            return document;
        }

        var changes = new List<TextChange> { new(Removal(list, node), "") };
        var markers = list.Types.Select(static t => NameOf(t.Type)).OfType<string>().ToList();
        if (string.Equals(Array.Find(TimestampMarkers, markers.Contains), name, StringComparison.Ordinal) &&
            Stamps(declaration, markers) is { Count: > 0 } stamps &&
            Insertion(declaration, text, stamps) is { } insertion)
        {
            changes.Add(insertion);
        }

        return document.WithText(text.WithChanges(changes));
    }

    // The marker and the comma before it — or after it, when it is the first; the colon as well when it is the only one.
    private static TextSpan Removal(BaseListSyntax list, BaseTypeSyntax node)
    {
        var index = list.Types.IndexOf(node);
        if (list.Types.Count == 1)
        {
            return TextSpan.FromBounds(list.ColonToken.GetPreviousToken().Span.End, node.Span.End);
        }

        return index > 0
            ? TextSpan.FromBounds(list.Types.GetSeparator(index - 1).SpanStart, node.Span.End)
            : TextSpan.FromBounds(node.SpanStart, list.Types[1].SpanStart);
    }

    // The stamps the class's timestamp markers asked for that it does not declare yet.
    private static List<string> Stamps(TypeDeclarationSyntax declaration, List<string> markers)
    {
        var declared = new HashSet<string>(
            declaration.Members.OfType<PropertyDeclarationSyntax>().Select(static p => p.Identifier.ValueText),
            StringComparer.Ordinal);
        var stamps = new List<string>();
        if ((markers.Contains(Timestamps) || markers.Contains(CreatedAtMarker)) && !declared.Contains(CreatedAt))
        {
            stamps.Add(CreatedAt);
        }

        if ((markers.Contains(Timestamps) || markers.Contains(UpdatedAtMarker)) && !declared.Contains(UpdatedAt))
        {
            stamps.Add(UpdatedAt);
        }

        return stamps;
    }

    // `public Timestamp CreatedAt { get; }` after the opening brace, at the members' indentation. Named in full where the file
    // has no `using Rask.Values;`.
    private static TextChange? Insertion(TypeDeclarationSyntax declaration, SourceText text, List<string> stamps)
    {
        if (declaration.OpenBraceToken.IsMissing)
        {
            return null;
        }

        var type = UsesRaskValues(declaration) ? "Timestamp" : "Rask.Values.Timestamp";
        var indent = declaration.Members.FirstOrDefault() is { } first
            ? Indentation(text, first.GetFirstToken().SpanStart)
            : Indentation(text, declaration.OpenBraceToken.SpanStart) + "    ";
        var lines = string.Concat(stamps.Select(stamp => $"{indent}public {type} {stamp} {{ get; }}\n"));
        var brace = declaration.OpenBraceToken;
        var endsLine = brace.TrailingTrivia.Any(static t => t.IsKind(SyntaxKind.EndOfLineTrivia));
        var position = endsLine ? brace.FullSpan.End : brace.Span.End;
        var body = (endsLine ? "" : "\n") + lines + (declaration.Members.Count > 0 ? "\n" : "");
        return new TextChange(new TextSpan(position, 0), body);
    }

    private static bool UsesRaskValues(SyntaxNode node) =>
        node.SyntaxTree.GetRoot().DescendantNodes(static n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
            .OfType<UsingDirectiveSyntax>()
            .Any(static u => u.Alias is null && string.Equals(u.Name?.ToString(), "Rask.Values", StringComparison.Ordinal));

    private static string Indentation(SourceText text, int position)
    {
        var line = text.Lines.GetLineFromPosition(position);
        var leading = text.ToString(TextSpan.FromBounds(line.Start, position));
        return leading.Trim().Length == 0 ? leading : "";
    }

    private static string? NameOf(TypeSyntax type) => type switch
    {
        IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
        _ => null,
    };
}
