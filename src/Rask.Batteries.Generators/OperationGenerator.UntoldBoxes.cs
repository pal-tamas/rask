using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// A bool the generated CreateRequest cannot start where the aggregate does (EntryValue.Unsaid): a text or a date drawn empty
// says nothing was given, but an unticked box says no — while a box left alone is stored as the initializer gives it.
public sealed partial class OperationGenerator
{
    /// <summary>RASK380: A box is drawn unticked where the aggregate may start it ticked.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public static class Defaults
    /// {
    ///     public static bool Active() => true;
    /// }
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public bool Active { get; private set; } = Defaults.Active();   // RASK380
    ///
    ///     public static Task<Product> Create(CreateRequest r) => Create<Product>(r);
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public bool Active { get; private set; } = true;
    ///
    ///     public static Task<Product> Create(CreateRequest r) => Create<Product>(r);
    /// }
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask380 = new(
        "RASK380",
        "A box is drawn unticked where the aggregate may start it ticked",
        "'{1}' starts at '{2}', which the generated {0}.CreateRequest cannot say again: a form over it draws the box unticked, "
        + "and a box left alone is stored as '{2}' gives it — start it at true, false or a static readonly value, or drop the initializer and set the request's",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "The generated CreateRequest starts each member where the aggregate does, when generated code can say the "
                     + "initializer again: a constant, a static readonly value. Any other leaves the request's member empty, and a "
                     + "member nothing set keeps the aggregate's own. For a bool, empty is unticked, which reads as no: the "
                     + "reader who leaves the box alone may store yes.",
        helpLinkUri: DiagnosticHelp.Link("RASK380"));

    // Said at the line itself, found again in the compilation: a location made of coordinates alone is one no
    // `#pragma warning disable RASK380` reaches, and an app may mean what this warns of. The compilation is only asked where
    // there is such a box.
    private static void RegisterUntoldBoxes(IncrementalGeneratorInitializationContext context, IncrementalValuesProvider<OperatedAggregate> aggregates)
    {
        var boxes = aggregates.Collect()
            .SelectMany(static (all, _) => all.Distinct().SelectMany(static a => a.Problems.Where(IsUntoldBox).Select(p => (Aggregate: a.Name, Box: p))))
            .Combine(context.CompilationProvider);
        context.RegisterSourceOutput(boxes, static (spc, found) =>
        {
            var ((aggregate, box), compilation) = found;
            spc.ReportDiagnostic(Diagnostic.Create(Rask380, LocationOf(box.Location, compilation), aggregate, box.Method, box.Clash));
        });
    }

    private static bool IsUntoldBox(OperationProblem problem) => string.Equals(problem.Id, Rask380.Id, System.StringComparison.Ordinal);

    private static Location? LocationOf(SymbolLocation? at, Compilation compilation) =>
        at is null
            ? null
            : compilation.SyntaxTrees.FirstOrDefault(t => string.Equals(t.FilePath, at.FilePath, System.StringComparison.Ordinal))
                  ?.GetLocation(new TextSpan(at.Start, at.Length))
              ?? at.ToLocation();

    // The bools of a request, and of the rows it holds, whose box would say less than what is stored.
    private static IEnumerable<OperationProblem> UntoldBoxes(IEnumerable<EntryValue> values) =>
        values.SelectMany(static v => v.Rows is { } rows ? rows.Members : [v])
            .Where(static v => v.Unsaid && v.Type.SpecialType == SpecialType.System_Boolean)
            .Select(static v => v.Annotated)
            .OfType<IPropertySymbol>()
            .Select(static p => new OperationProblem(Rask380.Id, p.ContainingType.Name + "." + p.Name, InitializerOf(p), SymbolLocation.From(p)));

    private static string InitializerOf(IPropertySymbol property) =>
        property.DeclaringSyntaxReferences.Select(static r => r.GetSyntax()).OfType<PropertyDeclarationSyntax>()
            .Select(static d => d.Initializer?.Value.ToString()).FirstOrDefault(static v => v is not null) is { } written ? CodeText.SingleLine(written) : "";
}
