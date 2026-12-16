using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>
///     Maps <c>public ReferencesMany&lt;Card&gt; Cards { get; } = [];</c> on an aggregate: a row type of its own for the set's
///     table, the hidden navigation EF Core loads the rows through, and the set's registration — its owner and target, their
///     key types — as the assembly loads.
/// </summary>
/// <remarks>
///     The row type and the navigation are generated into the aggregate's partial, nested, so two sets of one target —
///     <c>IssuerCurrencies</c> and <c>SupplierCurrencies</c> — are two tables. What the set cannot be is RASK376's.
/// </remarks>
[Generator]
public sealed class ReferencesManyGenerator : IIncrementalGenerator
{
    internal static readonly DiagnosticDescriptor Rask376 = new(
        "RASK376",
        "A ReferencesMany cannot be mapped",
        "'{0}.{1}' cannot be a ReferencesMany: {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "public ReferencesMany<Card> Cards { get; } = []; on an aggregate is mapped as a table of its own, one row "
                     + "per id it holds, keyed by the owner's id and the target's. That needs the set declared that one way, on "
                     + "a partial, non-generic, top-level aggregate keyed by one column — Rask generates the set's row type into "
                     + "it — and a target that is another aggregate, keyed by one column, and not the tenant.",
        helpLinkUri: DiagnosticHelp.Link("RASK376"));

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var sets = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is PropertyDeclarationSyntax { Type: var type } && ReferencesManyShape.Names(type),
                static (ctx, token) => Describe(ctx, token))
            .Where(static set => set is not null)
            .Select(static (set, _) => set!);

        context.RegisterSourceOutput(sets.Collect(), static (spc, all) => Emit(spc, all));
    }

    private static Set? Describe(GeneratorSyntaxContext ctx, CancellationToken token)
    {
        if (ctx.Node is not PropertyDeclarationSyntax declaration ||
            ctx.SemanticModel.GetDeclaredSymbol(declaration, token) is not { } property ||
            ReferencesManyShape.TargetOf(property.Type) is not { } target)
        {
            return null;
        }

        var owner = property.ContainingType;
        var compilation = ctx.SemanticModel.Compilation;
        var problems = ReferencesManyShape.ProblemsOf(property, declaration);
        AggregateShape.TryGetIdType(owner, out var ownerKey);
        AggregateShape.TryGetIdType(target, out var targetKey);

        return new Set(
            owner.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            owner.Name,
            PartialPropertySource.NamespaceOf(owner),
            property.Name,
            target.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            KeyName(ownerKey, compilation),
            KeyName(targetKey, compilation),
            new EquatableArray<string>([.. problems]),
            SymbolLocation.From(property));
    }

    // An id nobody declared is generated into its aggregate's namespace: unresolved here, named all the same.
    private static string KeyName(ITypeSymbol? key, Compilation compilation)
    {
        if (key is null)
        {
            return "";
        }

        return TypedIdShape.IsImplied(key)
            ? ImpliedTypedId.FqnOf(key, compilation) ?? key.Name
            : key.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
    }

    private static void Emit(SourceProductionContext context, ImmutableArray<Set> all)
    {
        foreach (var owner in all.Distinct().GroupBy(static s => s.OwnerTypeName, System.StringComparer.Ordinal).OrderBy(static g => g.Key, System.StringComparer.Ordinal))
        {
            var sets = owner.OrderBy(static s => s.Location?.FilePath, System.StringComparer.Ordinal).ThenBy(static s => s.Location?.Start).ToList();
            foreach (var set in sets)
            {
                foreach (var problem in set.Problems)
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        Rask376, set.Location?.ToLocation(), set.OwnerName, set.Property, problem));
                }
            }

            var mapped = sets.Where(static s => s.Problems.Count == 0).ToList();
            if (mapped.Count > 0)
            {
                context.AddSource(
                    PartialPropertySource.HintName(owner.Key, ReferencesManyShape.GeneratedFileSuffix),
                    SourceText.From(Render(mapped), Encoding.UTF8));
            }
        }
    }

    private static string Render(List<Set> sets)
    {
        var first = sets[0];
        var s = new StringBuilder();
        s.AppendLine("// <auto-generated/>");
        s.AppendLine("#nullable enable");
        s.AppendLine();
        var indent = "";
        if (first.Namespace.Length > 0)
        {
            s.Append("namespace ").AppendLine(first.Namespace);
            s.AppendLine("{");
            indent = "    ";
        }

        s.Append(indent).Append("partial class ").AppendLine(first.OwnerName);
        s.Append(indent).AppendLine("{");
        foreach (var set in sets)
        {
            var row = ReferencesManyShape.RowName(set.Property);
            var rowBase = "global::Rask.Data.ReferenceRow<" + set.TargetTypeName + ">";
            s.Append(indent).Append("    /// <summary>A row of <see cref=\"").Append(set.Property).AppendLine("\" />'s table: Rask's, never the app's.</summary>");
            s.Append(indent).AppendLine("    [global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]");
            s.Append(indent).Append("    internal sealed class ").Append(row).Append(" : ").Append(rowBase).AppendLine(";");
            s.AppendLine();
            s.Append(indent).Append("    private global::System.Collections.Generic.ICollection<").Append(rowBase).Append("> ")
                .Append(ReferencesManyShape.NavigationName(set.Property)).Append(" => ").Append(set.Property)
                .Append(".Rows(static () => new ").Append(row).AppendLine("());");
            s.AppendLine();
        }

        s.Append(indent).AppendLine("}");
        if (first.Namespace.Length > 0)
        {
            s.AppendLine("}");
        }

        s.AppendLine();
        s.Append("file static class __").Append(first.OwnerName).AppendLine("ReferencesMany");
        s.AppendLine("{");
        s.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        s.AppendLine("    internal static void Register()");
        s.AppendLine("    {");
        foreach (var set in sets)
        {
            s.Append("        global::Rask.Data.ConventionRegistry.DeclareReferencesMany<")
                .Append(set.OwnerTypeName).Append(", ")
                .Append(set.TargetTypeName).Append(", ")
                .Append(set.OwnerTypeName).Append('.').Append(ReferencesManyShape.RowName(set.Property)).Append(", ")
                .Append(set.OwnerKeyTypeName).Append(", ")
                .Append(set.TargetKeyTypeName).AppendLine(">(");
            s.Append("            \"").Append(set.Property).Append("\", \"").Append(ReferencesManyShape.NavigationName(set.Property)).AppendLine("\",");
            s.Append("            static owner => owner.").Append(set.Property).AppendLine(");");
        }

        s.AppendLine("    }");
        s.AppendLine("}");
        return s.ToString();
    }

    private sealed record Set(
        string OwnerTypeName,
        string OwnerName,
        string Namespace,
        string Property,
        string TargetTypeName,
        string OwnerKeyTypeName,
        string TargetKeyTypeName,
        EquatableArray<string> Problems,
        SymbolLocation? Location);
}
