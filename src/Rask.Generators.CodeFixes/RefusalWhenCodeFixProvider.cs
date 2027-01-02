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
///     RASK373 — <c>if (cond) throw new X();</c> becomes <c>Conflict.When(cond, Texts.Y);</c> (or
///     <c>UnprocessableContent.When(cond, () =&gt; field, Texts.Y);</c>), and <c>X</c> is deleted once nothing uses it.
/// </summary>
/// <remarks>
///     A class the solution uses as a type — a <c>catch (X)</c>, a test's <c>Assert.Throws&lt;X&gt;</c> — is not rewritten:
///     the call would no longer throw it. A class still created elsewhere (<c>x ?? throw new X()</c>) or named in a
///     documentation comment is rewritten and kept. A file left with no type is deleted. Fix all works over a document, a
///     project or the solution, deleting each class the rewrites leave unused.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RefusalWhenCodeFixProvider))]
[Shared]
public sealed class RefusalWhenCodeFixProvider : CodeFixProvider
{
    private const string Id = "RASK373";

    // The analyzer's property names and values, restated: this assembly does not reference it.
    private const string ShapeProperty = "Shape";
    private const string FieldProperty = "Field";
    private const string FieldShape = "UnprocessableContent";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = [Id];

    public override FixAllProvider GetFixAllProvider() => new WhenAll();

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var solution = context.Document.Project.Solution;
        foreach (var diagnostic in context.Diagnostics)
        {
            if (await RewriteOfAsync(solution, diagnostic, new Dictionary<INamedTypeSymbol, bool>(SymbolEqualityComparer.Default), context.CancellationToken)
                    .ConfigureAwait(false) is not { } rewrite)
            {
                continue;
            }

            var shape = diagnostic.Properties.TryGetValue(ShapeProperty, out var said) ? said : null;
            context.RegisterCodeFix(
                CodeAction.Create("Call " + shape + ".When and delete '" + rewrite.Refusal.Name + "' once unused",
                    ct => FixAsync(solution, [diagnostic], ct), Id),
                diagnostic);
        }
    }

    private static async Task<Solution> FixAsync(Solution solution, IEnumerable<Diagnostic> diagnostics, CancellationToken cancellationToken)
    {
        var fixable = new Dictionary<INamedTypeSymbol, bool>(SymbolEqualityComparer.Default);
        var rewrites = new List<Rewrite>();
        foreach (var diagnostic in diagnostics.Where(static d => string.Equals(d.Id, Id, StringComparison.Ordinal)))
        {
            if (await RewriteOfAsync(solution, diagnostic, fixable, cancellationToken).ConfigureAwait(false) is { } rewrite)
            {
                rewrites.Add(rewrite);
            }
        }

        var changed = solution;
        foreach (var inDocument in rewrites.GroupBy(static r => r.Document))
        {
            var document = changed.GetDocument(inDocument.Key)!;
            var root = (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false))!;
            var calls = inDocument.GroupBy(static r => r.Statement).ToDictionary(static g => (SyntaxNode)g.Key, static g => g.First().Call);
            changed = changed.WithDocumentSyntaxRoot(inDocument.Key, root.ReplaceNodes(calls.Keys, (original, _) => calls[original]));
        }

        var refusals = rewrites
            .GroupBy(static r => r.Refusal, SymbolEqualityComparer.Default)
            .Select(static g => g.First());
        return await RefusalClasses.DeleteUnusedAsync(changed, refusals.Select(static r => (r.Refusal, Document: r.RefusalDocument)), cancellationToken)
            .ConfigureAwait(false);
    }

    // The call that replaces the if, or null when the class may not be rewritten (it is used as a type somewhere).
    private static async Task<Rewrite?> RewriteOfAsync(
        Solution solution, Diagnostic diagnostic, Dictionary<INamedTypeSymbol, bool> fixable, CancellationToken cancellationToken)
    {
        if (solution.GetDocument(diagnostic.Location.SourceTree) is not { } document ||
            await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root ||
            root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true).FirstAncestorOrSelf<IfStatementSyntax>() is not { } statement ||
            (statement.Statement is BlockSyntax { Statements.Count: 1 } block ? block.Statements[0] : statement.Statement) is not ThrowStatementSyntax { Expression: ObjectCreationExpressionSyntax created } ||
            await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is not { } model ||
            model.GetSymbolInfo(created.Type, cancellationToken).Symbol is not INamedTypeSymbol refusal ||
            refusal.DeclaringSyntaxReferences.Length != 1 ||
            solution.GetDocument(refusal.DeclaringSyntaxReferences[0].SyntaxTree) is not { } declaring)
        {
            return null;
        }

        var declared = refusal.DeclaringSyntaxReferences[0];
        if (!fixable.TryGetValue(refusal, out var may))
        {
            may = await RefusalClasses.IsOnlyCreatedAsync(refusal, solution, cancellationToken).ConfigureAwait(false);
            fixable[refusal] = may;
        }

        var sentence = await RefusalClasses.SentenceAsync(declaring, declared, cancellationToken).ConfigureAwait(false);
        if (!may || sentence is null)
        {
            return null;
        }

        var shape = diagnostic.Properties.TryGetValue(ShapeProperty, out var said) ? said : null;
        var field = diagnostic.Properties.TryGetValue(FieldProperty, out var named) ? named : null;
        var arguments = new List<ArgumentSyntax> { SyntaxFactory.Argument(statement.Condition.WithoutTrivia()) };
        if (string.Equals(shape, FieldShape, StringComparison.Ordinal))
        {
            if (field is null)
            {
                return null;
            }

            arguments.Add(SyntaxFactory.Argument(SyntaxFactory.ParseExpression("() => " + field)));
        }

        arguments.Add(SyntaxFactory.Argument(sentence));
        var comma = SyntaxFactory.Token(SyntaxKind.CommaToken).WithTrailingTrivia(SyntaxFactory.Space);
        var call = SyntaxFactory.ExpressionStatement(
                SyntaxFactory.InvocationExpression(
                    SyntaxFactory.MemberAccessExpression(
                        SyntaxKind.SimpleMemberAccessExpression,
                        SyntaxFactory.IdentifierName(string.Equals(shape, FieldShape, StringComparison.Ordinal) ? FieldShape : "Conflict"),
                        SyntaxFactory.IdentifierName("When")),
                    SyntaxFactory.ArgumentList(SyntaxFactory.SeparatedList(arguments, Enumerable.Repeat(comma, arguments.Count - 1)))))
            .WithLeadingTrivia(statement.GetLeadingTrivia())
            .WithTrailingTrivia(statement.GetTrailingTrivia());
        return new Rewrite(document.Id, statement, call, refusal, declaring.Id);
    }

    // A plain class, not a record: netstandard2.0 has no IsExternalInit for a record's init accessors.
    private sealed class Rewrite(
        DocumentId document,
        IfStatementSyntax statement,
        ExpressionStatementSyntax call,
        INamedTypeSymbol refusal,
        DocumentId refusalDocument)
    {
        public DocumentId Document { get; } = document;

        public IfStatementSyntax Statement { get; } = statement;

        public ExpressionStatementSyntax Call { get; } = call;

        public INamedTypeSymbol Refusal { get; } = refusal;

        public DocumentId RefusalDocument { get; } = refusalDocument;
    }

    private sealed class WhenAll : FixAllProvider
    {
        public override IEnumerable<FixAllScope> GetSupportedFixAllScopes() =>
            [FixAllScope.Document, FixAllScope.Project, FixAllScope.Solution];

        public override async Task<CodeAction?> GetFixAsync(FixAllContext fixAllContext)
        {
            var diagnostics = new List<Diagnostic>();
            switch (fixAllContext.Scope)
            {
                case FixAllScope.Document when fixAllContext.Document is { } document:
                    diagnostics.AddRange(await fixAllContext.GetDocumentDiagnosticsAsync(document).ConfigureAwait(false));
                    break;
                case FixAllScope.Project:
                    diagnostics.AddRange(await fixAllContext.GetAllDiagnosticsAsync(fixAllContext.Project).ConfigureAwait(false));
                    break;
                default:
                    foreach (var project in fixAllContext.Solution.Projects)
                    {
                        diagnostics.AddRange(await fixAllContext.GetAllDiagnosticsAsync(project).ConfigureAwait(false));
                    }

                    break;
            }

            var solution = fixAllContext.Solution;
            return CodeAction.Create(
                "Call Conflict.When / UnprocessableContent.When and delete the classes left unused",
                ct => FixAsync(solution, diagnostics, ct),
                fixAllContext.CodeActionEquivalenceKey);
        }
    }
}
