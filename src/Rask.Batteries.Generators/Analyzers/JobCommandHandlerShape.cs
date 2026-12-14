using System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     <c>class SendReceiptHandler : ICommandHandler&lt;SendReceipt&gt;</c> where <c>SendReceipt</c> is a job: a job is no
///     command any more, and the processor runs only its <c>IJobHandler&lt;SendReceipt&gt;</c>. The same for
///     <c>ICommandHandler&lt;TJob, TResult&gt;</c> → <c>IJobHandler&lt;TJob, TResult&gt;</c>.
/// </summary>
/// <remarks>
///     Reported beside the compiler's CS0311 (a job does not meet <c>ICommandHandler</c>'s constraint), so the build names
///     the fix. Matched while <c>ICommandHandler</c> binds to Rask.Cqrs' — and by name once it binds to nothing.
/// </remarks>
internal sealed class JobCommandHandlerShape : RetiredCqrsShape
{
    /// <summary>This shape's <see cref="RetiredCqrsShape.Name" />.</summary>
    internal const string ShapeName = "JobCommandHandler";

    /// <summary>The retired base's name.</summary>
    internal const string RetiredName = "ICommandHandler";

    /// <summary>What replaces it.</summary>
    internal const string Replacement = "IJobHandler";

    public override string Name => ShapeName;

    public override SyntaxKind Kind => SyntaxKind.SimpleBaseType;

    public override (Location Location, string Message)? Match(SyntaxNodeAnalysisContext context)
    {
        var written = ((SimpleBaseTypeSyntax)context.Node).Type;
        if (Generic(written) is not { } generic ||
            !string.Equals(generic.Identifier.ValueText, RetiredName, StringComparison.Ordinal) ||
            generic.TypeArgumentList.Arguments.Count is not (1 or 2))
        {
            return null;
        }

        if (context.SemanticModel.GetTypeInfo(written, context.CancellationToken).Type is not INamedTypeSymbol bound ||
            (bound.TypeKind != TypeKind.Error &&
             !string.Equals(bound.ContainingNamespace?.ToDisplayString(), "Rask.Cqrs", StringComparison.Ordinal)))
        {
            return null;
        }

        var job = context.SemanticModel.GetTypeInfo(generic.TypeArgumentList.Arguments[0], context.CancellationToken).Type;
        if (job is null || !CqrsDispatchGenerator.IsJob(job))
        {
            return null;
        }

        var handler = written.FirstAncestorOrSelf<BaseTypeDeclarationSyntax>()?.Identifier.ValueText ?? "This class";
        var replacement = Replacement + generic.TypeArgumentList;
        return (written.GetLocation(),
            $"'{handler}' handles the job '{job.Name}' as an {RetiredName}, which no longer runs a job — write '{replacement}' instead");
    }

    /// <summary>The generic name a base type is written as — <c>ICommandHandler&lt;T&gt;</c> or <c>Rask.Cqrs.ICommandHandler&lt;T&gt;</c>.</summary>
    internal static GenericNameSyntax? Generic(TypeSyntax type) => type switch
    {
        GenericNameSyntax generic => generic,
        QualifiedNameSyntax { Right: GenericNameSyntax right } => right,
        AliasQualifiedNameSyntax { Name: GenericNameSyntax aliased } => aliased,
        _ => null,
    };
}
