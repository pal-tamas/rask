using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK198 — a factory of an aggregate, an entity or a value-object class makes one and leaves a member unset that only it can set:
///     <c>public static Chip For(ChipCode code) =&gt; new() { Code = code };</c> beside
///     <c>public ChipValidity Valid { get; private set; }</c>.
/// </summary>
/// <remarks>
///     <para>
///         The members are <see cref="FactorySetMembers.Unset" /> less the navigations: no initializer, no
///         <c>= null!</c>, CS8618 suppressed (RASKSUP004) because EF Core fills them on a load — so a new one made by a
///         factory that forgets one is saved, or read, as <c>null</c>.
///     </para>
///     <para>
///         Conservative on purpose: a factory is a static method answering the type, whose body makes exactly one with
///         an object initializer (<c>new() { … }</c>, <c>new X { … }</c>, no constructor arguments). What it sets is
///         the initializer's assignments, <c>x.Member = …</c> on the local it is held in, and what a method of the type
///         called on that local assigns. Anything else — the instance handed to another method, a second one made, a
///         return that is not it — and the factory is left alone rather than reported for a member it may set.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class FactoryUnsetMemberAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic's id.</summary>
    public const string Id = "RASK198";

    // How deep a chain of the type's own methods is followed for what it assigns, before the factory is given up on.
    private const int MaxCallDepth = 4;

    /// <summary>A factory leaves a member unset: {0}.{1} leaves {2} unset.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed class OrderLine : Entity<Guid>
    /// {
    ///     public string Sku { get; private set; }
    ///
    ///     public int Quantity { get; private set; }
    ///
    ///     public static OrderLine For(string sku) => new() { Sku = sku };   // RASK198
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed class OrderLine : Entity<Guid>
    /// {
    ///     public string Sku { get; private set; }
    ///
    ///     public int Quantity { get; private set; }
    ///
    ///     public static OrderLine For(string sku, int quantity) => new() { Sku = sku, Quantity = quantity };
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        "A factory leaves a member unset",
        "{0}.{1} leaves {2} unset",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A non-nullable member of an aggregate or an entity with a private or init setter and no initializer "
                     + "is set by EF Core on a load and by the type's factories when one is made. A factory that leaves it "
                     + "unset makes one holding null where the type says there is always a value. Set it in the object "
                     + "initializer. A warning; an error under <RaskStrict>.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            var holders = new Holders(start.Compilation);
            start.RegisterSyntaxNodeAction(c => Analyze(c, holders), SyntaxKind.MethodDeclaration);
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context, Holders holders)
    {
        var method = (MethodDeclarationSyntax)context.Node;
        if (!method.Modifiers.Any(SyntaxKind.StaticKeyword) ||
            context.SemanticModel.GetDeclaredSymbol(method, context.CancellationToken) is not { } factory ||
            factory.ContainingType is not { IsAbstract: false } type ||
            !SymbolEqualityComparer.Default.Equals(factory.ReturnType, type) ||
            !holders.Contains(type))
        {
            return;
        }

        var members = FactorySetMembers.Unset(type, holders, context.CancellationToken).Where(static p => !FactorySetMembers.IsNavigation(p)).ToList();
        if (members.Count == 0 || Made(method, type, context.SemanticModel, context.CancellationToken) is not { } made)
        {
            return;
        }

        var set = new Setting(type, context.SemanticModel, context.CancellationToken);
        if (!set.Reads(made, method))
        {
            return;
        }

        foreach (var member in members.Where(m => !set.Names.Contains(m.Name)))
        {
            context.ReportDiagnostic(Diagnostic.Create(Rule, made.GetLocation(), type.Name, factory.Name, member.Name));
        }
    }

    // The one `new X { … }` the factory makes, or null when it makes none, several, or one through a constructor that takes arguments.
    private static BaseObjectCreationExpressionSyntax? Made(
        MethodDeclarationSyntax method, INamedTypeSymbol type, SemanticModel model, System.Threading.CancellationToken cancellationToken)
    {
        SyntaxNode? body = (SyntaxNode?)method.Body ?? method.ExpressionBody;
        if (body is null)
        {
            return null;
        }

        var made = body.DescendantNodes()
            .OfType<BaseObjectCreationExpressionSyntax>()
            .Where(c => SymbolEqualityComparer.Default.Equals(model.GetTypeInfo(c, cancellationToken).Type, type))
            .Take(2)
            .ToList();

        if (made.Count != 1 || made[0].ArgumentList is { Arguments.Count: > 0 })
        {
            return null;
        }

        return model.GetSymbolInfo(made[0], cancellationToken).Symbol is IMethodSymbol { Parameters.Length: 0 } constructor &&
               IsEmpty(constructor, cancellationToken)
            ? made[0]
            : null;
    }

    // The implicit constructor, or one that does nothing; a body that sets members is not read.
    private static bool IsEmpty(IMethodSymbol constructor, System.Threading.CancellationToken cancellationToken) =>
        constructor.IsImplicitlyDeclared ||
        constructor.DeclaringSyntaxReferences.Select(r => r.GetSyntax(cancellationToken)).OfType<ConstructorDeclarationSyntax>()
            .All(static c => c is { Initializer: null, ExpressionBody: null, Body.Statements.Count: 0 });

    /// <summary>What one factory sets, read conservatively: false from <see cref="Reads" /> means it cannot be told.</summary>
    private sealed class Setting(INamedTypeSymbol type, SemanticModel model, System.Threading.CancellationToken cancellationToken)
    {
        private readonly HashSet<IMethodSymbol> _visited = new(SymbolEqualityComparer.Default);

        public HashSet<string> Names { get; } = new(System.StringComparer.Ordinal);

        public bool Reads(BaseObjectCreationExpressionSyntax made, MethodDeclarationSyntax method)
        {
            foreach (var assigned in made.Initializer?.Expressions ?? default)
            {
                if (assigned is AssignmentExpressionSyntax { Left: IdentifierNameSyntax name })
                {
                    Names.Add(name.Identifier.ValueText);
                }
            }

            return made.Parent switch
            {
                ArrowExpressionClauseSyntax or ReturnStatementSyntax => ReturnsOnly(method, made),
                EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax held } => ReadsLocal(method, held),
                _ => false,
            };
        }

        // `return new X { … };` and nothing else returned.
        private static bool ReturnsOnly(MethodDeclarationSyntax method, BaseObjectCreationExpressionSyntax made) =>
            method.Body is null || method.Body.DescendantNodes().OfType<ReturnStatementSyntax>().All(r => r.Expression == made);

        // `var chip = new Chip { … }; chip.Valid = …; chip.Check(); return chip;`
        private bool ReadsLocal(MethodDeclarationSyntax method, VariableDeclaratorSyntax held)
        {
            if (method.Body is not { } body || model.GetDeclaredSymbol(held, cancellationToken) is not ILocalSymbol local ||
                !body.DescendantNodes().OfType<ReturnStatementSyntax>().All(r => r.Expression is IdentifierNameSyntax n && Is(n, local)))
            {
                return false;
            }

            return body.DescendantNodes().OfType<IdentifierNameSyntax>().Where(n => Is(n, local)).All(ReadsUse);
        }

        private bool ReadsUse(IdentifierNameSyntax use)
        {
            if (use.Parent is ReturnStatementSyntax)
            {
                return true;
            }

            if (use.Parent is not MemberAccessExpressionSyntax access || access.Expression != use)
            {
                return false;   // handed on, captured or reassigned: what it is set to cannot be told
            }

            if ((access.Parent is AssignmentExpressionSyntax assignment && assignment.Left == access) || IsTupleTarget(access))
            {
                Names.Add(access.Name.Identifier.ValueText);
                return true;
            }

            if (access.Parent is InvocationExpressionSyntax call && call.Expression == access)
            {
                return model.GetSymbolInfo(call, cancellationToken).Symbol is IMethodSymbol called && ReadsCall(called, 0);
            }

            return model.GetSymbolInfo(access, cancellationToken).Symbol is IPropertySymbol or IFieldSymbol;   // a read
        }

        // What a method of the type, called on the new one, assigns: `Valid = …` / `this.Valid = …`, and the type's own
        // methods it calls in turn.
        private bool ReadsCall(IMethodSymbol called, int depth)
        {
            // A base's method, or an extension, cannot reach a private or init setter of the type: it sets none of them.
            if (!SymbolEqualityComparer.Default.Equals(called.ContainingType, type))
            {
                return true;
            }

            if (called.IsStatic || depth > MaxCallDepth)
            {
                return false;
            }

            if (!_visited.Add(called.OriginalDefinition))
            {
                return true;
            }

            if (called.DeclaringSyntaxReferences.Length != 1 ||
                called.DeclaringSyntaxReferences[0].GetSyntax(cancellationToken) is not MethodDeclarationSyntax declaration ||
                ((SyntaxNode?)declaration.Body ?? declaration.ExpressionBody) is not { } body)
            {
                return false;
            }

            var calledModel = model.Compilation.GetSemanticModel(declaration.SyntaxTree);
            foreach (var node in body.DescendantNodes())
            {
                switch (node)
                {
                    case AssignmentExpressionSyntax { Left: IdentifierNameSyntax name }:
                        Names.Add(name.Identifier.ValueText);
                        break;
                    case AssignmentExpressionSyntax { Left: MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } access }:
                        Names.Add(access.Name.Identifier.ValueText);
                        break;
                    case AssignmentExpressionSyntax { Left: TupleExpressionSyntax tuple }:
                        AddTupleTargets(tuple);
                        break;
                    case InvocationExpressionSyntax call when calledModel.GetSymbolInfo(call, cancellationToken).Symbol is IMethodSymbol { IsStatic: false } inner &&
                                                              SymbolEqualityComparer.Default.Equals(inner.ContainingType, type) &&
                                                              !ReadsCall(inner, depth + 1):
                        return false;
                }
            }

            return true;
        }

        // `(Name, Size) = (name, size);` and `(this.Name, …) = …`: each member the tuple writes, nested tuples too.
        private void AddTupleTargets(TupleExpressionSyntax tuple)
        {
            foreach (var target in tuple.Arguments.Select(static a => a.Expression))
            {
                switch (target)
                {
                    case IdentifierNameSyntax name:
                        Names.Add(name.Identifier.ValueText);
                        break;
                    case MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } access:
                        Names.Add(access.Name.Identifier.ValueText);
                        break;
                    case TupleExpressionSyntax nested:
                        AddTupleTargets(nested);
                        break;
                }
            }
        }

        // `(chip.Valid, chip.Size) = (…)`: the member is one target of a tuple assignment.
        private static bool IsTupleTarget(ExpressionSyntax access)
        {
            SyntaxNode node = access;
            while (node.Parent is ArgumentSyntax { Parent: TupleExpressionSyntax tuple })
            {
                if (tuple.Parent is AssignmentExpressionSyntax assignment && assignment.Left == tuple)
                {
                    return true;
                }

                node = tuple;
            }

            return false;
        }

        private bool Is(IdentifierNameSyntax name, ILocalSymbol local) =>
            string.Equals(name.Identifier.ValueText, local.Name, System.StringComparison.Ordinal) &&
            SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(name, cancellationToken).Symbol, local);
    }
}
