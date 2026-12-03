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

namespace Rask.Generators.CodeFixes;

/// <summary>
///     A name Rask renamed before 1.0, put right where an app's code no longer compiles: <c>FromWall</c> is
///     <c>FromLocal</c>, <c>WallIn</c> <c>LocalIn</c>, an Excel cell's <c>WallClock</c> its <c>Local</c>,
///     <c>Jobs.Refuse</c> <c>Jobs.Fail</c>, <c>IJobs.Add</c>/<c>AddUnlessWaiting</c> <c>Enqueue</c>/<c>EnqueueUnlessWaiting</c>,
///     <c>.Noticed(…)</c> <c>.Shown(…)</c>; the namespaces <c>Rask.Background</c>, <c>Rask.Querying</c>,
///     <c>Rask.Workbooks</c> and <c>Rask.Printing</c> are <c>Rask.Jobs</c>, <c>Rask.Query</c>, <c>Rask.Xlsx</c> and
///     <c>Rask.Pdf</c>, and the outbox's test types
///     moved from <c>Rask.Cqrs</c> to <c>Rask.Outbox</c>.
/// </summary>
/// <remarks>
///     The compiler's own errors are what it answers — CS0117 and CS1061 for a member, CS0234 for a namespace — so it needs
///     no analyzer, and offers a rename only where the receiver is Rask's type and has the new name. A <c>using</c> of an
///     old namespace the project already imports for every file (a package's global using) is taken out instead. Fix all
///     puts a whole document, project or solution right in one pass.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RenamedApiCodeFixProvider))]
[Shared]
public sealed class RenamedApiCodeFixProvider : CodeFixProvider
{
    private const string MissingStatic = "CS0117";
    private const string MissingMember = "CS1061";
    private const string MissingInNamespace = "CS0234";
    private const string EquivalenceKey = "Rask_RenamedApi";
    private const string Global = "global::";

    private static readonly SyntaxAnnotation Dropped = new("RaskRenamedApi.Dropped");

    // A member renamed: its old name, its new one, and the namespace of the type it is declared (or inherited) on.
    private static readonly Rename[] Members =
    [
        new("FromWall", "FromLocal", "Rask.Values"),
        new("WallIn", "LocalIn", "Rask.Values"),
        new("WallClock", "Local", "Rask.Xlsx"),
        new("Refuse", "Fail", "Rask.Jobs"),
        new("Add", "Enqueue", "Rask.Jobs"),
        new("AddUnlessWaiting", "EnqueueUnlessWaiting", "Rask.Jobs"),
        new("Noticed", "Shown", "Rask.Jobs"),
    ];

    // A namespace under Rask renamed after its package.
    private static readonly Rename[] Namespaces =
    [
        new("Background", "Jobs", "Rask"),
        new("Querying", "Query", "Rask"),
        new("Workbooks", "Xlsx", "Rask"),
        new("Printing", "Pdf", "Rask"),
    ];

    // The outbox's test types, moved from Rask.Cqrs to Rask.Outbox.
    private static readonly string[] OutboxTypes = ["Outbox", "OutboxFake", "OutboxFakes"];

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = [MissingStatic, MissingMember, MissingInNamespace];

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
        var renames = new Dictionary<SyntaxToken, string>();
        foreach (var edit in edits.Where(e => e.Drop is null && !drops.Any(d => d.Span.Contains(e.Token.Span))))
        {
            renames[edit.Token] = edit.NewText;
        }

        if (drops.Count == 0 && renames.Count == 0)
        {
            return document;
        }

        var changed = root.ReplaceSyntax(
            drops,
            static (_, rewritten) => rewritten.WithAdditionalAnnotations(Dropped),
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
        return string.Equals(diagnostic.Id, MissingInNamespace, StringComparison.Ordinal)
            ? NamespaceEdit(model, node, cancellationToken)
            : MemberEdit(model, node, cancellationToken);
    }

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
            !IsIn(type, rename.Namespace) ||
            model.LookupSymbols(name.SpanStart, type, rename.New, includeReducedExtensionMethods: true).IsEmpty)
        {
            return null;
        }

        return new Edit(name.Identifier, rename.New, null, "Rename '" + rename.Old + "' to '" + rename.New + "'");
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

    // `Rask.Background` → `Rask.Jobs`, `Rask.Cqrs.OutboxFake` → `Rask.Outbox.OutboxFake`; a `using` of an old namespace
    // the project imports globally under its new name comes out instead.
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
                    return new Edit(name.Identifier, rename.New, directive, "Remove 'using Rask." + rename.Old + ";': " + renamed + " is imported everywhere");
                }

                return new Edit(name.Identifier, rename.New, null, "Use the namespace '" + renamed + "'");
            }

            if (string.Equals(leftText, "Rask.Cqrs", StringComparison.Ordinal) &&
                OutboxTypes.Contains(segment, StringComparer.Ordinal) &&
                Rightmost(left) is { } cqrs)
            {
                return new Edit(cqrs.Identifier, "Outbox", null, "Use 'Rask.Outbox." + segment + "'");
            }
        }

        return null;
    }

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

    private sealed class Edit(SyntaxToken token, string newText, UsingDirectiveSyntax? drop, string title)
    {
        public SyntaxToken Token { get; } = token;

        public string NewText { get; } = newText;

        public UsingDirectiveSyntax? Drop { get; } = drop;

        public string Title { get; } = title;
    }
}
