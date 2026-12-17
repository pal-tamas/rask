using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     <c>using Rask.Cqrs;</c>, <c>Rask.Cqrs.IEvent</c> — the namespace of the retired package, whose types are in
///     <c>Rask</c> now (and <c>DurableEvent</c> in <c>Rask.Outbox</c>).
/// </summary>
/// <remarks>
///     Matched on the <c>Cqrs</c> of <c>Rask.Cqrs</c> once it binds to nothing. The compiler's CS0234 beside it is what the
///     renamed-API quick-fix answers: a <c>using</c> comes out (every Rask app imports <c>Rask</c>), a qualified name loses
///     the <c>Cqrs</c>.
/// </remarks>
internal sealed class CqrsNamespaceShape : IRetiredCqrsShape
{
    /// <summary>This shape's <see cref="IRetiredCqrsShape.Name" />.</summary>
    internal const string ShapeName = "CqrsNamespace";

    // Where Rask.Cqrs' types went: Rask, and Rask.Outbox for DurableEvent.
    private static readonly string[] MovedNamespaces = ["Rask", "Rask.Outbox"];

    public string Name => ShapeName;

    public SyntaxKind Kind => SyntaxKind.IdentifierName;

    public (Location Location, string Message)? Match(SyntaxNodeAnalysisContext context)
    {
        var name = (IdentifierNameSyntax)context.Node;
        if (name.Identifier.ValueText is not "Cqrs" ||
            Left(name) is not { } left ||
            left.ToString().Replace(" ", string.Empty) is not ("Rask" or "global::Rask") ||
            context.SemanticModel.GetSymbolInfo(name, context.CancellationToken).Symbol is not null)
        {
            return null;
        }

        if (name.FirstAncestorOrSelf<UsingDirectiveSyntax>() is { Alias: null, StaticKeyword.RawKind: 0 } directive &&
            directive.Name == name.Parent)
        {
            return (name.GetLocation(), "Rask.Cqrs is retired: its events are in the namespace Rask, which every Rask app imports — delete the using");
        }

        // A type it named: reported only when Rask has it now, so a retired type (ICommandHandler) is its own shape's.
        if (Next(name) is not { } next || MovedTo(context.SemanticModel.Compilation, next) is not { } moved)
        {
            return null;
        }

        return (name.GetLocation(), $"Rask.Cqrs is retired: write {moved}, not Rask.Cqrs.{next.Identifier.ValueText}");
    }

    // The name after `Rask.Cqrs.`: `IEvent` of `Rask.Cqrs.IEvent`, `IEventHandler<T>` of `Rask.Cqrs.IEventHandler<T>`.
    private static SimpleNameSyntax? Next(IdentifierNameSyntax name) =>
        name.Parent switch
        {
            QualifiedNameSyntax { Parent: QualifiedNameSyntax outer } qualified when outer.Left == qualified => outer.Right,
            MemberAccessExpressionSyntax { Parent: MemberAccessExpressionSyntax outer } access when outer.Expression == access => outer.Name,
            _ => null,
        };

    // Where a type of Rask.Cqrs is now, by the name it has now: Rask.IEvents for IDispatcher, Rask.Outbox.DurableEvent.
    private static string? MovedTo(Compilation compilation, SimpleNameSyntax next)
    {
        var written = next.Identifier.ValueText;
        var now = RenamedEventNameShape.NowOf(written) ?? written;
        var arity = next is GenericNameSyntax generic ? "`" + generic.TypeArgumentList.Arguments.Count : string.Empty;
        return MovedNamespaces
            .Where(ns => compilation.GetTypeByMetadataName(ns + "." + now + arity) is not null)
            .Select(ns => ns + "." + now)
            .FirstOrDefault();
    }

    private static ExpressionSyntax? Left(IdentifierNameSyntax name) =>
        name.Parent switch
        {
            QualifiedNameSyntax qualified when qualified.Right == name => qualified.Left,
            MemberAccessExpressionSyntax access when access.Name == name => access.Expression,
            _ => null,
        };
}
