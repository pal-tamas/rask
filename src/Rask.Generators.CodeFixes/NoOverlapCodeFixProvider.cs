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
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     The builder's <c>NoOverlap(…)</c> is gone: the range says it of itself. <c>b.NoOverlap(x =&gt; x.Room, x =&gt; x.Period, "…")</c>
///     → <c>record Period(DateTime From, DateTime? To) : Range(From, To), IExclusive&lt;Room&gt;;</c>, the line gone.
/// </summary>
/// <remarks>
///     There is no RASK id to hang this on: the method no longer exists, so the old call meets the compiler's CS1061. Offered
///     for <c>NoOverlap(key, range, message)</c> over a range record of the app's, whose key names properties the row holds
///     by a type of their own — a <c>BelongsTo&lt;X&gt;</c> (<c>X</c>), the tenant column (the tenant the row's
///     <c>IBelongsTo&lt;T&gt;</c> names), or a value no other property of the row holds — with at most
///     <c>.WithinRootTenant()</c> or <c>.AcrossTenants("…")</c> after it. A <c>.Where(…)</c>, the two-ends overload, or a key
///     the type cannot say is left to the hand: the rule's meaning would change.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(NoOverlapCodeFixProvider))]
[Shared]
public sealed class NoOverlapCodeFixProvider : CodeFixProvider
{
    private const string Method = "NoOverlap";
    private const string ValuesNamespace = "Rask.Values";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["CS1061"];

    public override FixAllProvider? GetFixAllProvider() => null;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var model = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        var diagnostic = context.Diagnostics[0];
        if (root?.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true)
                .FirstAncestorOrSelf<MemberAccessExpressionSyntax>() is not { Name.Identifier.ValueText: Method, Parent: InvocationExpressionSyntax call } access ||
            model is null || Plan(access, call, model, context.CancellationToken) is not { } plan)
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create("Say " + plan.Marker + " on " + plan.Range.Name, ct => FixAsync(context.Document, call, plan, ct), "NoOverlap_IExclusive"),
            diagnostic);
    }

    private static FixPlan? Plan(MemberAccessExpressionSyntax access, InvocationExpressionSyntax call, SemanticModel model, CancellationToken token)
    {
        if (call.ArgumentList.Arguments.Count != 3 || Steps(call) is not { } steps ||
            model.GetTypeInfo(access.Expression, token).Type is not INamedTypeSymbol { Name: "EntityTypeBuilder", TypeArguments.Length: 1 } builder ||
            builder.TypeArguments[0] is not INamedTypeSymbol entity ||
            Named(call.ArgumentList.Arguments[1].Expression) is not { Count: 1 } ranged ||
            Property(entity, ranged[0]) is not { } rangeProperty ||
            Held(rangeProperty.Type) is not INamedTypeSymbol { DeclaringSyntaxReferences.Length: > 0 } range ||
            !range.Locations.Any(static l => l.IsInSource) ||
            Named(call.ArgumentList.Arguments[0].Expression) is not { } keys)
        {
            return null;
        }

        var scope = new List<string>();
        foreach (var key in keys)
        {
            if (ScopeOf(entity, key) is not { } type)
            {
                return null;
            }

            scope.Add(type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat));
        }

        if (steps.Contains("WithinRootTenant"))
        {
            if (TenantOf(entity) is not { } tenant)
            {
                return null;
            }

            scope.Insert(0, tenant.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat));
        }

        scope = [.. scope.Distinct(StringComparer.Ordinal)];
        var marker = scope.Count == 0 ? "IExclusive" : "IExclusive<" + string.Join(", ", scope) + ">";
        return new FixPlan(range, marker);
    }

    // The steps after `NoOverlap(…)`, when each is one the fix can carry: none, WithinRootTenant(), AcrossTenants("…").
    private static List<string>? Steps(InvocationExpressionSyntax call)
    {
        var steps = new List<string>();
        SyntaxNode current = call;
        while (current.Parent is MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax next } step)
        {
            if (step.Name.Identifier.ValueText is not ("WithinRootTenant" or "AcrossTenants"))
            {
                return null;
            }

            steps.Add(step.Name.Identifier.ValueText);
            current = next;
        }

        return current.Parent is ExpressionStatementSyntax or ArrowExpressionClauseSyntax { Parent: MethodDeclarationSyntax } ? steps : null;
    }

    // `x => x.A`, `x => new { x.A, x.B }`: the members named; null for any other shape.
    private static List<string>? Named(ExpressionSyntax expression)
    {
        var body = expression switch
        {
            SimpleLambdaExpressionSyntax simple => simple.ExpressionBody,
            ParenthesizedLambdaExpressionSyntax parenthesized => parenthesized.ExpressionBody,
            _ => null,
        };

        if (body is null)
        {
            return null;
        }

        IEnumerable<ExpressionSyntax> members = body is AnonymousObjectCreationExpressionSyntax anonymous
            ? anonymous.Initializers.Select(static i => i.Expression)
            : [body];
        var names = new List<string>();
        foreach (var member in members)
        {
            if (member is not MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax } named)
            {
                return null;
            }

            names.Add(named.Name.Identifier.ValueText);
        }

        return names;
    }

    // What a key part is as a type argument: a BelongsTo<X>'s X, the tenant of the tenant column, or a value type no other
    // property of the row holds.
    private static ITypeSymbol? ScopeOf(INamedTypeSymbol entity, string key)
    {
        if (string.Equals(key, "TenantId", StringComparison.Ordinal))
        {
            return TenantOf(entity);
        }

        if (Property(entity, key) is not { } property)
        {
            return null;
        }

        var type = Held(property.Type);
        if (type is INamedTypeSymbol { Name: "BelongsTo", TypeArguments.Length: 1 } reference)
        {
            return reference.TypeArguments[0];
        }

        var holders = entity.GetMembers().OfType<IPropertySymbol>()
            .Count(p => !p.IsStatic && SymbolEqualityComparer.Default.Equals(Held(p.Type), type));
        return holders == 1 && type.SpecialType == SpecialType.None && type is INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct } ? type : null;
    }

    private static INamedTypeSymbol? TenantOf(INamedTypeSymbol entity) =>
        entity.AllInterfaces.FirstOrDefault(static i => i is { Name: "IBelongsTo", TypeArguments.Length: 1 })?.TypeArguments[0] as INamedTypeSymbol;

    private static IPropertySymbol? Property(INamedTypeSymbol entity, string name) =>
        entity.GetMembers(name).OfType<IPropertySymbol>().FirstOrDefault(static p => !p.IsStatic);

    private static ITypeSymbol Held(ITypeSymbol type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0]
            : type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);

    private static async Task<Solution> FixAsync(Document document, InvocationExpressionSyntax call, FixPlan plan, CancellationToken token)
    {
        var solution = document.Project.Solution;
        var location = plan.Range.Locations.First(static l => l.IsInSource);
        if (location.SourceTree is not { } tree || solution.GetDocument(tree) is not { } rangeDocument)
        {
            return solution;
        }

        // The range is marked before the line goes, so it is found again wherever the removal moved it.
        var mark = new SyntaxAnnotation();
        var rangeRoot = await rangeDocument.GetSyntaxRootAsync(token).ConfigureAwait(false);
        if (rangeRoot?.FindNode(location.SourceSpan, getInnermostNodeForTie: true).FirstAncestorOrSelf<TypeDeclarationSyntax>() is not { } marked)
        {
            return solution;
        }

        var original = solution;
        solution = solution.WithDocumentSyntaxRoot(rangeDocument.Id, rangeRoot.ReplaceNode(marked, marked.WithAdditionalAnnotations(mark)));
        var root = await solution.GetDocument(document.Id)!.GetSyntaxRootAsync(token).ConfigureAwait(false);
        if (root?.FindNode(call.Span, getInnermostNodeForTie: true) is not { } found || Line(found) is not { } line)
        {
            return original;
        }

        solution = solution.WithDocumentSyntaxRoot(document.Id, root.RemoveNode(line, SyntaxRemoveOptions.KeepNoTrivia)!);
        var unit = (CompilationUnitSyntax?)await solution.GetDocument(rangeDocument.Id)!.GetSyntaxRootAsync(token).ConfigureAwait(false);
        if (unit?.GetAnnotatedNodes(mark).OfType<TypeDeclarationSyntax>().FirstOrDefault() is not { } declaration)
        {
            return original;
        }

        var fixedUnit = unit.ReplaceNode(declaration, BaseListEdit.Appended(declaration, ParseTypeName(plan.Marker)));
        if (!fixedUnit.Usings.Any(static u => string.Equals(u.Name?.ToString(), ValuesNamespace, StringComparison.Ordinal)) &&
            !fixedUnit.Members.OfType<BaseNamespaceDeclarationSyntax>().Any(static n => n.Name.ToString().StartsWith(ValuesNamespace, StringComparison.Ordinal)))
        {
            fixedUnit = fixedUnit.AddUsings(UsingDirective(ParseName(ValuesNamespace)).WithTrailingTrivia(ElasticCarriageReturnLineFeed));
        }

        return solution.WithDocumentSyntaxRoot(rangeDocument.Id, fixedUnit);
    }

    // What goes with the rule: its statement, or a Configure that is nothing but it.
    private static SyntaxNode? Line(SyntaxNode call)
    {
        var top = call.FirstAncestorOrSelf<InvocationExpressionSyntax>() as ExpressionSyntax;
        while (top?.Parent is MemberAccessExpressionSyntax or InvocationExpressionSyntax)
        {
            top = (ExpressionSyntax)top.Parent;
        }

        return top?.Parent switch
        {
            ExpressionStatementSyntax statement => statement,
            ArrowExpressionClauseSyntax { Parent: MethodDeclarationSyntax method } => method,
            _ => null,
        };
    }

    private sealed class FixPlan(INamedTypeSymbol range, string marker)
    {
        public INamedTypeSymbol Range { get; } = range;

        public string Marker { get; } = marker;
    }
}
