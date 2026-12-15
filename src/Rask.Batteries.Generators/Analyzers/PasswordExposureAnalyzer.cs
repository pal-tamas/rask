using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK176 — a query's or a command's result, a subscription's item or an event carries a value object declared from
///     <c>Rask.Values.Password</c> or <c>Rask.Values.Secret</c> outward.
/// </summary>
/// <remarks>
///     A password or a secret comes in — from a form, a command — and is stored as its hash or its ciphertext; it is never
///     sent back. Found however deep it sits — a nested record of the result, a list of them. A command that takes one
///     (<c>record SignIn(SignInPassword Password) : ICommand&lt;Token&gt;</c>) is what it is for, and not reported. An
///     aggregate that holds one stores it as its hash or ciphertext (RASK175, which refused that, is retired).
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class PasswordExposureAnalyzer : DiagnosticAnalyzer
{
    private const string Cqrs = "Rask.Cqrs";
    private const int MaxDepth = 6;

    private static readonly DiagnosticDescriptor Rask176 = new(
        "RASK176",
        "A password or a secret is sent back",
        "'{0}' sends '{1}' back through '{2}' — a password or a secret comes in, and is never part of a result, an item or an event",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A value object declared from Rask.Values.Password or Rask.Values.Secret comes in: a form or a command "
                     + "brings it to the server, which stores its hash or its ciphertext. A query's or a command's result, a subscription's item and an event are written "
                     + "outward — to the browser, a log, another service — so none of them may hold one.",
        helpLinkUri: DiagnosticHelp.Link("RASK176"));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask176);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSymbolAction(AnalyzeMessage, SymbolKind.NamedType);
    }

    // RASK176: what a message sends outward — a result, an item, an event itself — that reaches a password.
    private static void AnalyzeMessage(SymbolAnalysisContext context)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        foreach (var (outward, through) in Outward(type))
        {
            if (PasswordIn(outward) is { } password)
            {
                context.ReportDiagnostic(Diagnostic.Create(Rask176, type.Locations.FirstOrDefault(), type.Name, password.Name, through));
                return;
            }
        }
    }

    // The types a message writes outward, with the interface that says so.
    private static IEnumerable<(ITypeSymbol Outward, string Through)> Outward(INamedTypeSymbol type)
    {
        if (type.TypeKind == TypeKind.Interface)
        {
            yield break;
        }

        foreach (var @interface in type.AllInterfaces)
        {
            if (@interface.ContainingNamespace?.ToDisplayString() is not Cqrs)
            {
                continue;
            }

            switch (@interface.MetadataName)
            {
                case "IQuery`1" or "ICommand`1":
                    yield return (@interface.TypeArguments[0], @interface.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat));
                    break;
                case "IEvent":
                    yield return (type, "IEvent");
                    break;
            }
        }
    }

    // The password or secret value object a type is, or holds however deep: in a nullable, an array, a type argument
    // (List<T>, a dictionary's values) or a public property of a type of the app's own.
    private static INamedTypeSymbol? PasswordIn(ITypeSymbol type)
    {
        var seen = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
        var pending = new Stack<(ITypeSymbol Type, int Depth)>();
        pending.Push((type, 0));
        while (pending.Count > 0)
        {
            var (current, depth) = pending.Pop();
            if (depth > MaxDepth || !seen.Add(current))
            {
                continue;
            }

            if (AggregateShape.IsKeptUnread(current))
            {
                return (INamedTypeSymbol)current;
            }

            foreach (var held in Held(current))
            {
                pending.Push((held, depth + 1));
            }
        }

        return null;
    }

    private static IEnumerable<ITypeSymbol> Held(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol array)
        {
            yield return array.ElementType;
            yield break;
        }

        if (type is not INamedTypeSymbol named)
        {
            yield break;
        }

        foreach (var argument in named.TypeArguments)
        {
            yield return argument;
        }

        // A type of the app's own is walked through its members; the framework's and the BCL's are not.
        if (named.DeclaringSyntaxReferences.Length == 0)
        {
            yield break;
        }

        foreach (var property in named.GetMembers().OfType<IPropertySymbol>()
                     .Where(static p => p is { IsStatic: false, IsIndexer: false, DeclaredAccessibility: Accessibility.Public }))
        {
            yield return property.Type;
        }
    }
}
