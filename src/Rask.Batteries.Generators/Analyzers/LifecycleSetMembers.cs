using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     The members a test or a benchmark sets in the method its framework runs before anything reads them:
///     <c>_app = await App.Start();</c> in xUnit's <c>IAsyncLifetime.InitializeAsync</c>, or a field set in a
///     BenchmarkDotNet <c>[GlobalSetup]</c> (also NUnit's <c>[SetUp]</c>/<c>[OneTimeSetUp]</c> and MSTest's
///     <c>[TestInitialize]</c>) — or that every constructor sets. RASKSUP004 spares CS8618 on them and RASK199 says
///     their <c>= null!</c> can go.
/// </summary>
/// <remarks>
///     Read from the source: an assignment to the member (<c>_x = …</c> or <c>this._x = …</c>) directly in that method's
///     body. A member set anywhere else is not one.
/// </remarks>
internal static class LifecycleSetMembers
{
    private const string AsyncLifetime = "IAsyncLifetime";
    private const string Initialize = "InitializeAsync";

    private static readonly HashSet<string> SetupAttributes = new(StringComparer.Ordinal)
    {
        "GlobalSetupAttribute", "IterationSetupAttribute", "SetUpAttribute", "OneTimeSetUpAttribute", "TestInitializeAttribute",
    };

    /// <summary>The method that sets <paramref name="member" /> before it is read, or null when none does.</summary>
    public static string? SetBy(ISymbol member, CancellationToken cancellationToken)
    {
        if (member is not (IFieldSymbol { IsStatic: false, IsConst: false } or IPropertySymbol { IsStatic: false }) || member.ContainingType is not { } type)
        {
            return null;
        }

        var lifetime = type.AllInterfaces.Any(static i => string.Equals(i.Name, AsyncLifetime, StringComparison.Ordinal));
        foreach (var method in type.GetMembers().OfType<IMethodSymbol>())
        {
            var runsFirst = (lifetime && method is { Name: Initialize, Parameters.Length: 0 }) ||
                            method.GetAttributes().Any(static a => a.AttributeClass is { } c && SetupAttributes.Contains(c.Name));
            if (runsFirst && Assigns(method, member.Name, cancellationToken))
            {
                return method.Name;
            }
        }

        return EveryConstructorSets(type, member.Name, cancellationToken) ? "the constructor" : null;
    }

    // Every constructor declared, none chained to another, sets it in a statement of its own body: the compiler sees it
    // set, and the `= null!` before it is dead.
    private static bool EveryConstructorSets(INamedTypeSymbol type, string name, CancellationToken cancellationToken)
    {
        var constructors = type.InstanceConstructors
            .Where(static c => !c.IsImplicitlyDeclared)
            .SelectMany(c => c.DeclaringSyntaxReferences.Select(r => r.GetSyntax(cancellationToken)))
            .ToList();
        return constructors.Count > 0 &&
               constructors.TrueForAll(c => c is ConstructorDeclarationSyntax { Initializer: null, Body: { } body } &&
                                             body.Statements.OfType<ExpressionStatementSyntax>()
                                                 .Any(s => s.Expression is AssignmentExpressionSyntax a && Targets(a.Left, name)));
    }

    private static bool Assigns(IMethodSymbol method, string name, CancellationToken cancellationToken) =>
        method.DeclaringSyntaxReferences
            .Select(r => r.GetSyntax(cancellationToken))
            .OfType<MethodDeclarationSyntax>()
            .SelectMany(static m => ((SyntaxNode?)m.Body ?? m.ExpressionBody)?.DescendantNodes() ?? [])
            .OfType<AssignmentExpressionSyntax>()
            .Any(a => Targets(a.Left, name));

    // `_x = …`, `this._x = …`, and `(_x, _y) = …`.
    private static bool Targets(ExpressionSyntax left, string name) => left switch
    {
        IdentifierNameSyntax target => string.Equals(target.Identifier.ValueText, name, StringComparison.Ordinal),
        MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } access => string.Equals(access.Name.Identifier.ValueText, name, StringComparison.Ordinal),
        TupleExpressionSyntax tuple => tuple.Arguments.Any(a => Targets(a.Expression, name)),
        _ => false,
    };
}
