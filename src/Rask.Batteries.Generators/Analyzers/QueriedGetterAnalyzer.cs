using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK297 — a query reads a getter whose body no query can hold: <c>Where(f =&gt; f.Display)</c> with
///     <c>public string Display =&gt; Format(Number);</c>.
/// </summary>
/// <remarks>
///     <para>
///         A query reads an expression-bodied getter as its body (<c>Rask.Data.QueriedGetters</c>), so the body must be one
///         a database can run: a method of the app, a field, a pattern or a block body is not. Said where the query reads
///         the getter, naming the getter and the part of its body — on the entity in a query of LINQ, EF Core or
///         Rask.Data (a filtered index's <c>Where</c> too), and on its read face, which carries no such getter, wherever
///         it is read.
///     </para>
///     <para>
///         Conservative: only a body the generator refuses is reported, so a getter that is read as its body never is.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class QueriedGetterAnalyzer : DiagnosticAnalyzer
{
    private const string ReadModel = "Rask.Data.IReadModel";

    /// <summary>RASK297: A query reads a getter whose body no query can hold.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// using Microsoft.EntityFrameworkCore;
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public decimal Price { get; private set; }
    ///
    ///     public bool Cheap => IsBelow(Price, 10m);
    ///
    ///     private static bool IsBelow(decimal price, decimal limit) => price < limit;
    /// }
    ///
    /// public static class Shelf
    /// {
    ///     public static Task<List<Product>> Cheap(DbContext db) => db.Set<Product>().Where(p => p.Cheap).ToListAsync();   // RASK297
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// using Microsoft.EntityFrameworkCore;
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public decimal Price { get; private set; }
    ///
    ///     public bool Cheap => Price < 10m;
    /// }
    ///
    /// public static class Shelf
    /// {
    ///     public static Task<List<Product>> Cheap(DbContext db) => db.Set<Product>().Where(p => p.Cheap).ToListAsync();
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask297 = new(
        "RASK297",
        "A query reads a getter whose body no query can hold",
        "'{0}' cannot be read in a query: {1}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A query reads an expression-bodied getter of an entity as its body — Where(f => f.Counts) is the "
                     + "comparisons Counts is written as — and so does the getter's read face. A body that calls a method of "
                     + "the app, reads a field, tests a pattern or is a block is one no database runs: the query would fail "
                     + "when it runs, and the read face has no such getter. Write the body from the row's columns, its "
                     + "children and LINQ over them, or read the getter after the rows are loaded.",
        helpLinkUri: DiagnosticHelp.Link("RASK297"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask297);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName("Rask.Data.IEntity") is not null)
            {
                // Over what the compiler has bound already; a read that binds to nothing is asked about only when a getter with a body has its name.
                start.RegisterOperationAction(Analyze, OperationKind.PropertyReference);
                var written = new Lazy<HashSet<string>>(() => WrittenGetters(start.Compilation));
                start.RegisterSyntaxNodeAction(c => AnalyzeUnbound(c, written), SyntaxKind.SimpleMemberAccessExpression);
            }
        });
    }

    private static void Analyze(OperationAnalysisContext context)
    {
        if (context.Operation is not IPropertyReferenceOperation { Property: { ContainingType: { } owner } property, SemanticModel: { } model } read ||
            read.Syntax is not MemberAccessExpressionSyntax access ||
            !AggregateShape.IsEntity(owner) ||
            !InQuery(access, model, context.CancellationToken))
        {
            return;
        }

        Report(
            context.ReportDiagnostic, access, property,
            model.GetTypeInfo(access.Expression, context.CancellationToken).Type as INamedTypeSymbol ?? owner, model.Compilation, context.CancellationToken);
    }

    private static void AnalyzeUnbound(SyntaxNodeAnalysisContext context, Lazy<HashSet<string>> written)
    {
        var access = (MemberAccessExpressionSyntax)context.Node;
        if (!written.Value.Contains(access.Name.Identifier.ValueText) ||
            context.SemanticModel.GetSymbolInfo(access, context.CancellationToken).Symbol is not null ||
            OnReadFace(access, context.SemanticModel, context.CancellationToken) is not ({ } entity, { } property))
        {
            return;
        }

        Report(context.ReportDiagnostic, access, property, entity, context.Compilation, context.CancellationToken);
    }

    private static void Report(
        Action<Diagnostic> report, MemberAccessExpressionSyntax access, IPropertySymbol property, INamedTypeSymbol entity, Compilation compilation, CancellationToken token)
    {
        if (QueriedGetterBody.Unqueryable(property, entity, compilation, token) is { } problem)
        {
            report(Diagnostic.Create(Rask297, access.Name.GetLocation(), property.Name, problem));
        }
    }

    // By the syntax alone: the names of the getters this compilation writes a body for.
    private static HashSet<string> WrittenGetters(Compilation compilation) =>
        new(
            compilation.SyntaxTrees.SelectMany(static tree => tree.GetRoot().DescendantNodes(static node => node is not (BaseMethodDeclarationSyntax or StatementSyntax)))
                .OfType<PropertyDeclarationSyntax>()
                .Where(static property => property.ExpressionBody is not null || property.AccessorList?.Accessors.Any(static a => a.Body is not null || a.ExpressionBody is not null) == true)
                .Select(static property => property.Identifier.ValueText),
            StringComparer.Ordinal);

    // `row.Display` on a read face, which carries no getter a query cannot hold: the entity's getter of that name. The
    // read does not bind, so the compiler's guess at a lambda's row may be another face (an overload it tried): the rows
    // of the query the lambda is handed to are asked first.
    private static (INamedTypeSymbol? Entity, IPropertySymbol? Property) OnReadFace(
        MemberAccessExpressionSyntax access, SemanticModel model, CancellationToken token)
    {
        var name = access.Name.Identifier.ValueText;
        foreach (var candidate in new[] { RowsOfQuery(access, model, token), model.GetTypeInfo(access.Expression, token).Type })
        {
            if (candidate is INamedTypeSymbol face && IsReadFace(face) && EntityOf(face) is { } entity &&
                GetterOf(entity, name) is { } property)
            {
                return (entity, property);
            }
        }

        return (null, null);
    }

    private static bool IsReadFace(INamedTypeSymbol type) =>
        type.AllInterfaces.Any(static i => string.Equals(i.ToDisplayString(), ReadModel, StringComparison.Ordinal));

    // `q.Where(f => f.Display …)`: the rows q holds, when `f` is the lambda's own parameter.
    private static ITypeSymbol? RowsOfQuery(MemberAccessExpressionSyntax access, SemanticModel model, CancellationToken token)
    {
        if (access.Expression is not IdentifierNameSyntax row ||
            access.Ancestors().OfType<LambdaExpressionSyntax>().FirstOrDefault(lambda => Declares(lambda, row.Identifier.ValueText)) is not
            { Parent: ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax call } } } ||
            model.GetTypeInfo(call.Expression, token).Type is not { } source)
        {
            return null;
        }

        return source is INamedTypeSymbol { TypeArguments.Length: 1 } named && IsSequence(named)
            ? named.TypeArguments[0]
            : source.AllInterfaces.FirstOrDefault(IsSequence)?.TypeArguments[0];
    }

    private static bool Declares(LambdaExpressionSyntax lambda, string name) => lambda switch
    {
        SimpleLambdaExpressionSyntax simple => string.Equals(simple.Parameter.Identifier.ValueText, name, StringComparison.Ordinal),
        ParenthesizedLambdaExpressionSyntax parenthesized => parenthesized.ParameterList.Parameters.Any(p =>
            string.Equals(p.Identifier.ValueText, name, StringComparison.Ordinal)),
        _ => false,
    };

    private static bool IsSequence(INamedTypeSymbol type) =>
        type is { Name: "IEnumerable" or "IQueryable", TypeArguments.Length: 1 } &&
        type.ContainingNamespace?.ToDisplayString() is "System.Collections.Generic" or "System.Linq";

    private static IPropertySymbol? GetterOf(INamedTypeSymbol entity, string name)
    {
        for (var type = entity; type is not null; type = type.BaseType)
        {
            if (type.GetMembers(name).OfType<IPropertySymbol>().FirstOrDefault() is { } property)
            {
                return property;
            }
        }

        return null;
    }

    // The entity whose face this is: beside it in its namespace, or nested in a type there.
    private static INamedTypeSymbol? EntityOf(INamedTypeSymbol face) =>
        face.ContainingNamespace.GetTypeMembers()
            .SelectMany(static t => new[] { t }.Concat(t.GetTypeMembers()))
            .FirstOrDefault(t => AggregateShape.IsEntity(t) && string.Equals(ReadFaceName.Of(t), face.Name, StringComparison.Ordinal));

    // Inside a lambda the compiler turns into an expression tree, handed to a query: LINQ's, EF Core's or Rask.Data's —
    // never a selector of a form or a table column, which reads the getter as C# does.
    private static bool InQuery(SyntaxNode node, SemanticModel model, CancellationToken token) =>
        node.Ancestors().OfType<LambdaExpressionSyntax>().Any(lambda =>
            model.GetTypeInfo(lambda, token).ConvertedType is INamedTypeSymbol { Name: "Expression", TypeArguments.Length: 1 } type &&
            string.Equals(type.ContainingNamespace?.ToDisplayString(), "System.Linq.Expressions", StringComparison.Ordinal) &&
            lambda.Parent is ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax call } &&
            model.GetSymbolInfo(call, token).Symbol is IMethodSymbol method &&
            IsQuery(method.ContainingNamespace?.ToDisplayString()));

    // EF Core's model builder (Microsoft.EntityFrameworkCore.Metadata.Builders: Ignore, Property, HasIndex …) names a
    // member and never runs it: `b.Ignore(p => p.FirstDay)` of a computed getter is no query.
    private static bool IsQuery(string? space) =>
        space is not null &&
        !space.StartsWith("Microsoft.EntityFrameworkCore.Metadata", StringComparison.Ordinal) &&
        (space.StartsWith("System.Linq", StringComparison.Ordinal) ||
         space.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) ||
         string.Equals(space, "Rask.Data", StringComparison.Ordinal));
}
