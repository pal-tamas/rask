using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK176 — an event carries a value object declared from <c>Rask.Values.Password</c> or <c>Rask.Values.Secret</c>
///     outward.
/// </summary>
/// <remarks>
///     A password or a secret comes in — from a form, an entry's argument — and is stored as its hash or its ciphertext;
///     it is never sent on. Found however deep it sits — a nested record of the event, a list of them. A record that takes
///     one in is what it is for, and not reported. An aggregate that holds one stores it as its hash or ciphertext
///     (RASK175, which refused that, is retired).
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class PasswordExposureAnalyzer : DiagnosticAnalyzer
{
    private const string EventsNamespace = "Rask";
    private const int MaxDepth = 6;

    /// <summary>RASK176: An event carries a password or a secret.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial record SignInPassword(string Value) : Password(Value, MinLength: 8);
    ///
    /// public sealed record PasswordChanged(SignInPassword Password) : IEvent;   // RASK176
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial record SignInPassword(string Value) : Password(Value, MinLength: 8);
    ///
    /// public sealed record PasswordChanged(Guid User) : IEvent;
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask176 = new(
        "RASK176",
        "An event carries a password or a secret",
        "'{0}' sends '{1}' outward through '{2}' — a password or a secret comes in, and is never part of an event",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A value object declared from Rask.Values.Password or Rask.Values.Secret comes in: a form brings it to "
                     + "the server, which stores its hash or its ciphertext. An event is written outward — to every page that "
                     + "hears it, the outbox, a log — so it may not hold one.",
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

    // RASK176: an event, which is sent outward, that reaches a password or a secret.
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

    // The type an event writes outward — itself — with the interface that says so.
    private static IEnumerable<(ITypeSymbol Outward, string Through)> Outward(INamedTypeSymbol type)
    {
        if (type.TypeKind != TypeKind.Interface &&
            type.AllInterfaces.Any(static i => i.MetadataName is "IEvent" && i.ContainingNamespace?.ToDisplayString() is EventsNamespace))
        {
            yield return (type, "IEvent");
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
