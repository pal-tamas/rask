using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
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
                start.RegisterSyntaxNodeAction(Analyze, SyntaxKind.SimpleMemberAccessExpression);
            }
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var access = (MemberAccessExpressionSyntax)context.Node;
        var model = context.SemanticModel;
        var token = context.CancellationToken;

        (INamedTypeSymbol? Entity, IPropertySymbol? Property) read = model.GetSymbolInfo(access, token).Symbol switch
        {
            IPropertySymbol getter when getter.ContainingType is { } owner && AggregateShape.IsEntity(owner) && InQuery(access, model, token) =>
                (model.GetTypeInfo(access.Expression, token).Type as INamedTypeSymbol ?? owner, getter),
            null => OnReadFace(access, model, token),
            _ => (null, null),
        };

        if (read.Entity is not { } entity || read.Property is not { } property ||
            QueriedGetterBody.Unqueryable(property, entity, model.Compilation, token) is not { } problem)
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Rask297, access.Name.GetLocation(), property.Name, problem));
    }

    // `row.Display` on a read face, which carries no getter a query cannot hold: the entity's getter of that name.
    private static (INamedTypeSymbol? Entity, IPropertySymbol? Property) OnReadFace(
        MemberAccessExpressionSyntax access, SemanticModel model, CancellationToken token)
    {
        if (model.GetTypeInfo(access.Expression, token).Type is not INamedTypeSymbol face ||
            !face.AllInterfaces.Any(static i => string.Equals(i.ToDisplayString(), ReadModel, StringComparison.Ordinal)) ||
            EntityOf(face) is not { } entity)
        {
            return (null, null);
        }

        var name = access.Name.Identifier.ValueText;
        for (var type = entity; type is not null; type = type.BaseType)
        {
            if (type.GetMembers(name).OfType<IPropertySymbol>().FirstOrDefault() is { } property)
            {
                return (entity, property);
            }
        }

        return (null, null);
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

    private static bool IsQuery(string? space) =>
        space is not null &&
        (space.StartsWith("System.Linq", StringComparison.Ordinal) ||
         space.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) ||
         string.Equals(space, "Rask.Data", StringComparison.Ordinal));
}
