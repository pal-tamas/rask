using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>
///     Registers <c>public HasMany&lt;Transaction&gt; Transactions { get; } = [];</c> of another aggregate — the dependents of
///     the aggregate it is on, the <c>Transaction</c>s whose <c>BelongsTo&lt;TransactionFile&gt;</c> names it — so the
///     property queries them and deleting the aggregate deletes them — their rules asked, then the database's cascade (RASK222 when it cannot).
/// </summary>
/// <remarks>
///     Nothing is added to the aggregate: the registration runs as the assembly loads, and binds the property of each
///     aggregate made from then on.
/// </remarks>
[Generator]
public sealed class DependentsGenerator : IIncrementalGenerator
{
    internal static readonly DiagnosticDescriptor Rask222 = new(
        "RASK222",
        "A HasMany of another aggregate cannot hold its dependents",
        "'{0}.{1}' holds '{2}', an aggregate of its own, as its dependents, but {3}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "public HasMany<Transaction> Transactions { get; } = []; on an aggregate holds the Transactions that name it "
                     + "by their BelongsTo<TransactionFile> as its dependents: never loaded into it, asked as a query "
                     + "(await Transactions.Count(t => …)), and deleted with it — their rules asked, then the database's cascade "
                     + "takes them and their children. That needs exactly one BelongsTo back to the aggregate, a dependent that can be deleted the way "
                     + "the aggregate is, and a property Rask's generated code can read.",
        helpLinkUri: DiagnosticHelp.Link("RASK222"));

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var dependents = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is PropertyDeclarationSyntax { Type: var type } && Names(type),
                static (ctx, token) => Describe(ctx, token))
            .Where(static d => d is not null)
            .Select(static (d, _) => d!);

        context.RegisterSourceOutput(dependents.Collect(), static (spc, all) => Emit(spc, all));
    }

    // HasMany<X>, Rask.Data.HasMany<X>: the syntax alone, before any symbol is asked for.
    private static bool Names(TypeSyntax type) => type switch
    {
        QualifiedNameSyntax qualified => Names(qualified.Right),
        AliasQualifiedNameSyntax alias => Names(alias.Name),
        GenericNameSyntax { Identifier.ValueText: "HasMany", TypeArgumentList.Arguments.Count: 1 } => true,
        _ => false,
    };

    private static Declared? Describe(GeneratorSyntaxContext ctx, CancellationToken token)
    {
        if (ctx.Node is not PropertyDeclarationSyntax declaration ||
            ctx.SemanticModel.GetDeclaredSymbol(declaration, token) is not IPropertySymbol property ||
            !AggregateShape.IsEntity(property.ContainingType) ||
            DependentsShape.DependentOf(property.Type) is not { } dependent)
        {
            return null;
        }

        var parent = property.ContainingType;
        return new Declared(
            parent.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            parent.Name,
            property.Name,
            dependent.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            dependent.Name,
            new EquatableArray<string>([.. DependentsShape.ProblemsOf(property, dependent)]),
            SymbolLocation.From(property));
    }

    private static void Emit(SourceProductionContext context, ImmutableArray<Declared> all)
    {
        foreach (var parent in all.Distinct().GroupBy(static d => d.ParentTypeName, System.StringComparer.Ordinal)
                     .OrderBy(static g => g.Key, System.StringComparer.Ordinal))
        {
            var declared = parent.OrderBy(static d => d.Location?.FilePath, System.StringComparer.Ordinal).ThenBy(static d => d.Location?.Start).ToList();
            foreach (var problem in declared.SelectMany(static d => d.Problems.Select(p => (Declared: d, Problem: p))))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    Rask222, problem.Declared.Location?.ToLocation(), problem.Declared.ParentName, problem.Declared.Property,
                    problem.Declared.DependentName, problem.Problem));
            }

            var registered = declared.Where(static d => d.Problems.Count == 0).ToList();
            if (registered.Count > 0)
            {
                context.AddSource(
                    PartialPropertySource.HintName(parent.Key, ".Dependents.g.cs"),
                    SourceText.From(RenderRegistration(registered), Encoding.UTF8));
            }
        }
    }

    // Each HasMany of dependents declared once the assembly loads, with how it is read off the aggregate.
    private static string RenderRegistration(List<Declared> declared)
    {
        var s = new StringBuilder();
        s.AppendLine("// <auto-generated/>");
        s.AppendLine("#nullable enable");
        s.AppendLine();
        s.Append("file static class __").Append(declared[0].ParentName).AppendLine("Dependents");
        s.AppendLine("{");
        s.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        s.AppendLine("    internal static void Register()");
        s.AppendLine("    {");
        foreach (var d in declared)
        {
            s.Append("        global::Rask.Data.ConventionRegistry.DeclareDependents<").Append(d.ParentTypeName).Append(", ")
                .Append(d.DependentTypeName).Append(">(\"").Append(d.Property).Append("\", static parent => parent.")
                .Append(d.Property).AppendLine(");");
        }

        s.AppendLine("    }");
        s.AppendLine("}");
        return s.ToString();
    }

    private sealed record Declared(
        string ParentTypeName,
        string ParentName,
        string Property,
        string DependentTypeName,
        string DependentName,
        EquatableArray<string> Problems,
        SymbolLocation? Location);
}
