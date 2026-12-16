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
///     → <c>record Period(DateTime From, DateTime? To) : Range(From, To), Exclusive&lt;Room&gt;;</c>, the line gone;
///     <c>b.NoOverlap(x =&gt; x.ChipCode, x =&gt; x.Period, "…").WithinRootTenant()</c> → <c>Exclusive&lt;ChipCode, Tenant&gt;</c>.
/// </summary>
/// <remarks>
///     There is no RASK id to hang this on: the method no longer exists, so the old call meets the compiler's CS1061. Offered
///     for <c>NoOverlap(key, range)</c> and <c>NoOverlap(key, range, message)</c> (a sentence or a <c>held =&gt; …</c>, which the
///     catalog's <c>ValidationOverlapsWith</c> now says) over a range record of the app's, whose key names properties the row
///     holds by a type of their own — a <c>BelongsTo&lt;X&gt;</c> (<c>X</c>), the tenant column (the tenant the row's
///     <c>IBelongsTo&lt;T&gt;</c> names), or a value no other property of the row holds — with at most
///     <c>.WithinRootTenant()</c> (the tenant last: the row's own, or on a child its root's) or <c>.AcrossTenants("…")</c>
///     after it. The two-ends overload, <c>NoOverlap(key, x =&gt; x.StartsAt, x =&gt; x.EndsAt, …)</c>, gets a range written
///     for it over the two columns as the entity's Configure names them (<c>PlanEnds</c>). A <c>.Where(…)</c>, or a key the
///     type cannot say, is left to the hand: the rule's meaning would change. Fix all carries every rule of the scope it
///     can, one after another.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(NoOverlapCodeFixProvider))]
[Shared]
public sealed partial class NoOverlapCodeFixProvider : CodeFixProvider
{
    private const string Method = "NoOverlap";
    private const string ValuesNamespace = "Rask.Values";
    private const string EquivalenceKey = "NoOverlap_Exclusive";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["CS1061"];

    public override FixAllProvider GetFixAllProvider() => new MoveAll();

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var model = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        var diagnostic = context.Diagnostics[0];
        if (root?.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true)
                .FirstAncestorOrSelf<MemberAccessExpressionSyntax>() is not { Name.Identifier.ValueText: Method, Parent: InvocationExpressionSyntax call } access ||
            model is null)
        {
            return;
        }

        if (Plan(access, call, model, context.CancellationToken) is not { } plan)
        {
            if (PlanEnds(access, call, model, context.CancellationToken) is { } ends)
            {
                context.RegisterCodeFix(
                    CodeAction.Create("Hold " + ends.Start.Name + " and " + ends.End.Name + " as " + ends.RangeType + ", saying " + ends.Marker,
                        ct => FixEndsAsync(context.Document, call, ends, ct), EquivalenceKey),
                    diagnostic);
            }

            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create("Say " + plan.Marker + " on " + plan.Range.Name, ct => FixAsync(context.Document, call, plan, ct), EquivalenceKey),
            diagnostic);
    }

    private static FixPlan? Plan(MemberAccessExpressionSyntax access, InvocationExpressionSyntax call, SemanticModel model, CancellationToken token)
    {
        if (call.ArgumentList.Arguments.Count is not (2 or 3) || Steps(call) is not { } steps ||
            model.GetSymbolInfo(access, token).Symbol is not null ||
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

        return MarkerOf(entity, keys, steps, model) is { } marker ? new FixPlan(range, marker) : null;
    }

    // `Exclusive<…>` of the key's types — the tenant last for WithinRootTenant() — or null for a key the type cannot say.
    private static string? MarkerOf(INamedTypeSymbol entity, List<string> keys, List<string> steps, SemanticModel model)
    {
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
            if ((TenantOf(entity) ?? RootTenantOf(entity, model.Compilation)) is not { } tenant)
            {
                return null;
            }

            scope.Add(tenant.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat));
        }

        scope = [.. scope.Distinct(StringComparer.Ordinal)];
        return scope.Count == 0 ? "Exclusive" : "Exclusive<" + string.Join(", ", scope) + ">";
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

    // A child has no tenant of its own: it keeps its root's, the tenant of the one aggregate of the app's that holds it.
    private static INamedTypeSymbol? RootTenantOf(INamedTypeSymbol child, Compilation compilation)
    {
        var tenants = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        foreach (var type in Types(compilation.Assembly.GlobalNamespace))
        {
            if (TenantOf(type) is { } tenant &&
                type.GetMembers().OfType<IPropertySymbol>().Any(p => !p.IsStatic && Holds(p.Type, child)))
            {
                tenants.Add(tenant);
            }
        }

        return tenants.Count == 1 ? tenants.First() : null;
    }

    // `Child`, `Child?`, `HasMany<Child>`, `List<Child>`, `Child[]`: a member that holds the child.
    private static bool Holds(ITypeSymbol type, INamedTypeSymbol child) =>
        SymbolEqualityComparer.Default.Equals(Held(type), child) ||
        (type is IArrayTypeSymbol array && SymbolEqualityComparer.Default.Equals(Held(array.ElementType), child)) ||
        (type is INamedTypeSymbol { TypeArguments.Length: 1 } generic && SymbolEqualityComparer.Default.Equals(Held(generic.TypeArguments[0]), child));

    private static IEnumerable<INamedTypeSymbol> Types(INamespaceSymbol space)
    {
        foreach (var member in space.GetMembers())
        {
            if (member is INamespaceSymbol inner)
            {
                foreach (var type in Types(inner))
                {
                    yield return type;
                }
            }
            else if (member is INamedTypeSymbol type)
            {
                yield return type;
            }
        }
    }

    private static IPropertySymbol? Property(INamedTypeSymbol entity, string name) =>
        entity.GetMembers(name).OfType<IPropertySymbol>().FirstOrDefault(static p => !p.IsStatic);

    private static ITypeSymbol Held(ITypeSymbol type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0]
            : type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);

    private static Task<Solution> FixAsync(Document document, InvocationExpressionSyntax call, FixPlan plan, CancellationToken token) =>
        FixAsync(document.Project.Solution, document.Id, call, plan, token);

    private static async Task<Solution> FixAsync(Solution solution, DocumentId documentId, InvocationExpressionSyntax call, FixPlan plan, CancellationToken token)
    {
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
        var root = await solution.GetDocument(documentId)!.GetSyntaxRootAsync(token).ConfigureAwait(false);
        if (root?.FindNode(call.Span, getInnermostNodeForTie: true) is not { } found || Line(found) is not { } line)
        {
            return original;
        }

        solution = solution.WithDocumentSyntaxRoot(documentId, root.RemoveNode(line, SyntaxRemoveOptions.KeepNoTrivia)!);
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

    // Fix all: every old rule of the scope the fix can carry, one after another, each over the solution the last one left —
    // two rules may mark one range, or sit in one Configure.
    private sealed class MoveAll : FixAllProvider
    {
        public override IEnumerable<FixAllScope> GetSupportedFixAllScopes() => [FixAllScope.Document, FixAllScope.Project, FixAllScope.Solution];

        public override Task<CodeAction?> GetFixAsync(FixAllContext fixAllContext)
        {
            var documents = fixAllContext.Scope switch
            {
                FixAllScope.Document when fixAllContext.Document is { } document => new List<DocumentId> { document.Id },
                FixAllScope.Project => fixAllContext.Project.DocumentIds.ToList(),
                FixAllScope.Solution => fixAllContext.Solution.Projects.SelectMany(static p => p.DocumentIds).ToList(),
                _ => new List<DocumentId>(),
            };

            return Task.FromResult<CodeAction?>(documents.Count == 0
                ? null
                : CodeAction.Create("Say Exclusive<…> on every range", ct => FixAllAsync(fixAllContext.Solution, documents, ct), EquivalenceKey));
        }

        // The first old rule in the document the fix can carry, or null when none is left.
        private static async Task<(InvocationExpressionSyntax Call, FixPlan Plan)?> NextAsync(Document document, CancellationToken token)
        {
            var root = await document.GetSyntaxRootAsync(token).ConfigureAwait(false);
            var model = await document.GetSemanticModelAsync(token).ConfigureAwait(false);
            if (root is null || model is null)
            {
                return null;
            }

            foreach (var access in root.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
            {
                if (access is { Name.Identifier.ValueText: Method, Parent: InvocationExpressionSyntax call } &&
                    Plan(access, call, model, token) is { } plan)
                {
                    return (call, plan);
                }
            }

            return null;
        }

        private static async Task<Solution> FixAllAsync(Solution solution, List<DocumentId> documents, CancellationToken token)
        {
            foreach (var id in documents)
            {
                // Each fix removes its rule, so the next pass finds the next one; a fix that changes nothing ends the document.
                for (var pass = 0; pass < 256 && solution.GetDocument(id) is { } document; pass++)
                {
                    if (await NextAsync(document, token).ConfigureAwait(false) is not { } found)
                    {
                        break;
                    }

                    var next = await FixAsync(solution, id, found.Call, found.Plan, token).ConfigureAwait(false);
                    if (next == solution)
                    {
                        break;
                    }

                    solution = next;
                }
            }

            return solution;
        }
    }

    private sealed class FixPlan(INamedTypeSymbol range, string marker)
    {
        public INamedTypeSymbol Range { get; } = range;

        public string Marker { get; } = marker;
    }
}
