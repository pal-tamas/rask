using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Rask.Generators.CodeFixes;

// Quick-fix for RASK332 (a component resolves a server-only service). `Current.Service<PumpTalk>().AtPump(id)` becomes
// `talk.AtPump(id)`, and the component takes `PumpTalk talk` in its primary constructor — the one it has, or a new one. A
// parameter of that type already there is used as it is. Withheld where the constructor cannot be the primary one (a
// constructor written out, or a primary one in another part of the class), and for a DbContext, which a component is never
// handed (RASK331), and where the call runs per event (a lambda, a local function, a handler or hook).
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ServiceParameterCodeFixProvider))]
[Shared]
public sealed class ServiceParameterCodeFixProvider : CodeFixProvider
{
    // The analyzer's property key (Rask.Batteries.Generators' BrowserReadinessAnalyzer), repeated: this assembly cannot reference it.
    private const string ServiceProperty = "Service";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK332"];

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var diagnostic = context.Diagnostics[0];
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var model = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null || model is null ||
            !diagnostic.Properties.TryGetValue(ServiceProperty, out var service) || service is null ||
            root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true).FirstAncestorOrSelf<InvocationExpressionSyntax>() is not { } call ||
            call.FirstAncestorOrSelf<ClassDeclarationSyntax>() is not { } holder ||
            model.GetDeclaredSymbol(holder, context.CancellationToken) is not { } component ||
            model.GetSymbolInfo(call, context.CancellationToken).Symbol is not IMethodSymbol { TypeArguments.Length: 1 } method ||
            IsDbContext(method.TypeArguments[0]) ||
            InEventScope(call, model, context.CancellationToken) ||
            Plan(component, holder, method.TypeArguments[0], context.CancellationToken) is not { } plan)
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                "Take it as a constructor parameter",
                _ => Task.FromResult(context.Document.WithSyntaxRoot(Fix(root, call, holder, service, plan))),
                "RASK332_ConstructorParameter"),
            diagnostic);
    }

    // A call that runs per event — in a lambda, a local function, or an async or Task-returning method (a handler, a hook) —
    // may resolve on purpose each time it runs; the constructor resolves once per component. Only the diagnostic is left there.
    private static bool InEventScope(SyntaxNode call, SemanticModel model, CancellationToken token) =>
        call.Ancestors().Any(node => node switch
        {
            AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax => true,
            MethodDeclarationSyntax declared => declared.Modifiers.Any(SyntaxKind.AsyncKeyword) || ReturnsTask(declared, model, token),
            _ => false,
        });

    private static bool ReturnsTask(MethodDeclarationSyntax declared, SemanticModel model, CancellationToken token) =>
        model.GetDeclaredSymbol(declared, token)?.ReturnType is { Name: "Task" or "ValueTask" } returned &&
        returned.ContainingNamespace?.ToDisplayString() == "System.Threading.Tasks";

    // The parameter's name, and whether this declaration gains it.
    private static (string Name, bool Add)? Plan(INamedTypeSymbol component, ClassDeclarationSyntax holder, ITypeSymbol type, CancellationToken token)
    {
        var primary = component.InstanceConstructors.FirstOrDefault(c => c.DeclaringSyntaxReferences.Any(r => r.GetSyntax(token) is TypeDeclarationSyntax));
        if (primary?.Parameters.FirstOrDefault(p => SymbolEqualityComparer.Default.Equals(p.Type, type)) is { } handed)
        {
            return (handed.Name, false);
        }

        var written = component.InstanceConstructors.Any(c => !c.IsImplicitlyDeclared && !SymbolEqualityComparer.Default.Equals(c, primary));
        if (written || (primary is not null && holder.ParameterList is null))
        {
            return null;
        }

        var taken = new HashSet<string>(component.GetMembers().Select(static m => m.Name), StringComparer.Ordinal);
        if (primary is not null)
        {
            taken.UnionWith(primary.Parameters.Select(static p => p.Name));
        }

        var name = NameFor(type);
        var candidate = name;
        var n = 2;
        while (taken.Contains(candidate) || SyntaxFacts.GetKeywordKind(candidate) != SyntaxKind.None)
        {
            candidate = name + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            n++;
        }

        return (candidate, true);
    }

    private static SyntaxNode Fix(SyntaxNode root, InvocationExpressionSyntax call, ClassDeclarationSyntax holder, string service, (string Name, bool Add) plan)
    {
        var updated = holder.ReplaceNode(call, IdentifierName(plan.Name).WithTriviaFrom(call));
        if (!plan.Add)
        {
            return root.ReplaceNode(holder, updated);
        }

        var parameter = Parameter(Identifier(plan.Name)).WithType(ParseTypeName(service).WithTrailingTrivia(Space));
        if (updated.ParameterList is { } list)
        {
            var separators = list.Parameters.Count == 0
                ? list.Parameters.GetSeparators()
                : list.Parameters.GetSeparators().Append(Token(SyntaxKind.CommaToken).WithTrailingTrivia(Space));
            var separated = SeparatedList(list.Parameters.Append(parameter), separators);
            return root.ReplaceNode(holder, updated.WithParameterList(list.WithParameters(separated)));
        }

        // `class Board : Component` → `class Board(PumpTalk talk) : Component`: the space after the name moves after the list.
        var anchor = updated.TypeParameterList is { } generic ? generic.GetLastToken() : updated.Identifier;
        var trailing = anchor.TrailingTrivia;
        var added = ParameterList(SingletonSeparatedList(parameter)).WithTrailingTrivia(trailing);
        updated = updated.TypeParameterList is { } typeParameters
            ? updated.WithTypeParameterList(typeParameters.WithGreaterThanToken(typeParameters.GreaterThanToken.WithTrailingTrivia()))
            : updated.WithIdentifier(updated.Identifier.WithTrailingTrivia());
        return root.ReplaceNode(holder, updated.WithParameterList(added));
    }

    // `PumpTalk` → `pumpTalk`, `IRefundRows` → `refundRows`.
    private static string NameFor(ITypeSymbol type)
    {
        var name = type.Name;
        if (type.TypeKind == TypeKind.Interface && name.Length > 1 && name[0] == 'I' && char.IsUpper(name[1]))
        {
            name = name.Substring(1);
        }

        return name.Length == 0 ? "service" : char.ToLowerInvariant(name[0]) + name.Substring(1);
    }

    private static bool IsDbContext(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol { Name: "IDbContextFactory", Arity: 1 } ||
            type.AllInterfaces.Any(static i => i is { Name: "IDbContextFactory", Arity: 1 }))
        {
            return true;
        }

        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current is { Name: "DbContext" } && current.ContainingNamespace?.ToDisplayString() is "Microsoft.EntityFrameworkCore")
            {
                return true;
            }
        }

        return false;
    }
}
