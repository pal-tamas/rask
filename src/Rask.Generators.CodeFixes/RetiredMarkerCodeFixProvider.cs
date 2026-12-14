using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK351 — moves an aggregate off a retired write marker: <c>IUpdatable</c> is taken off; <c>IDeletable</c> is taken
///     off for <c>public new void Delete() =&gt; base.Delete();</c>; an <c>ISoftDeletes</c> root keeps its trait and gets
///     the same member. A public <c>Delete()</c> already written is kept, given the <c>new</c> it needs (Fix all).
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RetiredMarkerCodeFixProvider))]
[Shared]
public sealed class RetiredMarkerCodeFixProvider : RaskCodeFixProvider<SimpleBaseTypeSyntax>
{
    private const string Updatable = "IUpdatable";
    private const string Deletable = "IDeletable";
    private const string SoftDeletes = "ISoftDeletes";
    private const string DeleteMember = "public new void Delete() => base.Delete();";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK351"];

    protected override string Title => "Declare what the aggregate may be asked";

    protected override string EquivalenceKey => "RASK351_RetiredMarker";

    protected override async Task<Document> FixAsync(Document document, SimpleBaseTypeSyntax node, CancellationToken cancellationToken)
    {
        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (node.Parent is not BaseListSyntax list || list.Parent is not ClassDeclarationSyntax declaration || NameOf(node.Type) is not { } name)
        {
            return document;
        }

        var changes = new List<TextChange>();
        if (name is Updatable or Deletable)
        {
            changes.Add(new TextChange(Removal(list, node), ""));
        }

        if (name is SoftDeletes || (name is Deletable && IsAggregate(model?.GetDeclaredSymbol(declaration, cancellationToken))))
        {
            changes.AddRange(OptIntoDelete(declaration, text));
        }

        return changes.Count == 0 ? document : document.WithText(text.WithChanges(changes));
    }

    // `IDeletable`, `Rask.Data.IDeletable`, `global::Rask.Data.IDeletable`.
    private static string? NameOf(TypeSyntax type) => type switch
    {
        IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
        _ => null,
    };

    // The marker and the comma before it — or after it, when it is the first in the list.
    private static TextSpan Removal(BaseListSyntax list, SimpleBaseTypeSyntax node)
    {
        var index = list.Types.IndexOf(node);
        if (index > 0)
        {
            return TextSpan.FromBounds(list.Types.GetSeparator(index - 1).SpanStart, node.Span.End);
        }

        return TextSpan.FromBounds(node.SpanStart, list.Types.Count > 1 ? list.Types[1].SpanStart : node.Span.End);
    }

    private static bool IsAggregate(ISymbol? symbol)
    {
        for (var type = (symbol as INamedTypeSymbol)?.BaseType; type is not null; type = type.BaseType)
        {
            if (type is { Name: "Aggregate", Arity: 1 } &&
                string.Equals(type.ContainingNamespace?.ToDisplayString(), "Rask.Data", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    // `public new void Delete() => base.Delete();` as the class's last member — or, for a Delete() it writes already, the
    // `new` that one needs to hide the protected base.
    private static IEnumerable<TextChange> OptIntoDelete(ClassDeclarationSyntax declaration, SourceText text)
    {
        if (declaration.Members.OfType<MethodDeclarationSyntax>().FirstOrDefault(IsOwnDelete) is { } own)
        {
            if (!own.Modifiers.Any(SyntaxKind.NewKeyword))
            {
                var at = own.Modifiers.First(static m => m.IsKind(SyntaxKind.PublicKeyword)).Span.End;
                yield return new TextChange(new TextSpan(at, 0), " new");
            }

            yield break;
        }

        var indent = IndentOf(declaration, text);
        var inner = indent + "    ";
        var newline = declaration.SyntaxTree.GetRoot().DescendantTrivia().FirstOrDefault(static t => t.IsKind(SyntaxKind.EndOfLineTrivia)).ToString();
        newline = newline.Length == 0 ? "\n" : newline;

        // `class X : Aggregate<Guid>, IDeletable;` — a body-less class gets one.
        if (declaration.OpenBraceToken.IsMissing)
        {
            yield return new TextChange(
                declaration.SemicolonToken.Span,
                newline + indent + "{" + newline + inner + DeleteMember + newline + indent + "}");
            yield break;
        }

        var open = declaration.OpenBraceToken;
        var close = declaration.CloseBraceToken;
        var closeLine = text.Lines.GetLineFromPosition(close.SpanStart);

        // `{ }` on one line: the body opened out under the declaration, as a body-less one gets it.
        if (declaration.Members.Count == 0 && text.Lines.GetLineFromPosition(open.SpanStart).LineNumber == closeLine.LineNumber)
        {
            var start = open.SpanStart;
            while (start > 0 && text[start - 1] is ' ' or '\t')
            {
                start--;
            }

            yield return new TextChange(
                TextSpan.FromBounds(start, close.Span.End),
                newline + indent + "{" + newline + inner + DeleteMember + newline + indent + "}");
            yield break;
        }

        // The brace closing a member's line: the body opened out.
        if (text.Lines.GetLineFromPosition(open.SpanStart).LineNumber == closeLine.LineNumber ||
            text.ToString(TextSpan.FromBounds(closeLine.Start, close.SpanStart)).Trim().Length > 0)
        {
            var body = declaration.Members.Count == 0
                ? newline + inner + DeleteMember + newline + indent
                : text.ToString(TextSpan.FromBounds(open.Span.End, close.SpanStart)).TrimEnd() + newline + newline + inner + DeleteMember + newline + indent;
            yield return new TextChange(TextSpan.FromBounds(open.Span.End, close.SpanStart), body);
            yield break;
        }

        var lead = declaration.Members.Count == 0 ? "" : newline;
        yield return new TextChange(new TextSpan(closeLine.Start, 0), lead + inner + DeleteMember + newline);
    }

    private static bool IsOwnDelete(MethodDeclarationSyntax method) =>
        method is { Identifier.ValueText: "Delete", ParameterList.Parameters.Count: 0, TypeParameterList: null } &&
        method.Modifiers.Any(SyntaxKind.PublicKeyword) &&
        !method.Modifiers.Any(SyntaxKind.StaticKeyword);

    // The whitespace the class's own line starts with.
    private static string IndentOf(ClassDeclarationSyntax declaration, SourceText text)
    {
        var line = text.Lines.GetLineFromPosition(declaration.SpanStart);
        var content = text.ToString(line.Span);
        return content.Substring(0, content.Length - content.TrimStart().Length);
    }
}
