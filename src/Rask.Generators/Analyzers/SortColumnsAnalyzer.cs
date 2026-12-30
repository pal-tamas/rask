using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Rask.Generators.Analyzers;

// RASK245 — a list's SortBy names its columns by the page's enum, `SortBy(Sort, Dir, (DriverSort.Name, d => d.Name), …)`,
// and every member of that enum is a column the table offers, so each is given what it orders by. One left out would
// throw when the address named it; the build says so first. Columns passed as an array the analyzer cannot read are
// left to that run-time check.
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class SortColumnsAnalyzer : DiagnosticAnalyzer
{
    /// <summary>RASK245: A sortable column is given nothing to order by.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// using Microsoft.EntityFrameworkCore;
    ///
    /// public enum ProductSort { Name, Price }
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public string Name { get; private set; } = "";
    ///
    ///     public decimal Price { get; private set; }
    /// }
    ///
    /// public static class Listing
    /// {
    ///     public static IOrderedQueryable<Product> Of(DbContext db, ProductSort sort, SortDirection dir) =>
    ///         db.Set<Product>().SortBy(sort, dir, (ProductSort.Name, p => p.Name));   // RASK245
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// using Microsoft.EntityFrameworkCore;
    ///
    /// public enum ProductSort { Name, Price }
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public string Name { get; private set; } = "";
    ///
    ///     public decimal Price { get; private set; }
    /// }
    ///
    /// public static class Listing
    /// {
    ///     public static IOrderedQueryable<Product> Of(DbContext db, ProductSort sort, SortDirection dir) =>
    ///         db.Set<Product>().SortBy(sort, dir, (ProductSort.Name, p => p.Name), (ProductSort.Price, p => p.Price));
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask245 = new(
        "RASK245",
        "A sortable column is given nothing to order by",
        "SortBy gives {0} nothing to order by — add ({1}, row => …)",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        "Every member of a list's sort enum is a column the address may name; SortBy gives each what it orders by.",
        DiagnosticHelp.Link("RASK245"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask245);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterOperationAction(Analyze, OperationKind.Invocation);
    }

    private static void Analyze(OperationAnalysisContext context)
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod;
        if (!string.Equals(method.Name, "SortBy", StringComparison.Ordinal) || !method.IsGenericMethod)
        {
            return;
        }

        var columns = invocation.Arguments.FirstOrDefault(a =>
            a.Parameter is { IsParams: true, Name: "columns" } && a.ArgumentKind == ArgumentKind.ParamArray);
        if (columns?.Value is not IArrayCreationOperation { Initializer: { } initializer }
            || columns.Parameter!.Type is not IArrayTypeSymbol { ElementType: INamedTypeSymbol { IsTupleType: true } tuple }
            || tuple.TupleElements.Length != 2
            || tuple.TupleElements[0].Type is not INamedTypeSymbol { TypeKind: TypeKind.Enum } sort)
        {
            return;
        }

        var given = new HashSet<object>();
        foreach (var element in initializer.ElementValues)
        {
            if (Column(element) is not { } value)
            {
                return;
            }

            given.Add(value);
        }

        var missing = sort.GetMembers().OfType<IFieldSymbol>()
            .Where(f => f.HasConstantValue && f.ConstantValue is not null && !given.Contains(f.ConstantValue))
            .Select(f => sort.Name + "." + f.Name)
            .ToList();
        if (missing.Count > 0)
        {
            context.ReportDiagnostic(Diagnostic.Create(Rask245, invocation.Syntax.GetLocation(), string.Join(", ", missing), missing[0]));
        }
    }

    // The enum member a `(DriverSort.Name, d => d.Name)` column names, or null when it is not a constant the build knows.
    private static object? Column(IOperation element)
    {
        while (element is IConversionOperation conversion)
        {
            element = conversion.Operand;
        }

        return element is ITupleOperation { Elements.Length: 2 } tuple && tuple.Elements[0].ConstantValue is { HasValue: true, Value: { } value }
            ? value
            : null;
    }
}
