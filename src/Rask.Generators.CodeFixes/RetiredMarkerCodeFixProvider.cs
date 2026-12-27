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
///     RASK351 — moves an aggregate off a retired write shape onto the public openers: a private factory becomes the public
///     opener of the same name and parameters (<see cref="PrivateFactoryCodeFixProvider.OpenerAsync" />); <c>IUpdatable</c> is taken off for
///     <c>public void Update(UpdateRequest r) =&gt; base.Update(r);</c> (unless it writes a public <c>Update</c>);
///     <c>IDeletable</c> is taken off for <c>public new void Delete() =&gt; base.Delete();</c>; <c>ISoftDeletes</c> is taken
///     off for the archive that replaces it — <c>public Moment? ArchivedAt { get; }</c> with <c>public new void Archive()
///     =&gt; base.Archive();</c> and <c>Restore()</c> on a root, <c>internal new</c> ones on a child (what it declares already
///     is kept); an aggregate with no static factory at all, which relied on the retired
///     default Create, gets <c>public static Task&lt;X&gt; Create(CreateRequest r) =&gt; Create&lt;X&gt;(r);</c>; and the class is
///     made <c>partial</c> where a request opener is written. A public <c>Delete()</c> already written is kept, given the
///     <c>new</c> it needs.
/// </summary>
/// <remarks>
///     Fix all: each marker's fix writes at a place of its own — the Create and Update openers after the class's opening
///     brace (by the first marker the class says), the Delete and the archive before its closing brace (by the first of
///     <c>IDeletable</c> and <c>ISoftDeletes</c> the class says) — so
///     the fixes of one class never touch the same text. A class with no body, or an empty one on one line, is given its
///     whole body by the first marker's fix alone.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RetiredMarkerCodeFixProvider))]
[Shared]
public sealed class RetiredMarkerCodeFixProvider : RaskCodeFixProvider<CSharpSyntaxNode>
{
    private const string Updatable = "IUpdatable";
    private const string Deletable = "IDeletable";
    private const string SoftDeletes = "ISoftDeletes";
    private const string DeleteMember = "public new void Delete() => base.Delete();";
    private const string UpdateMember = "public void Update(UpdateRequest r) => base.Update(r);";
    private const string ArchivedAtMember = "public Moment? ArchivedAt { get; }";

    // The markers in the order their fixes take the openers, and the members before the closing brace.
    private static readonly string[] OpenerMarkers = [Updatable, Deletable, SoftDeletes];
    private static readonly string[] ClosingMarkers = [Deletable, SoftDeletes];

    // The two members archiving opens, which ISoftDeletes's fix writes where the class has none.
    private static readonly string[] ArchiveOpeners = ["Archive", "Restore"];

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK351"];

    protected override string Title => "Declare what the aggregate may be asked";

    protected override string EquivalenceKey => "RASK351_RetiredMarker";

    // One provider for every shape RASK351 names, so Fix all moves an app in one pass: a retired marker in a base list, or
    // a private factory (CrudNamesAnalyzer), which PrivateFactoryCodeFixProvider's fix makes the public opener.
    protected override Task<Document> FixAsync(Document document, CSharpSyntaxNode node, CancellationToken cancellationToken)
    {
        if (node.FirstAncestorOrSelf<SimpleBaseTypeSyntax>() is { } marker)
        {
            return FixMarkerAsync(document, marker, cancellationToken);
        }

        return node.FirstAncestorOrSelf<MethodDeclarationSyntax>() is { } factory
            ? PrivateFactoryCodeFixProvider.OpenerAsync(document, factory, cancellationToken)
            : Task.FromResult(document);
    }

    private static async Task<Document> FixMarkerAsync(Document document, SimpleBaseTypeSyntax node, CancellationToken cancellationToken)
    {
        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (node.Parent is not BaseListSyntax list || list.Parent is not ClassDeclarationSyntax declaration || NameOf(node.Type) is not { } name)
        {
            return document;
        }

        var plan = PlanOf(declaration, list, name, model?.GetDeclaredSymbol(declaration, cancellationToken));
        var changes = new List<TextChange>();
        if (name is Updatable or Deletable or SoftDeletes)
        {
            changes.Add(new TextChange(Removal(list, node), ""));
        }

        if (plan.Openers.Count > 0 && !declaration.Modifiers.Any(SyntaxKind.PartialKeyword))
        {
            changes.Add(new TextChange(new TextSpan(declaration.Keyword.SpanStart, 0), "partial "));
        }

        changes.AddRange(BodyChanges(declaration, text, plan));
        if (changes.Count == 0)
        {
            return document;
        }

        if (plan.Openers.Exists(static o => o.IndexOf(" Task<", StringComparison.Ordinal) >= 0) &&
            await UsingDirectives.TasksAsync(document, declaration.SpanStart, cancellationToken).ConfigureAwait(false) is { } tasks)
        {
            changes.Add(tasks);
        }

        return document.WithText(text.WithChanges(Merged(changes)));
    }

    // The changes in order, one that ends where the next starts made one with it (the marker taken off right before a
    // body written over `;` or `{ }`), so no two touch.
    private static List<TextChange> Merged(List<TextChange> changes)
    {
        var merged = new List<TextChange>();
        foreach (var change in changes.OrderBy(static c => c.Span.Start).ThenBy(static c => c.Span.End))
        {
            var last = merged.Count > 0 ? merged[merged.Count - 1] : default;
            if (merged.Count > 0 && last.Span.Length > 0 && last.Span.End == change.Span.Start)
            {
                merged[merged.Count - 1] = new TextChange(TextSpan.FromBounds(last.Span.Start, change.Span.End), last.NewText + change.NewText);
                continue;
            }

            merged.Add(change);
        }

        return merged;
    }

    /// <summary>
    ///     What one marker's fix writes into the class: the openers after the opening brace, and the members before the
    ///     closing one — the Delete and the archive.
    /// </summary>
    private sealed class Plan(List<string> openers, bool writesOpeners, bool deletes, List<string> archive, bool writesClosing)
    {
        public List<string> Openers { get; } = openers;

        public bool WritesOpeners { get; } = writesOpeners;

        public bool Deletes { get; } = deletes;

        public List<string> Archive { get; } = archive;

        public bool WritesClosing { get; } = writesClosing;
    }

    // The first marker the class says writes the openers; the first deleting one writes the Delete — so the fixes of one
    // class write at places of their own.
    private static Plan PlanOf(ClassDeclarationSyntax declaration, BaseListSyntax list, string name, ISymbol? declared)
    {
        var symbol = declared as INamedTypeSymbol;
        var aggregate = IsAggregate(symbol);
        var markers = list.Types.Select(static t => NameOf(t.Type)).OfType<string>().ToList();
        var deletes = aggregate && markers.Contains(Deletable);
        var archive = markers.Contains(SoftDeletes) ? ArchiveMembers(declaration, aggregate) : [];
        var first = Array.Find(OpenerMarkers, markers.Contains);
        var closer = Array.Find(ClosingMarkers, markers.Contains);
        var writesOpeners = string.Equals(name, first, StringComparison.Ordinal);

        var openers = new List<string>();
        if (writesOpeners && aggregate && symbol is not null && !DeclaresFactory(symbol) && !IsAccount(symbol))
        {
            openers.Add("public static Task<" + declaration.Identifier.ValueText + "> Create(CreateRequest r) => Create<" + declaration.Identifier.ValueText + ">(r);");
        }

        if (writesOpeners && aggregate && markers.Contains(Updatable) && !WritesUpdate(declaration))
        {
            openers.Add(UpdateMember);
        }

        return new Plan(openers, writesOpeners, deletes, archive, string.Equals(name, closer, StringComparison.Ordinal));
    }

    // What archiving needs that the class does not declare yet: the ArchivedAt and the two openers — public on a root,
    // internal on a child, which its parent archives in a method of its own.
    private static List<string> ArchiveMembers(ClassDeclarationSyntax declaration, bool aggregate)
    {
        var access = aggregate ? "public" : "internal";
        var members = new List<string>();
        if (!declaration.Members.OfType<PropertyDeclarationSyntax>().Any(static p => string.Equals(p.Identifier.ValueText, "ArchivedAt", StringComparison.Ordinal)))
        {
            members.Add(ArchivedAtMember);
        }

        members.AddRange(ArchiveOpeners
            .Where(opener => !declaration.Members.OfType<MethodDeclarationSyntax>().Any(m =>
                string.Equals(m.Identifier.ValueText, opener, StringComparison.Ordinal) && m.ParameterList.Parameters.Count == 0))
            .Select(opener => access + " new void " + opener + "() => base." + opener + "();"));
        return members;
    }

    // The members the plan writes: the whole body of a class with none (by the first marker's fix alone), else the openers
    // after the opening brace and the Delete before the closing one.
    private static IEnumerable<TextChange> BodyChanges(ClassDeclarationSyntax declaration, SourceText text, Plan plan)
    {
        if (Bodiless(declaration, text))
        {
            var members = new List<string>(plan.Openers);
            if (plan.Deletes)
            {
                members.Add(DeleteMember);
            }

            members.AddRange(plan.Archive);

            if (plan.WritesOpeners && members.Count > 0)
            {
                yield return NewBody(declaration, text, members);
            }

            yield break;
        }

        if (plan.Openers.Count > 0)
        {
            yield return OpenersAfterBrace(declaration, text, plan.Openers);
        }

        if (plan.WritesClosing)
        {
            foreach (var change in ClosingChanges(declaration, text, plan))
            {
                yield return change;
            }
        }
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

    // The class's last members: `public new void Delete() => base.Delete();` — or, for a Delete() it writes already, the
    // `new` that one needs to hide the protected base — and the archive.
    private static IEnumerable<TextChange> ClosingChanges(ClassDeclarationSyntax declaration, SourceText text, Plan plan)
    {
        var members = new List<string>();
        if (plan.Deletes)
        {
            if (declaration.Members.OfType<MethodDeclarationSyntax>().FirstOrDefault(IsOwnDelete) is { } own)
            {
                if (!own.Modifiers.Any(SyntaxKind.NewKeyword))
                {
                    var at = own.Modifiers.First(static m => m.IsKind(SyntaxKind.PublicKeyword)).Span.End;
                    yield return new TextChange(new TextSpan(at, 0), " new");
                }
            }
            else
            {
                members.Add(DeleteMember);
            }
        }

        members.AddRange(plan.Archive);
        if (members.Count > 0)
        {
            yield return MembersBeforeBrace(declaration, text, members);
        }
    }

    // The members on lines of their own before the closing brace, a blank line between each and before the first.
    private static TextChange MembersBeforeBrace(ClassDeclarationSyntax declaration, SourceText text, List<string> members)
    {

        var indent = IndentOf(declaration, text);
        var inner = indent + "    ";
        var newline = NewlineOf(declaration);
        var open = declaration.OpenBraceToken;
        var close = declaration.CloseBraceToken;
        var closeLine = text.Lines.GetLineFromPosition(close.SpanStart);
        var written = string.Join(newline + newline, members.Select(m => inner + m));

        // The brace closing a member's line: the body opened out.
        if (text.Lines.GetLineFromPosition(open.SpanStart).LineNumber == closeLine.LineNumber ||
            text.ToString(TextSpan.FromBounds(closeLine.Start, close.SpanStart)).Trim().Length > 0)
        {
            var body = declaration.Members.Count == 0
                ? newline + written + newline + indent
                : text.ToString(TextSpan.FromBounds(open.Span.End, close.SpanStart)).TrimEnd() + newline + newline + written + newline + indent;
            return new TextChange(TextSpan.FromBounds(open.Span.End, close.SpanStart), body);
        }

        var lead = declaration.Members.Count == 0 ? "" : newline;
        return new TextChange(new TextSpan(closeLine.Start, 0), lead + written + newline);
    }

    // The openers on the lines after the opening brace, a blank line before the members already there.
    private static TextChange OpenersAfterBrace(ClassDeclarationSyntax declaration, SourceText text, List<string> openers)
    {
        var inner = IndentOf(declaration, text) + "    ";
        var newline = NewlineOf(declaration);
        var openLine = text.Lines.GetLineFromPosition(declaration.OpenBraceToken.SpanStart);
        var written = string.Concat(openers.Select((o, i) => (i > 0 ? newline : "") + inner + o + newline));
        var tail = declaration.Members.Count > 0 ? newline : "";
        return new TextChange(new TextSpan(openLine.EndIncludingLineBreak, 0), written + tail);
    }

    // `class X : Aggregate<Guid>, IDeletable;`, or `{ }` on one line: a class whose body is written whole.
    private static bool Bodiless(ClassDeclarationSyntax declaration, SourceText text) =>
        NoBraces(declaration) ||
        (declaration.Members.Count == 0 &&
         text.Lines.GetLineFromPosition(declaration.OpenBraceToken.SpanStart).LineNumber ==
         text.Lines.GetLineFromPosition(declaration.CloseBraceToken.SpanStart).LineNumber);

    // `class X : Aggregate<Guid>;`: no braces — a body-less declaration has no open brace at all, not a missing one.
    private static bool NoBraces(ClassDeclarationSyntax declaration) =>
        declaration.OpenBraceToken.IsMissing || declaration.OpenBraceToken.IsKind(SyntaxKind.None);

    // The body opened out under the declaration, holding the members, a blank line between each.
    private static TextChange NewBody(ClassDeclarationSyntax declaration, SourceText text, List<string> members)
    {
        var indent = IndentOf(declaration, text);
        var inner = indent + "    ";
        var newline = NewlineOf(declaration);
        var body = newline + indent + "{" + newline + string.Join(newline + newline, members.Select(m => inner + m)) + newline + indent + "}";
        if (NoBraces(declaration))
        {
            return new TextChange(declaration.SemicolonToken.Span, body);
        }

        var start = declaration.OpenBraceToken.SpanStart;
        while (start > 0 && text[start - 1] is ' ' or '\t')
        {
            start--;
        }

        return new TextChange(TextSpan.FromBounds(start, declaration.CloseBraceToken.Span.End), body);
    }

    private static string NewlineOf(ClassDeclarationSyntax declaration)
    {
        var newline = declaration.SyntaxTree.GetRoot().DescendantTrivia().FirstOrDefault(static t => t.IsKind(SyntaxKind.EndOfLineTrivia)).ToString();
        return newline.Length == 0 ? "\n" : newline;
    }

    // A public instance Update of its own: the main edit is written, so no opener is.
    private static bool WritesUpdate(ClassDeclarationSyntax declaration) =>
        declaration.Members.OfType<MethodDeclarationSyntax>().Any(static m =>
            string.Equals(m.Identifier.ValueText, "Update", StringComparison.Ordinal) && m.Modifiers.Any(SyntaxKind.PublicKeyword) && !m.Modifiers.Any(SyntaxKind.StaticKeyword));

    // A static method that hands back the aggregate — itself, or a Task or ValueTask of it — of any accessibility.
    private static bool DeclaresFactory(INamedTypeSymbol symbol) =>
        symbol.GetMembers().OfType<IMethodSymbol>().Any(m =>
            m is { IsStatic: true, MethodKind: MethodKind.Ordinary, IsImplicitlyDeclared: false } &&
            (SymbolEqualityComparer.Default.Equals(m.ReturnType, symbol) ||
             (m.ReturnType is INamedTypeSymbol { Name: "Task" or "ValueTask", TypeArguments.Length: 1 } task &&
              SymbolEqualityComparer.Default.Equals(task.TypeArguments[0], symbol))));

    // The app's user, whose Create its account writes.
    private static bool IsAccount(INamedTypeSymbol symbol) =>
        symbol.AllInterfaces.Any(static i => string.Equals(i.Name, "IUser", StringComparison.Ordinal) && string.Equals(i.ContainingNamespace?.ToDisplayString(), "Rask.Data", StringComparison.Ordinal));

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
