using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK199 — a member starts as <c>= null!</c> (or <c>= default!</c>): a value said to be there that is not.
/// </summary>
/// <remarks>
///     On a member of an aggregate or an entity that EF Core materializes and its factories set
///     (<see cref="FactorySetMembers.IsMember" />) the initializer says nothing: CS8618 is suppressed there (RASKSUP004)
///     and RASK198 checks every factory sets it. The quick-fix deletes it, Fix all included. A warning; an error under
///     <c>&lt;RaskStrict&gt;</c>. Generated code is left alone.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NullForgivenInitializerAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic's id.</summary>
    public const string Id = "RASK199";

    /// <summary>The property bag key naming the fixes that apply: <see cref="Remove" />.</summary>
    public const string FixProperty = "Fix";

    /// <summary>The fix deleting the initializer, for a member CS8618 is suppressed on.</summary>
    public const string Remove = "Remove";

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        "A member starts as null!",
        "'{0}' on '{1}' needs no '= null!': EF Core loads it and every factory sets it (RASK198) — remove it",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "'= null!' says a value is there when it is not. A non-nullable member of an aggregate or an entity "
                     + "with a private or init setter needs none: Rask suppresses CS8618 on it, since EF Core sets it on a "
                     + "load, and RASK198 checks every factory sets it. A warning; an error under <RaskStrict>.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.PropertyDeclaration);
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var declaration = (PropertyDeclarationSyntax)context.Node;
        if (declaration.Initializer is not { } initializer || !FactorySetMembers.IsNullForgiven(initializer.Value) ||
            context.SemanticModel.GetDeclaredSymbol(declaration, context.CancellationToken) is not { } property ||
            !FactorySetMembers.IsMember(property, context.CancellationToken))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Rule,
            initializer.GetLocation(),
            ImmutableDictionary<string, string?>.Empty.Add(FixProperty, Remove),
            property.Name,
            property.ContainingType.Name));
    }
}
