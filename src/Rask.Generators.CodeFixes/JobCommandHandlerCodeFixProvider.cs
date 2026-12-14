using System.Collections.Immutable;
using System.Composition;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK349, a job handled as a command: <c>ICommandHandler&lt;SendReceipt&gt;</c> becomes
///     <c>IJobHandler&lt;SendReceipt&gt;</c>, and <c>ICommandHandler&lt;AtPump, bool&gt;</c> becomes
///     <c>IJobHandler&lt;AtPump, bool&gt;</c>. The handler's <c>Handle</c> already has the shape <c>IJobHandler</c> asks
///     for; <c>using Rask.Jobs;</c> is added when <c>IJobHandler</c> does not bind where it is written.
/// </summary>
/// <remarks>Offered for this one shape of RASK349; a later retired shape brings its own rewrite.</remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(JobCommandHandlerCodeFixProvider))]
[Shared]
public sealed class JobCommandHandlerCodeFixProvider : RaskCodeFixProvider<SimpleBaseTypeSyntax>
{
    private const string JobsNamespace = "Rask.Jobs";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ImmutableArray.Create("RASK349");

    protected override string Title => "Handle the job with IJobHandler";

    protected override string EquivalenceKey => "RASK349_JobHandler";

    // The analyzer names the shape that fired; this fix rewrites only a job handled as a command.
    protected override Task<bool> CanFixAsync(CodeFixContext context, SimpleBaseTypeSyntax node) =>
        Task.FromResult(
            context.Diagnostics[0].Properties.TryGetValue("Shape", out var shape) &&
            string.Equals(shape, "JobCommandHandler", System.StringComparison.Ordinal) &&
            Generic(node.Type) is not null);

    protected override async Task<Document> FixAsync(Document document, SimpleBaseTypeSyntax node, CancellationToken cancellationToken)
    {
        if (Generic(node.Type) is not { } generic ||
            await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not CompilationUnitSyntax root)
        {
            return document;
        }

        // Qualified, it stays qualified — in the namespace that now holds it; bare, it stays bare.
        var written = node.Type is GenericNameSyntax
            ? "IJobHandler" + generic.TypeArgumentList
            : JobsNamespace + ".IJobHandler" + generic.TypeArgumentList;
        var replacement = SyntaxFactory.ParseTypeName(written).WithTriviaFrom(node.Type);
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        var binds = node.Type is not GenericNameSyntax || Binds(model, node.SpanStart, replacement);

        var rewritten = root.ReplaceNode(node.Type, replacement);
        return document.WithSyntaxRoot(binds ? rewritten : UsingDirectives.With(rewritten, JobsNamespace));
    }

    // Whether the bare IJobHandler<…> binds to Rask.Jobs' where the base list is written: a using of this file, or a global one.
    private static bool Binds(SemanticModel? model, int position, TypeSyntax type) =>
        model?.GetSpeculativeTypeInfo(position, type, SpeculativeBindingOption.BindAsTypeOrNamespace).Type is INamedTypeSymbol found &&
        found.TypeKind != TypeKind.Error &&
        string.Equals(found.ContainingNamespace?.ToDisplayString(), JobsNamespace, System.StringComparison.Ordinal);

    private static GenericNameSyntax? Generic(TypeSyntax type) => type switch
    {
        GenericNameSyntax generic => generic,
        QualifiedNameSyntax { Right: GenericNameSyntax right } => right,
        AliasQualifiedNameSyntax { Name: GenericNameSyntax aliased } => aliased,
        _ => null,
    };
}
