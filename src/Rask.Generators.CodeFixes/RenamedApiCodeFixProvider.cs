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
///     A name Rask renamed before 1.0, put right where an app's code no longer compiles. Rask.Cqrs' events are Rask's own
///     now: <c>Dispatcher</c> is <c>Events</c>, <c>IDispatcher</c> <c>IEvents</c>, <c>CqrsRegistry</c>
///     <c>EventRegistry</c>, <c>CqrsOptions</c> <c>EventOptions</c>, <c>AddRaskCqrs</c> <c>AddRaskEvents</c>; a
///     <c>using Rask.Cqrs;</c> comes out (every Rask app imports <c>Rask</c>), <c>Rask.Cqrs.IEvent</c> is
///     <c>Rask.IEvent</c> and <c>Rask.Cqrs.DurableEvent</c> <c>Rask.Outbox.DurableEvent</c>.
/// </summary>
/// <remarks>
///     The compiler's own errors are what it answers — CS0117 and CS1061 for a member, CS0103 and CS0246 for a type, CS0234
///     for a namespace — so it needs no analyzer (RASK349 says the same in words), and offers a rename only where the new
///     name is Rask's and is there to bind. A <c>using</c> of an old namespace the project already imports for every file (a
///     package's global using) is taken out instead. Fix all puts a whole document, project or solution right in one pass.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RenamedApiCodeFixProvider))]
[Shared]
public sealed class RenamedApiCodeFixProvider : CodeFixProvider
{
    private const string MissingStatic = "CS0117";
    private const string MissingMember = "CS1061";
    private const string MissingInNamespace = "CS0234";
    private const string MissingName = "CS0103";
    private const string MissingType = "CS0246";
    private const string EquivalenceKey = "Rask_RenamedApi";
    private const string Global = "global::";
    private const string Rask = "Rask";
    private const string RetiredCqrs = "Cqrs";

    private static readonly SyntaxAnnotation Dropped = new("RaskRenamedApi.Dropped");

    // A member renamed: its old name, its new one, and the namespace of the type it is declared (or inherited) on — for an
    // extension method, of the static class that declares it.
    private static readonly Rename[] Members =
    [
        new("AddRaskCqrs", "AddRaskEvents", Rask),
    ];

    // A type renamed: its old name, its new one, and the namespace the new one is in.
    private static readonly Rename[] Types =
    [
        new("Dispatcher", "Events", Rask),
        new("IDispatcher", "IEvents", Rask),
        new("CqrsRegistry", "EventRegistry", Rask),
        new("CqrsOptions", "EventOptions", Rask),
        new("CqrsServiceCollectionExtensions", "RaskEventsServiceCollectionExtensions", Rask),
    ];

    // A namespace under Rask renamed after its package. Empty until the next rename.
    private static readonly Rename[] Namespaces = [];

    // Types moved from Rask.Cqrs to another namespace under Rask than Rask itself: the new segment is the rename's target.
    private static readonly string[] OutboxTypes = ["DurableEvent"];

    public override ImmutableArray<string> FixableDiagnosticIds { get; } =
        [MissingStatic, MissingMember, MissingInNamespace, MissingName, MissingType];

    public override FixAllProvider GetFixAllProvider() =>
        FixAllProvider.Create(static async (context, document, diagnostics) =>
            await FixAsync(document, diagnostics, context.CancellationToken).ConfigureAwait(false));

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var model = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null || model is null)
        {
            return;
        }

        foreach (var diagnostic in context.Diagnostics)
        {
            if (Plan(root, model, diagnostic, context.CancellationToken) is { } edit)
            {
                context.RegisterCodeFix(
                    CodeAction.Create(edit.Title, ct => FixAsync(context.Document, [diagnostic], ct), EquivalenceKey),
                    diagnostic);
            }
        }
    }

    private static async Task<Document> FixAsync(Document document, ImmutableArray<Diagnostic> diagnostics, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (root is null || model is null)
        {
            return document;
        }

        var edits = diagnostics
            .Select(d => Plan(root, model, d, cancellationToken))
            .OfType<Edit>()
            .ToList();
        var drops = edits.Select(static e => e.Drop).OfType<UsingDirectiveSyntax>().Distinct().ToList();
        var kept = edits.Where(e => e.Drop is null && !drops.Any(d => d.Span.Contains(e.Span))).ToList();
        var renames = new Dictionary<SyntaxToken, string>();
        var replaced = new Dictionary<SyntaxNode, SyntaxNode>();
        foreach (var edit in kept)
        {
            foreach (var rename in edit.Renames)
            {
                renames[rename.Key] = rename.Value;
            }

            if (edit.Replace is { } replace && !replaced.Keys.Any(k => k.Span.IntersectsWith(replace.Key.Span)))
            {
                replaced[replace.Key] = replace.Value;
            }
        }

        if (drops.Count == 0 && renames.Count == 0 && replaced.Count == 0)
        {
            return document;
        }

        var changed = root.ReplaceSyntax(
            drops.Cast<SyntaxNode>().Concat(replaced.Keys),
            (original, rewritten) => replaced.TryGetValue(original, out var with)
                ? with.WithTriviaFrom(original)
                : rewritten.WithAdditionalAnnotations(Dropped),
            renames.Keys,
            (original, _) => SyntaxFactory.Identifier(original.LeadingTrivia, renames[original], original.TrailingTrivia),
            [],
            static (_, rewritten) => rewritten);
        changed = changed.RemoveNodes(changed.GetAnnotatedNodes(Dropped), SyntaxRemoveOptions.KeepNoTrivia) ?? changed;
        return document.WithSyntaxRoot(changed);
    }

    private static Edit? Plan(SyntaxNode root, SemanticModel model, Diagnostic diagnostic, CancellationToken cancellationToken)
    {
        if (!diagnostic.Location.IsInSource || diagnostic.Location.SourceTree != root.SyntaxTree)
        {
            return null;
        }

        var node = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true);
        return diagnostic.Id switch
        {
            MissingInNamespace => NamespaceEdit(model, node, cancellationToken),
            MissingName or MissingType => TypeEdit(model, node),
            _ => MemberEdit(model, node, cancellationToken),
        };
    }

    // `Dispatcher.Publish(e)` → `Events.Publish(e)`, `IDispatcher events` → `IEvents events`, when the new name binds to
    // Rask's type where it is written.
    private static Edit? TypeEdit(SemanticModel model, SyntaxNode node)
    {
        var name = node.DescendantNodesAndSelf().OfType<SimpleNameSyntax>().FirstOrDefault();
        if (name is null ||
            Types.FirstOrDefault(r => string.Equals(r.Old, name.Identifier.ValueText, StringComparison.Ordinal)) is not { } rename ||
            !RasksTypeAt(model, name.SpanStart, rename.New, Arity(name), rename.Namespace))
        {
            return null;
        }

        return Edit.Renaming(name.Identifier, rename.New, "Rename '" + rename.Old + "' to '" + rename.New + "'");
    }

    private static int Arity(SimpleNameSyntax name) => name is GenericNameSyntax generic ? generic.TypeArgumentList.Arguments.Count : 0;

    private static bool RasksTypeAt(SemanticModel model, int position, string name, int arity, string ns) =>
        model.LookupNamespacesAndTypes(position, name: name)
            .OfType<INamedTypeSymbol>()
            .Any(t => t.Arity == arity && string.Equals(t.ContainingNamespace?.ToDisplayString(), ns, StringComparison.Ordinal));

    // `Timestamp.FromWall(local)` → `Timestamp.FromLocal(local)`, when the receiver is Rask's and has the new name.
    private static Edit? MemberEdit(SemanticModel model, SyntaxNode node, CancellationToken cancellationToken)
    {
        var name = node switch
        {
            MemberAccessExpressionSyntax access => access.Name,
            MemberBindingExpressionSyntax binding => binding.Name,
            SimpleNameSyntax simple => simple,
            _ => null,
        };
        if (name is null ||
            Members.FirstOrDefault(r => string.Equals(r.Old, name.Identifier.ValueText, StringComparison.Ordinal)) is not { } rename ||
            Receiver(name) is not { } receiver ||
            TypeOf(model, receiver, cancellationToken) is not { } type ||
            model.LookupSymbols(name.SpanStart, type, rename.New, includeReducedExtensionMethods: true) is not { IsEmpty: false } found ||
            !(IsIn(type, rename.Namespace) || found.Any(s => DeclaredIn(s, rename.Namespace))))
        {
            return null;
        }

        return Edit.Renaming(name.Identifier, rename.New, "Rename '" + rename.Old + "' to '" + rename.New + "'");
    }

    // What the member is called on: `x` of `x.Name` and of `x?.Name`.
    private static ExpressionSyntax? Receiver(SimpleNameSyntax name) =>
        name.Parent switch
        {
            MemberAccessExpressionSyntax access when access.Name == name => access.Expression,
            MemberBindingExpressionSyntax binding => binding.FirstAncestorOrSelf<ConditionalAccessExpressionSyntax>()?.Expression,
            _ => null,
        };

    private static ITypeSymbol? TypeOf(SemanticModel model, ExpressionSyntax receiver, CancellationToken cancellationToken)
    {
        var type = model.GetSymbolInfo(receiver, cancellationToken).Symbol as ITypeSymbol ?? model.GetTypeInfo(receiver, cancellationToken).Type;
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
        {
            type = nullable.TypeArguments[0];
        }

        return type is null or IErrorTypeSymbol ? null : type;
    }

    // Whether the member is declared on a type in `ns` — an extension method, on the static class that declares it.
    private static bool DeclaredIn(ISymbol member, string ns) =>
        string.Equals(member.ContainingType?.ContainingNamespace?.ToDisplayString(), ns, StringComparison.Ordinal);

    // Whether the type, a base of it or an interface it implements is declared in `ns`.
    private static bool IsIn(ITypeSymbol type, string ns)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (string.Equals(current.ContainingNamespace?.ToDisplayString(), ns, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return type.AllInterfaces.Any(i => string.Equals(i.ContainingNamespace?.ToDisplayString(), ns, StringComparison.Ordinal));
    }

    // `Rask.Background` → `Rask.Jobs`, `Rask.Cqrs.DurableEvent` → `Rask.Outbox.DurableEvent`, `Rask.Cqrs.IDispatcher` →
    // `Rask.IEvents`; a `using` of an old namespace the project imports globally under its new name comes out instead.
    private static Edit? NamespaceEdit(SemanticModel model, SyntaxNode node, CancellationToken cancellationToken)
    {
        foreach (var name in node.DescendantNodesAndSelf().OfType<SimpleNameSyntax>().Where(static n => Left(n) is not null))
        {
            var left = Left(name)!;
            var leftText = Plain(left);
            var segment = name.Identifier.ValueText;
            if (string.Equals(leftText, "Rask", StringComparison.Ordinal) &&
                Namespaces.FirstOrDefault(r => string.Equals(r.Old, segment, StringComparison.Ordinal)) is { } rename)
            {
                var renamed = "Rask." + rename.New;
                if (name.FirstAncestorOrSelf<UsingDirectiveSyntax>() is { Alias: null, Name: { } imported } directive &&
                    directive.StaticKeyword.RawKind == 0 && directive.GlobalKeyword.RawKind == 0 &&
                    imported == name.Parent &&
                    ImportedEverywhere(model.Compilation, renamed, cancellationToken))
                {
                    return Edit.Dropping(directive, "Remove 'using Rask." + rename.Old + ";': " + renamed + " is imported everywhere");
                }

                return Edit.Renaming(name.Identifier, rename.New, "Use the namespace '" + renamed + "'");
            }

            if (string.Equals(leftText, Rask, StringComparison.Ordinal) &&
                string.Equals(segment, RetiredCqrs, StringComparison.Ordinal) &&
                CqrsEdit(model, name, left, cancellationToken) is { } cqrsEdit)
            {
                return cqrsEdit;
            }

            if (string.Equals(leftText, "Rask.Cqrs", StringComparison.Ordinal) &&
                OutboxTypes.Contains(segment, StringComparer.Ordinal) &&
                Rightmost(left) is { } cqrs)
            {
                return Edit.Renaming(cqrs.Identifier, "Outbox", "Use 'Rask.Outbox." + segment + "'");
            }
        }

        return null;
    }

    // The retired `Rask.Cqrs`: its `using` comes out where Rask is imported anyway, or reads `using Rask;`; a type named
    // through it is Rask's, under the name it has now.
    private static Edit? CqrsEdit(SemanticModel model, SimpleNameSyntax cqrs, ExpressionSyntax rask, CancellationToken cancellationToken)
    {
        var inner = cqrs.Parent!;
        if (cqrs.FirstAncestorOrSelf<UsingDirectiveSyntax>() is { Alias: null, Name: { } imported } directive &&
            directive.StaticKeyword.RawKind == 0 && directive.GlobalKeyword.RawKind == 0 &&
            imported == inner)
        {
            return ImportedEverywhere(model.Compilation, Rask, cancellationToken) || ImportedHere(directive, Rask)
                ? Edit.Dropping(directive, "Remove 'using Rask.Cqrs;': its events are in Rask, which is imported already")
                : Edit.Replacing(inner, rask.WithoutTrivia(), "Use the namespace 'Rask'");
        }

        var next = inner.Parent switch
        {
            QualifiedNameSyntax outer when outer.Left == inner => outer.Right,
            MemberAccessExpressionSyntax outer when outer.Expression == inner => outer.Name,
            _ => null,
        };
        if (next is null)
        {
            return null;
        }

        if (OutboxTypes.Contains(next.Identifier.ValueText, StringComparer.Ordinal))
        {
            return Edit.Renaming(cqrs.Identifier, "Outbox", "Use 'Rask.Outbox." + next.Identifier.ValueText + "'");
        }

        var written = next.Identifier.ValueText;
        var now = Types.FirstOrDefault(r => string.Equals(r.Old, written, StringComparison.Ordinal))?.New ?? written;
        var metadata = Rask + "." + now + (Arity(next) > 0 ? "`" + Arity(next) : string.Empty);
        if (model.Compilation.GetTypeByMetadataName(metadata) is null)
        {
            return null;
        }

        var edit = Edit.Replacing(inner, rask.WithoutTrivia(), "Use 'Rask." + now + "'");
        return string.Equals(now, written, StringComparison.Ordinal) ? edit : edit.AlsoRenaming(next.Identifier, now);
    }

    // Whether the file imports `ns` itself, beside the directive being looked at.
    private static bool ImportedHere(UsingDirectiveSyntax directive, string ns) =>
        directive.Parent is { } holder &&
        holder.ChildNodes().OfType<UsingDirectiveSyntax>().Any(u => u != directive && u.Alias is null && u.StaticKeyword.RawKind == 0 &&
                                                                     u.Name is { } name && string.Equals(Plain(name), ns, StringComparison.Ordinal));

    // The part before `.Name` in `Rask.Name`, as a type name or as an expression.
    private static ExpressionSyntax? Left(SimpleNameSyntax name) =>
        name.Parent switch
        {
            QualifiedNameSyntax qualified when qualified.Right == name => qualified.Left,
            MemberAccessExpressionSyntax access when access.Name == name => access.Expression,
            _ => null,
        };

    private static SimpleNameSyntax? Rightmost(SyntaxNode node) =>
        node switch
        {
            QualifiedNameSyntax qualified => qualified.Right,
            MemberAccessExpressionSyntax access => access.Name,
            AliasQualifiedNameSyntax alias => alias.Name,
            SimpleNameSyntax simple => simple,
            _ => null,
        };

    // A name as written, without `global::` and spaces: `global::Rask . Cqrs` is `Rask.Cqrs`.
    private static string Plain(SyntaxNode node)
    {
        var text = string.Concat(node.ToString().Where(static c => !char.IsWhiteSpace(c)));
        return text.StartsWith(Global, StringComparison.Ordinal) ? text.Substring(Global.Length) : text;
    }

    // Whether a global using of the project imports `ns` into every file — a package's `<Using>`, as Rask.Jobs ships one.
    private static bool ImportedEverywhere(Compilation compilation, string ns, CancellationToken cancellationToken) =>
        compilation.SyntaxTrees
            .Select(tree => tree.GetRoot(cancellationToken))
            .OfType<CompilationUnitSyntax>()
            .SelectMany(static unit => unit.Usings)
            .Any(u => u.GlobalKeyword.RawKind != 0 && u.Alias is null && u.StaticKeyword.RawKind == 0 &&
                      u.Name is { } name && string.Equals(Plain(name), ns, StringComparison.Ordinal));

    // Plain classes, not records: netstandard2.0 has no IsExternalInit for a record's init accessors.
    private sealed class Rename(string old, string @new, string ns)
    {
        public string Old { get; } = old;

        public string New { get; } = @new;

        public string Namespace { get; } = ns;
    }

    private sealed class Edit
    {
        private Edit(string title, UsingDirectiveSyntax? drop, KeyValuePair<SyntaxNode, SyntaxNode>? replace, TextSpan span)
        {
            Title = title;
            Drop = drop;
            Replace = replace;
            Span = span;
        }

        public string Title { get; }

        public UsingDirectiveSyntax? Drop { get; }

        public KeyValuePair<SyntaxNode, SyntaxNode>? Replace { get; }

        public List<KeyValuePair<SyntaxToken, string>> Renames { get; } = [];

        // Where the edit is, to leave out an edit inside a `using` another edit drops.
        public TextSpan Span { get; }

        public static Edit Renaming(SyntaxToken token, string newText, string title)
        {
            var edit = new Edit(title, null, null, token.Span);
            edit.Renames.Add(new KeyValuePair<SyntaxToken, string>(token, newText));
            return edit;
        }

        public static Edit Dropping(UsingDirectiveSyntax directive, string title) => new(title, directive, null, directive.Span);

        public static Edit Replacing(SyntaxNode node, SyntaxNode with, string title) =>
            new(title, null, new KeyValuePair<SyntaxNode, SyntaxNode>(node, with), node.Span);

        public Edit AlsoRenaming(SyntaxToken token, string newText)
        {
            Renames.Add(new KeyValuePair<SyntaxToken, string>(token, newText));
            return this;
        }
    }
}
