using System.Collections.Immutable;
using System.Composition;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK199 — a member CS8618 is suppressed on (an aggregate's or an entity's, EF Core materialized, every factory
///     setting it) loses its <c>= null!</c>: <c>public ChipValidity Valid { get; private set; } = null!;</c> →
///     <c>public ChipValidity Valid { get; private set; }</c>. Fix all supported.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(NullForgivenInitializerCodeFixProvider))]
[Shared]
public sealed class NullForgivenInitializerCodeFixProvider : RaskCodeFixProvider<PropertyDeclarationSyntax>
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK199"];

    protected override string Title => "Remove '= null!'";

    protected override string EquivalenceKey => "RASK199_Remove";

    protected override Task<bool> CanFixAsync(CodeFixContext context, PropertyDeclarationSyntax node) =>
        Task.FromResult(node.Initializer is not null &&
                        context.Diagnostics[0].Properties.TryGetValue("Fix", out var fix) &&
                        string.Equals(fix, "Remove", System.StringComparison.Ordinal));

    protected override Task<Document> FixAsync(Document document, PropertyDeclarationSyntax node, CancellationToken cancellationToken) =>
        ReplaceNodeAsync(document, node, PropertyInitializer.Removed(node), cancellationToken);
}
