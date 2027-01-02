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

// Quick-fix for RASK332 (a component resolves a server-only service). `Current.Service<StandTalk>().AtStand(id)` becomes
// `talk.AtStand(id)`, and the component takes `StandTalk talk` in its primary constructor — the one it has, or a new one. A
// parameter of that type already there is used as it is. Withheld where the constructor cannot be the primary one (a
// constructor written out, or a primary one in another part of the class), and for a DbContext, which a component is never
// handed (RASK331), and anywhere but the render path — Render and what it calls synchronously — since a handler, hook or
// lambda may resolve on purpose each time it runs.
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
            !OnRenderPath(call, component, model, context.CancellationToken) ||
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

    // Only a call made while the component renders — in Render, or in a member of the component it calls synchronously — is
    // offered the fix: there the service is wanted once per component, which is what the constructor gives. Anywhere else (a
    // handler, a hook, a lambda, a local function, an initializer) the call may resolve on purpose each time it runs; moving it
    // would change its scope silently, so only the diagnostic is left there.
    private static bool OnRenderPath(SyntaxNode call, INamedTypeSymbol component, SemanticModel model, CancellationToken token)
    {
        var scope = call.Ancestors().FirstOrDefault(static n => n is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or
            BaseMethodDeclarationSyntax or AccessorDeclarationSyntax or BasePropertyDeclarationSyntax or VariableDeclaratorSyntax);
        var member = scope switch
        {
            BaseMethodDeclarationSyntax method => model.GetDeclaredSymbol(method, token),
            AccessorDeclarationSyntax accessor when accessor.IsKind(SyntaxKind.GetAccessorDeclaration) => model.GetDeclaredSymbol(accessor, token),
            PropertyDeclarationSyntax { ExpressionBody: { } body } property when body.Span.Contains(call.Span) =>
                model.GetDeclaredSymbol(property, token)?.GetMethod,
            _ => null,
        };

        return member is not null && RenderPath(component, model.Compilation, token).Contains(member);
    }

    // Render, and what it calls of the component's own without awaiting it or handing it on (a method group passed along runs later).
    private static HashSet<ISymbol> RenderPath(INamedTypeSymbol component, Compilation compilation, CancellationToken token)
    {
        var path = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
        var pending = new Stack<IMethodSymbol>(
            component.GetMembers("Render").OfType<IMethodSymbol>().Where(static m => m is { IsStatic: false, IsOverride: true, Parameters.Length: 0 }));
        while (pending.Count > 0)
        {
            var method = pending.Pop();
            if (!path.Add(method))
            {
                continue;
            }

            foreach (var called in method.DeclaringSyntaxReferences.SelectMany(r => Called(r.GetSyntax(token), component, compilation, token)))
            {
                pending.Push(called);
            }
        }

        return path;
    }

    private static IEnumerable<IMethodSymbol> Called(SyntaxNode body, INamedTypeSymbol component, Compilation compilation, CancellationToken token)
    {
        var model = compilation.GetSemanticModel(body.SyntaxTree);
        return body
            .DescendantNodes(static n => n is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax))
            .OfType<SimpleNameSyntax>()
            .Select(name => (Name: name, Symbol: model.GetSymbolInfo(name, token).Symbol))
            .Select(found => found.Symbol switch
            {
                IMethodSymbol method when IsInvoked(found.Name) => method,
                IPropertySymbol { GetMethod: { } getter } => getter,
                _ => null,
            })
            .OfType<IMethodSymbol>()
            .Where(m => SymbolEqualityComparer.Default.Equals(m.ContainingType.OriginalDefinition, component.OriginalDefinition) &&
                        !m.IsAsync && m.ReturnType is not { Name: "Task" or "ValueTask" })
            .Select(static m => m.OriginalDefinition);
    }

    private static bool IsInvoked(SimpleNameSyntax name)
    {
        ExpressionSyntax called = name.Parent is MemberAccessExpressionSyntax access && access.Name == name ? access : name;
        return called.Parent is InvocationExpressionSyntax invocation && invocation.Expression == called;
    }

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

        // `class Board : Component` → `class Board(StandTalk talk) : Component`: the space after the name moves after the list.
        var anchor = updated.TypeParameterList is { } generic ? generic.GetLastToken() : updated.Identifier;
        var trailing = anchor.TrailingTrivia;
        var added = ParameterList(SingletonSeparatedList(parameter)).WithTrailingTrivia(trailing);
        updated = updated.TypeParameterList is { } typeParameters
            ? updated.WithTypeParameterList(typeParameters.WithGreaterThanToken(typeParameters.GreaterThanToken.WithTrailingTrivia()))
            : updated.WithIdentifier(updated.Identifier.WithTrailingTrivia());
        return root.ReplaceNode(holder, updated.WithParameterList(added));
    }

    // `StandTalk` → `standTalk`, `IShippingRows` → `shippingRows`.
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
