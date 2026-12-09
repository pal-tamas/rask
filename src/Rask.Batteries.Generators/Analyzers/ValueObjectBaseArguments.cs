using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     The whole-number arguments a value object hands its <c>Text</c> or <c>Number</c> base, by parameter name:
///     <c>Text(Value, MaxLength: 100)</c> reads as <c>MaxLength = 100</c>, and so does <c>Text(Value, MaxLength:
///     Limits.Name)</c> when the compilation is given to resolve the constant.
/// </summary>
/// <remarks>
///     Read from the declaration as written, so a length computed at run time is not one — every check built on it
///     compares constants only, and is never a guess.
/// </remarks>
internal static class ValueObjectBaseArguments
{
    // The parameters of each base's constructor, in order, for an argument given by position.
    private static readonly string[] TextParameters = ["Value", "MaxLength", "MinLength", "Pattern", "Message", "Trim"];
    private static readonly string[] NumberParameters = ["Value", "Min", "Max", "Scale", "Precision"];

    /// <summary>Whether the value object is declared from <c>Text</c>.</summary>
    public static bool IsText(INamedTypeSymbol valueObject) =>
        string.Equals(AggregateShape.ValueBaseOf(valueObject), "Text", System.StringComparison.Ordinal);

    /// <summary>
    ///     The whole numbers the value object's base call is given, by parameter name; null when it has no base call.
    ///     Literals always; a constant (<c>MaxLength: Limits.Name</c>) too when <paramref name="compilation" /> is given.
    /// </summary>
    public static Dictionary<string, int>? Of(INamedTypeSymbol valueObject, Compilation? compilation = null)
    {
        if (BaseCall(valueObject) is not { } arguments)
        {
            return null;
        }

        var names = IsText(valueObject) ? TextParameters : NumberParameters;
        var declared = new Dictionary<string, int>(System.StringComparer.Ordinal);
        SemanticModel? model = null;
        for (var i = 0; i < arguments.Arguments.Count; i++)
        {
            var argument = arguments.Arguments[i];
            if (NameOf(argument, i, names) is not { } name)
            {
                continue;
            }

            if (argument.Expression is LiteralExpressionSyntax { Token.Value: int value })
            {
                declared[name] = value;
            }
            else if (compilation is not null && compilation.ContainsSyntaxTree(argument.SyntaxTree))
            {
                // The value object may be declared in another file than the call being analyzed: its model is asked once.
#pragma warning disable RS1030
                model ??= compilation.GetSemanticModel(argument.SyntaxTree);
#pragma warning restore RS1030
                if (model.GetConstantValue(argument.Expression) is { HasValue: true, Value: int constant })
                {
                    declared[name] = constant;
                }
            }
        }

        return declared;
    }

    /// <summary>The names of the arguments the value object's base call is given, constant or not; empty when it has none.</summary>
    public static HashSet<string> Named(INamedTypeSymbol valueObject)
    {
        var named = new HashSet<string>(System.StringComparer.Ordinal);
        if (BaseCall(valueObject) is not { } arguments)
        {
            return named;
        }

        var names = IsText(valueObject) ? TextParameters : NumberParameters;
        for (var i = 0; i < arguments.Arguments.Count; i++)
        {
            if (NameOf(arguments.Arguments[i], i, names) is { } name)
            {
                named.Add(name);
            }
        }

        return named;
    }

    // `Text(Value, MaxLength: 100)`'s argument list, as the record declares it.
    private static ArgumentListSyntax? BaseCall(INamedTypeSymbol valueObject) =>
        valueObject.DeclaringSyntaxReferences
            .Select(static r => r.GetSyntax())
            .OfType<RecordDeclarationSyntax>()
            .SelectMany(static r => r.BaseList?.Types.OfType<PrimaryConstructorBaseTypeSyntax>() ?? [])
            .Select(static b => b.ArgumentList)
            .FirstOrDefault();

    private static string? NameOf(ArgumentSyntax argument, int position, string[] names) =>
        argument.NameColon?.Name.Identifier.ValueText ?? (position < names.Length ? names[position] : null);
}
