using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK369 — a DataAnnotations validation attribute (<c>[Required]</c>, <c>[StringLength]</c>, <c>[Range]</c>, a
///     custom <c>ValidationAttribute</c>…) or a <c>[DataType]</c>, which Rask no longer asks anywhere.
/// </summary>
/// <remarks>
///     A form, an entry, a save, a job's payload and an endpoint used to read these attributes; none does any more, so one
///     left in place would say a rule nothing keeps. A single value's rule is its value object's — <c>Text(Value,
///     MaxLength: 80)</c>, <c>Number</c>, <c>Integer</c>, <c>Day</c>, <c>Email</c>, <c>Phone</c>, <c>Url</c>,
///     <c>Multiline</c>, <c>Password</c> — and a rule over several members is the type's <c>Rules()</c> (<c>IRules</c>)
///     or an aggregate's <c>Saving()</c>. A value held without <c>?</c> — a value object, a typed id, a value type — is
///     required by its type. Only attributes of <c>System.ComponentModel.DataAnnotations</c> are reported: MSBuild's
///     <c>[Required]</c> and the display attributes (<c>[Display]</c>, <c>[DisplayFormat]</c>, <c>[Editable]</c>,
///     <c>[UIHint]</c>, <c>[ScaffoldColumn]</c>) are not validation.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ValidationAttributeAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic's property naming the attribute's short name (<c>StringLength</c>), for the code fixes.</summary>
    public const string AttributeKey = "Attribute";

    private const string Annotations = "System.ComponentModel.DataAnnotations.";

    private const string Rules =
        "write the rule in the type's Rules() (IRules, Rask.Values), or in an aggregate's Saving()";

    /// <summary>RASK369: A validation attribute Rask no longer asks.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// using System.ComponentModel.DataAnnotations;
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     [StringLength(100)]   // RASK369
    ///     public string Name { get; private set; } = "";
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 100);
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductName Name { get; private set; }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask369 = new(
        "RASK369",
        "A validation attribute Rask no longer asks",
        "[{0}] on '{1}' is no longer asked by Rask — {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Rask asks no DataAnnotations validation attribute and no [DataType] any more: not a form, an entry, "
                     + "a save, a job's payload or an endpoint. A single value's rule belongs to its value object "
                     + "(Text(Value, MaxLength: 80), Number, Integer, Day, Email, Phone, Url, Multiline, Password), which "
                     + "refuses a bad value as it is made, wherever it is made; a rule over several members belongs to the "
                     + "type's Rules() (IRules) or an aggregate's Saving(). A value object, a typed id or a value type held "
                     + "without '?' is required by its type.",
        helpLinkUri: DiagnosticHelp.Link("RASK369"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask369);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName(Annotations + "ValidationAttribute") is not { } validation)
            {
                return;
            }

            var dataType = start.Compilation.GetTypeByMetadataName(Annotations + "DataTypeAttribute");
            start.RegisterSymbolAction(
                context => Analyze(context, validation, dataType),
                SymbolKind.Property, SymbolKind.Field, SymbolKind.NamedType, SymbolKind.Method);
        });
    }

    private static void Analyze(SymbolAnalysisContext context, INamedTypeSymbol validation, INamedTypeSymbol? dataType)
    {
        var symbol = context.Symbol;
        if (symbol is IMethodSymbol method)
        {
            // A parameter's attributes: an operation's, a minimal API's, a record's primary constructor's.
            foreach (var parameter in method.Parameters)
            {
                Report(context, parameter, method.ContainingType.Name + "." + parameter.Name, validation, dataType);
            }

            return;
        }

        if (symbol.IsImplicitlyDeclared)
        {
            return;
        }

        var named = symbol is INamedTypeSymbol type ? type.Name : symbol.ContainingType.Name + "." + symbol.Name;
        Report(context, symbol, named, validation, dataType);
    }

    private static void Report(
        SymbolAnalysisContext context, ISymbol symbol, string named, INamedTypeSymbol validation, INamedTypeSymbol? dataType)
    {
        foreach (var attribute in symbol.GetAttributes())
        {
            if (attribute.AttributeClass is not { } type || !IsValidation(type, validation, dataType) ||
                attribute.ApplicationSyntaxReference?.GetSyntax(context.CancellationToken) is not { } syntax)
            {
                continue;
            }

            var name = ShortName(type);
            var properties = ImmutableDictionary<string, string?>.Empty.Add(AttributeKey, name);
            context.ReportDiagnostic(Diagnostic.Create(
                Rask369, syntax.GetLocation(), properties, name, named, Instead(name, type, attribute)));
        }
    }

    private static bool IsValidation(INamedTypeSymbol type, INamedTypeSymbol validation, INamedTypeSymbol? dataType)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, validation) || SymbolEqualityComparer.Default.Equals(current, dataType))
            {
                return true;
            }
        }

        return false;
    }

    private static string ShortName(INamedTypeSymbol type) =>
        type.Name.EndsWith("Attribute", StringComparison.Ordinal) ? type.Name.Substring(0, type.Name.Length - "Attribute".Length) : type.Name;

    // What to write instead, by the attribute; one of the namespace's own, otherwise the type's rules.
    private static string Instead(string name, INamedTypeSymbol type, AttributeData attribute)
    {
        if (!string.Equals(type.ContainingNamespace?.ToDisplayString() + ".", Annotations, StringComparison.Ordinal))
        {
            return Rules;
        }

        return name switch
        {
            "Required" => "hold the value without '?': a value object, a typed id or a value type is required by its type",
            "StringLength" or "MaxLength" or "MinLength" or "Length" or "RegularExpression" =>
                "declare a value object that says it, Text(Value, MaxLength: …, MinLength: …, Pattern: …)",
            "Range" => "declare a value object that says it, Number(Value, Min: …, Max: …) or Integer(Value, Min: …, Max: …)",
            "EmailAddress" => "hold an Email value object",
            "Phone" => "hold a Phone value object",
            "Url" => "hold a Url value object",
            "DataType" => DataTypeInstead(attribute),
            _ => Rules,
        };
    }

    // DataType's members by their value: Date 2, Time 3, PhoneNumber 5, MultilineText 9, EmailAddress 10, Password 11,
    // Url 12.
    private static string DataTypeInstead(AttributeData attribute) =>
        (attribute.ConstructorArguments.FirstOrDefault().Value as int?) switch
        {
            2 => "hold a DateOnly, or a Day value object",
            3 => "hold a TimeOnly",
            5 => "hold a Phone value object",
            9 => "hold a Multiline value object",
            10 => "hold an Email value object",
            11 => "hold a Password value object",
            12 => "hold a Url value object",
            _ => "hold the value object of that kind",
        };
}
