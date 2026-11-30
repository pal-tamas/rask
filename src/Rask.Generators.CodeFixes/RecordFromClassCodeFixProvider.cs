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
using Microsoft.CodeAnalysis.FindSymbols;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK199 — a plain holder of data whose members start as <c>= null!</c> becomes a positional record, and every
///     place it is made with it: <c>public sealed class ExportRow { public string Plate { get; set; } = null!; … }</c> →
///     <c>public sealed record ExportRow(string Plate, string Company);</c>, <c>new ExportRow { Plate = p, Company = c }</c>
///     → <c>new ExportRow(p, c)</c>.
/// </summary>
/// <remarks>
///     Offered only where the whole solution can be rewritten: every <c>new</c> of the class sets every member in its
///     initializer and takes no arguments, no member is written anywhere else, and the class is a type argument of
///     nothing but a collection or a task — <c>DbSet&lt;X&gt;</c>, <c>Get&lt;X&gt;()</c> or <c>Deserialize&lt;X&gt;</c>
///     may need its parameterless constructor. No Fix all: one class at a time.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RecordFromClassCodeFixProvider))]
[Shared]
public sealed class RecordFromClassCodeFixProvider : CodeFixProvider
{
    private static readonly ImmutableHashSet<string> HarmlessGenerics = ImmutableHashSet.Create(
        System.StringComparer.Ordinal,
        "List", "IList", "IReadOnlyList", "ICollection", "IReadOnlyCollection", "IEnumerable", "IAsyncEnumerable",
        "HashSet", "ISet", "Task", "ValueTask", "Func", "Action", "ImmutableArray");

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK199"];

    public override FixAllProvider? GetFixAllProvider() => null;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var diagnostic = context.Diagnostics[0];
        if (!diagnostic.Properties.TryGetValue("Fix", out var listed) || listed is null || !listed.Split(',').Contains("Record", System.StringComparer.Ordinal))
        {
            return;
        }

        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var model = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        if (root?.FindNode(diagnostic.Location.SourceSpan).FirstAncestorOrSelf<ClassDeclarationSyntax>() is not { } declaration ||
            model?.GetDeclaredSymbol(declaration, context.CancellationToken) is not { } type)
        {
            return;
        }

        var plan = await PlanAsync(context.Document.Project.Solution, type, declaration, context.CancellationToken).ConfigureAwait(false);
        if (plan is null)
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create("Make it a positional record", ct => ApplyAsync(context.Document.Project.Solution, plan, ct), "RASK199_Record"),
            diagnostic);
    }

    // What the conversion rewrites: the class, and every `new` of it, by document.
    private sealed class Plan(DocumentId declared, ClassDeclarationSyntax declaration, List<IPropertySymbol> members, List<(DocumentId Document, BaseObjectCreationExpressionSyntax Made)> made)
    {
        public DocumentId Declared { get; } = declared;

        public ClassDeclarationSyntax Declaration { get; } = declaration;

        public List<IPropertySymbol> Members { get; } = members;

        public List<(DocumentId Document, BaseObjectCreationExpressionSyntax Made)> Made { get; } = made;
    }

    private static async Task<Plan?> PlanAsync(Solution solution, INamedTypeSymbol type, ClassDeclarationSyntax declaration, CancellationToken cancellationToken)
    {
        var members = type.GetMembers().OfType<IPropertySymbol>().ToList();
        var made = new List<(DocumentId Document, BaseObjectCreationExpressionSyntax Made)>();
        if (!await MadeByNameAsync(solution, type, members, made, cancellationToken).ConfigureAwait(false) ||
            !await MadeImplicitlyAsync(solution, type, members, made, cancellationToken).ConfigureAwait(false) ||
            await WrittenElsewhereAsync(solution, members, made, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return solution.GetDocumentId(declaration.SyntaxTree) is { } declared ? new Plan(declared, declaration, members, made) : null;
    }

    // Every place the class is named: a `new` that sets every member, or a use a record does not change.
    private static async Task<bool> MadeByNameAsync(
        Solution solution, INamedTypeSymbol type, List<IPropertySymbol> members, List<(DocumentId Document, BaseObjectCreationExpressionSyntax Made)> made, CancellationToken cancellationToken)
    {
        foreach (var location in (await SymbolFinder.FindReferencesAsync(type, solution, cancellationToken).ConfigureAwait(false)).SelectMany(static r => r.Locations))
        {
            var node = await NodeAsync(location.Location, cancellationToken).ConfigureAwait(false);
            if (node.Parent is ObjectCreationExpressionSyntax creation && creation.Type == node)
            {
                if (!SetsEvery(creation, members))
                {
                    return false;
                }

                made.Add((location.Document.Id, creation));
            }
            else if (!IsHarmless(node))
            {
                return false;
            }
        }

        return true;
    }

    // `ExportRow row = new() { … }` names no type: found by its type.
    private static async Task<bool> MadeImplicitlyAsync(
        Solution solution, INamedTypeSymbol type, List<IPropertySymbol> members, List<(DocumentId Document, BaseObjectCreationExpressionSyntax Made)> made, CancellationToken cancellationToken)
    {
        foreach (var document in solution.Projects.SelectMany(static p => p.Documents))
        {
            var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
            var implicitNew = root?.DescendantNodes().OfType<ImplicitObjectCreationExpressionSyntax>().ToList() ?? [];
            if (implicitNew.Count == 0)
            {
                continue;
            }

            var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
            foreach (var creation in implicitNew.Where(c => SymbolEqualityComparer.Default.Equals(model?.GetTypeInfo(c, cancellationToken).Type, type)))
            {
                if (!SetsEvery(creation, members))
                {
                    return false;
                }

                made.Add((document.Id, creation));
            }
        }

        return true;
    }

    // A member written anywhere but the initializers the conversion turns into arguments.
    private static async Task<bool> WrittenElsewhereAsync(
        Solution solution, List<IPropertySymbol> members, List<(DocumentId Document, BaseObjectCreationExpressionSyntax Made)> made, CancellationToken cancellationToken)
    {
        foreach (var member in members)
        {
            foreach (var location in (await SymbolFinder.FindReferencesAsync(member, solution, cancellationToken).ConfigureAwait(false)).SelectMany(static r => r.Locations))
            {
                var node = await NodeAsync(location.Location, cancellationToken).ConfigureAwait(false);
                if (IsWritten(node) && !made.Exists(m => m.Made.Initializer?.Span.Contains(node.Span) == true))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static async Task<SyntaxNode> NodeAsync(Location location, CancellationToken cancellationToken) =>
        (await location.SourceTree!.GetRootAsync(cancellationToken).ConfigureAwait(false)).FindNode(location.SourceSpan);

    // `new X { A = a, B = b }`: no arguments, and every member set once, by a plain assignment.
    private static bool SetsEvery(BaseObjectCreationExpressionSyntax creation, List<IPropertySymbol> members)
    {
        if (creation.ArgumentList is { Arguments.Count: > 0 } || creation.Initializer is not { } initializer)
        {
            return false;
        }

        var names = initializer.Expressions
            .Select(static e => e is AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.SimpleAssignmentExpression, Left: IdentifierNameSyntax name } ? name.Identifier.ValueText : null)
            .ToList();
        return names.TrueForAll(static n => n is not null) &&
               names.Distinct(System.StringComparer.Ordinal).Count() == names.Count &&
               members.TrueForAll(m => names.Contains(m.Name, System.StringComparer.Ordinal)) &&
               names.Count == members.Count;
    }

    // A reference that a positional record does not change: a declared type, a cast, a collection's or a task's type argument.
    private static bool IsHarmless(SyntaxNode node)
    {
        if (node.Parent is TypeOfExpressionSyntax)
        {
            return false;
        }

        for (var current = node; current.Parent is not null; current = current.Parent)
        {
            if (current.Parent is TypeArgumentListSyntax { Parent: GenericNameSyntax generic } && !HarmlessGenerics.Contains(generic.Identifier.ValueText))
            {
                return false;
            }

            if (current.Parent is not (TypeArgumentListSyntax or GenericNameSyntax or QualifiedNameSyntax or ArrayTypeSyntax or NullableTypeSyntax))
            {
                return true;
            }
        }

        return true;
    }

    private static bool IsWritten(SyntaxNode node)
    {
        var expression = node.Parent is MemberAccessExpressionSyntax access && access.Name == node ? (SyntaxNode)access : node;
        return expression.Parent switch
        {
            AssignmentExpressionSyntax assignment => assignment.Left == expression,
            PrefixUnaryExpressionSyntax or PostfixUnaryExpressionSyntax => true,
            ArgumentSyntax argument => !argument.RefKindKeyword.IsKind(SyntaxKind.None),
            _ => false,
        };
    }

    private static async Task<Solution> ApplyAsync(Solution solution, Plan plan, CancellationToken cancellationToken)
    {
        var order = plan.Members.Select(static m => m.Name).ToList();
        var byDocument = plan.Made.GroupBy(static m => m.Document).ToDictionary(static g => g.Key, static g => g.Select(static m => (SyntaxNode)m.Made).ToList());
        if (!byDocument.ContainsKey(plan.Declared))
        {
            byDocument[plan.Declared] = [];
        }

        foreach (var entry in byDocument)
        {
            var document = solution.GetDocument(entry.Key)!;
            var root = (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false))!;
            var targets = entry.Key == plan.Declared ? entry.Value.Append(plan.Declaration) : entry.Value;
            root = root.ReplaceNodes(targets, (original, current) => original == plan.Declaration
                ? Record((ClassDeclarationSyntax)current)
                : Arguments((BaseObjectCreationExpressionSyntax)current, order));
            solution = solution.WithDocumentSyntaxRoot(entry.Key, root);
        }

        return solution;
    }

    // The class as a positional record: each property a parameter, in the order declared.
    private static RecordDeclarationSyntax Record(ClassDeclarationSyntax declaration)
    {
        var parameters = declaration.Members.OfType<PropertyDeclarationSyntax>()
            .Select(static p => Parameter(p.Identifier.WithoutTrivia()).WithType(p.Type.WithoutTrivia().WithTrailingTrivia(Space)));
        return RecordDeclaration(Token(SyntaxKind.RecordKeyword), declaration.Identifier.WithoutTrivia())
            .WithAttributeLists(declaration.AttributeLists)
            .WithModifiers(declaration.Modifiers)
            .WithKeyword(Token(SyntaxKind.RecordKeyword).WithTrailingTrivia(Space))
            .WithParameterList(ParameterList(SeparatedList(parameters)))
            .WithSemicolonToken(Token(SyntaxKind.SemicolonToken))
            .WithLeadingTrivia(declaration.GetLeadingTrivia())
            .WithTrailingTrivia(declaration.CloseBraceToken.TrailingTrivia);
    }

    // `new ExportRow { Plate = p, Company = c }` → `new ExportRow(p, c)`; named where the initializer set them in another order.
    private static ExpressionSyntax Arguments(BaseObjectCreationExpressionSyntax creation, List<string> order)
    {
        var assignments = creation.Initializer!.Expressions.Cast<AssignmentExpressionSyntax>().ToList();
        var inOrder = assignments.Select(static a => ((IdentifierNameSyntax)a.Left).Identifier.ValueText).SequenceEqual(order, System.StringComparer.Ordinal);
        var arguments = ArgumentList(SeparatedList(assignments.Select(a => inOrder
            ? Argument(a.Right.WithoutTrivia())
            : Argument(a.Right.WithoutTrivia()).WithNameColon(NameColon(((IdentifierNameSyntax)a.Left).Identifier.ValueText)))));
        ExpressionSyntax rewritten = creation switch
        {
            ObjectCreationExpressionSyntax named => named.WithType(named.Type.WithoutTrailingTrivia()).WithArgumentList(arguments).WithInitializer(null),
            _ => ((ImplicitObjectCreationExpressionSyntax)creation).WithArgumentList(arguments).WithInitializer(null),
        };
        return rewritten.WithTriviaFrom(creation);
    }
}
