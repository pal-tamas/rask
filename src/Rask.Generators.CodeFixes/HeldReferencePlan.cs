using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.Simplification;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     The edits that turn one id held by hand into a <c>BelongsTo</c>, across the solution — or none, when one use of the
///     id could not keep its meaning.
/// </summary>
/// <remarks>
///     <para>Each use of the id, by what it is:</para>
///     <list type="bullet">
///         <item><c>VehicleId = id</c> (or in an initializer) — <c>Vehicle = id</c>: a typed id converts by itself; a plain
///         key is made one with <c>BelongsTo.Of</c>.</item>
///         <item><c>x.VehicleId == id</c>, <c>!= null</c> — <c>x.Vehicle == id</c>, which a query reads as the column.</item>
///         <item><c>HasOne&lt;Vehicle&gt;().WithMany().HasForeignKey(x =&gt; x.VehicleId)</c> — gone, or
///         <c>Reference(x =&gt; x.Vehicle)</c> keeping what follows it (an <c>OnDelete</c> other than NoAction, a constraint
///         name); a lone <c>HasIndex(x =&gt; x.VehicleId)</c> — gone, the relationship's index is the same one.</item>
///         <item>Inside any other configuration lambda — <c>HasIndex(x =&gt; new { x.Pump, x.VehicleId })</c>,
///         <c>Property(x =&gt; x.VehicleId).HasColumnName(…)</c> — the reference: <c>x.Vehicle</c>.</item>
///         <item>The generated form model's <c>VehicleId</c> — its <c>Vehicle</c>, the name the model carries it under now.</item>
///         <item>Any other read — <c>x.Vehicle?.Id</c> (<c>x.Vehicle.Id</c> for a required one).</item>
///     </list>
///     <para>
///         Withheld for a read inside a query other than a comparison, a comparison of a plain key or with another
///         reference inside one, <c>nameof</c>, a compound assignment, a plain optional key assigned a nullable value, an
///         id carrying attributes, an initializer or an accessor body, a navigation used elsewhere, or a type split across
///         files.
///     </para>
/// </remarks>
internal sealed class HeldReferencePlan
{
    private readonly Solution _solution;
    private readonly Dictionary<DocumentId, Dictionary<SyntaxNode, SyntaxNode?>> _edits = [];

    private HeldReferencePlan(Solution solution) => _solution = solution;

    /// <summary>Plans the move, or answers null when one use cannot follow it.</summary>
    public static async Task<HeldReferencePlan?> MakeAsync(
        Document document, PropertyDeclarationSyntax node, string navigation, string target, CancellationToken cancellationToken)
    {
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (model?.GetDeclaredSymbol(node, cancellationToken) is not { } property ||
            property.ContainingType.DeclaringSyntaxReferences.Length > 1 ||
            model.Compilation.GetTypeByMetadataName("Rask.Data.BelongsTo`1") is null ||
            model.Compilation.GetTypeByMetadataName(target) is not { } aggregate ||
            !IsPlainId(node))
        {
            return null;
        }

        var optional = property.Type.NullableAnnotation == NullableAnnotation.Annotated ||
                       property.Type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T };
        var key = property.Type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0]
            : property.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
        var move = new Move(property, aggregate, key, navigation, optional, IsTypedId(key));

        var plan = new HeldReferencePlan(document.Project.Solution);
        plan.Edit(document.Id, node, Declaration(node, move));
        return await plan.PlanNavigationAsync(document, move, cancellationToken).ConfigureAwait(false) &&
               await plan.PlanUsesAsync(property, move, cancellationToken).ConfigureAwait(false) &&
               await plan.PlanFormModelAsync(document, move, cancellationToken).ConfigureAwait(false)
            ? plan
            : null;
    }

    /// <summary>The solution with every edit made.</summary>
    public async Task<Solution> ApplyAsync(CancellationToken cancellationToken)
    {
        var solution = _solution;
        foreach (var pair in _edits)
        {
            var (id, edits) = (pair.Key, pair.Value);
            if (solution.GetDocument(id) is not { } document ||
                await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root)
            {
                continue;
            }

            // A use inside a statement that goes, or inside a call that is rewritten whole, goes with it.
            var outermost = edits.Keys.Where(n => !n.Ancestors().Any(edits.ContainsKey)).ToList();
            var gone = new SyntaxAnnotation("RASK196_Gone");
            root = root.ReplaceNodes(outermost, (original, _) => edits[original] ?? original.WithAdditionalAnnotations(gone));
            root = root.RemoveNodes(root.GetAnnotatedNodes(gone), SyntaxRemoveOptions.KeepNoTrivia) ?? root;
            solution = solution.WithDocumentSyntaxRoot(id, root);
        }

        return solution;
    }

    private void Edit(DocumentId document, SyntaxNode node, SyntaxNode? replacement)
    {
        if (!_edits.TryGetValue(document, out var edits))
        {
            _edits[document] = edits = [];
        }

        edits[node] = replacement;
    }

    // A hand-written navigation of the reference's name goes, used nowhere but in a relationship the move rewrites.
    private async Task<bool> PlanNavigationAsync(Document document, Move move, CancellationToken cancellationToken)
    {
        foreach (var member in move.Property.ContainingType.GetMembers(move.Navigation))
        {
            if (member.DeclaringSyntaxReferences.FirstOrDefault() is not { } reference ||
                await reference.GetSyntaxAsync(cancellationToken).ConfigureAwait(false) is not PropertyDeclarationSyntax declaration ||
                declaration.AttributeLists.Count > 0 || HasBody(declaration))
            {
                return false;
            }

            var uses = await UsesAsync(member, cancellationToken).ConfigureAwait(false);
            if (!uses.TrueForAll(static use => use.Node.Ancestors().OfType<InvocationExpressionSyntax>().Any(static i => Is(i, "HasOne"))))
            {
                return false;
            }

            Edit(document.Id, declaration, null);
        }

        return true;
    }

    private async Task<bool> PlanUsesAsync(IPropertySymbol property, Move move, CancellationToken cancellationToken)
    {
        var uses = await UsesAsync(property, cancellationToken).ConfigureAwait(false);
        return uses.TrueForAll(use => Plan(use, move));
    }

    // The generated form model carries the reference under its own name now: what the app wrote against `model.VehicleId`.
    private async Task<bool> PlanFormModelAsync(Document document, Move move, CancellationToken cancellationToken)
    {
        var compilation = await document.Project.GetCompilationAsync(cancellationToken).ConfigureAwait(false);
        var entity = move.Property.ContainingType;
        var name = (entity.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() + "." : "") + entity.MetadataName + "Model";
        if (compilation?.GetTypeByMetadataName(name)?.GetMembers(move.Property.Name).OfType<IPropertySymbol>().FirstOrDefault() is not { } field)
        {
            return true;
        }

        foreach (var use in await UsesAsync(field, cancellationToken).ConfigureAwait(false))
        {
            Edit(use.Document, use.Node, Renamed(use.Node, move.Navigation));
        }

        return true;
    }

    private bool Plan(Use use, Move move)
    {
        var name = use.Node;
        var access = name.Parent is MemberAccessExpressionSyntax member && member.Name == name ? (ExpressionSyntax)member : name;
        var outer = Outer(access);

        if (name.Ancestors().OfType<InvocationExpressionSyntax>().Any(static i => i.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" }))
        {
            return false;
        }

        if (Relationship(name) is { } chain)
        {
            return PlanRelationship(use, chain, move);
        }

        if (Configured(name) is { } configuration)
        {
            PlanConfiguration(use, configuration, move);
            return true;
        }

        if (outer.Parent is AssignmentExpressionSyntax assignment && assignment.Left == outer)
        {
            return PlanAssignment(use, assignment, move);
        }

        var inQuery = InExpressionTree(access, use.Model);
        if (outer.Parent is BinaryExpressionSyntax binary && binary.Kind() is SyntaxKind.EqualsExpression or SyntaxKind.NotEqualsExpression)
        {
            var other = binary.Left == outer ? binary.Right : binary.Left;
            if (move.Typed && !(inQuery && SameReference(other, move.Property, use.Model)))
            {
                Edit(use.Document, name, Renamed(name, move.Navigation));
                return true;
            }

            if (inQuery)
            {
                return false;
            }
        }

        if (inQuery)
        {
            return false;
        }

        Edit(use.Document, access, Read(access, move));
        return true;
    }

    // `b.HasOne<Vehicle>().WithMany().HasForeignKey(x => x.VehicleId)`, and what follows it in the statement.
    private bool PlanRelationship(Use use, InvocationExpressionSyntax foreignKey, Move move)
    {
        if (foreignKey.ArgumentList.Arguments.Count != 1 ||
            foreignKey.ArgumentList.Arguments[0].Expression is not SimpleLambdaExpressionSyntax { Body: MemberAccessExpressionSyntax } lambda ||
            foreignKey.Expression is not MemberAccessExpressionSyntax { Expression: InvocationExpressionSyntax withMany } ||
            !Is(withMany, "WithMany") || withMany.ArgumentList.Arguments.Count != 0 ||
            withMany.Expression is not MemberAccessExpressionSyntax { Expression: InvocationExpressionSyntax hasOne } ||
            !Is(hasOne, "HasOne") ||
            hasOne.Expression is not MemberAccessExpressionSyntax { Expression: var receiver } ||
            foreignKey.FirstAncestorOrSelf<ExpressionStatementSyntax>() is not { } statement)
        {
            return false;
        }

        // What the statement says after the foreign key: nothing, or only the NoAction Rask says itself, and it goes.
        var after = Calls(statement.Expression).SkipWhile(c => c != foreignKey).Skip(1).ToList();
        if (after.Count == 0 || (after.Count == 1 && Is(after[0], "OnDelete") && after[0].ArgumentList.Arguments.Count == 1 &&
                                 after[0].ArgumentList.Arguments[0].Expression.ToString().EndsWith("NoAction", StringComparison.Ordinal)))
        {
            Edit(use.Document, statement, null);
            return true;
        }

        var parameter = lambda.Parameter.Identifier.ValueText;
        var reference = SyntaxFactory.ParseExpression($"{receiver}.Reference({parameter} => {parameter}.{move.Navigation})")
            .WithTriviaFrom(foreignKey);
        Edit(use.Document, foreignKey, reference);
        return true;
    }

    // `HasIndex(x => x.VehicleId)` alone goes; inside any other configuration lambda the id is the reference.
    private void PlanConfiguration(Use use, InvocationExpressionSyntax configuration, Move move)
    {
        if (Is(configuration, "HasIndex") &&
            configuration.Parent is ExpressionStatementSyntax statement &&
            configuration.ArgumentList.Arguments.Count == 1 &&
            configuration.ArgumentList.Arguments[0].Expression is SimpleLambdaExpressionSyntax { Body: MemberAccessExpressionSyntax body } &&
            body.Name == use.Node)
        {
            Edit(use.Document, statement, null);
            return;
        }

        Edit(use.Document, use.Node, Renamed(use.Node, move.Navigation));
    }

    // `VehicleId = id` — `Vehicle = id`; a plain key is made a reference first.
    private bool PlanAssignment(Use use, AssignmentExpressionSyntax assignment, Move move)
    {
        if (!assignment.IsKind(SyntaxKind.SimpleAssignmentExpression))
        {
            return false;
        }

        Edit(use.Document, use.Node, Renamed(use.Node, move.Navigation));
        if (move.Typed)
        {
            return true;
        }

        var given = use.Model.GetTypeInfo(assignment.Right).Type;
        if (given is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } ||
            (given is { IsReferenceType: true } && given.NullableAnnotation == NullableAnnotation.Annotated) ||
            assignment.Right.IsKind(SyntaxKind.NullLiteralExpression))
        {
            return assignment.Right.IsKind(SyntaxKind.NullLiteralExpression) && move.Optional;
        }

        // `BelongsTo.Of<Driver, int>(driver)`, named as the file can name it.
        var at = assignment.SpanStart;
        var of = use.Model.Compilation.GetTypeByMetadataName("Rask.Data.BelongsTo") is { } factory
            ? factory.ToMinimalDisplayString(use.Model, at)
            : "global::Rask.Data.BelongsTo";
        var made = SyntaxFactory.ParseExpression(
                of + ".Of<" + move.Aggregate.ToMinimalDisplayString(use.Model, at) + ", " + move.Key.ToMinimalDisplayString(use.Model, at) + ">(" +
                assignment.Right.WithoutTrivia() + ")")
            .WithTriviaFrom(assignment.Right);
        Edit(use.Document, assignment.Right, made);
        return true;
    }

    private async Task<List<Use>> UsesAsync(ISymbol symbol, CancellationToken cancellationToken)
    {
        var uses = new List<Use>();
        foreach (var found in await SymbolFinder.FindReferencesAsync(symbol, _solution, cancellationToken).ConfigureAwait(false))
        {
            foreach (var location in found.Locations)
            {
                // A generated file is generated again.
                if (location.Document is SourceGeneratedDocument || location.IsImplicit ||
                    await location.Document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root ||
                    await location.Document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is not { } model ||
                    root.FindNode(location.Location.SourceSpan, getInnermostNodeForTie: true) is not IdentifierNameSyntax name)
                {
                    continue;
                }

                uses.Add(new Use(location.Document.Id, name, model));
            }
        }

        return uses;
    }

    private static PropertyDeclarationSyntax Declaration(PropertyDeclarationSyntax node, Move move)
    {
        // `global::Rask.Data.BelongsTo<global::Fleet.Vehicle>`, reduced by the simplifier where the namespaces are imported.
        TypeSyntax type = SyntaxFactory.ParseTypeName(
                "global::Rask.Data.BelongsTo<" + move.Aggregate.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + ">")
            .WithAdditionalAnnotations(Simplifier.Annotation);
        if (move.Optional)
        {
            type = SyntaxFactory.NullableType(type);
        }

        var accessors = SyntaxFactory.AccessorList(SyntaxFactory.List(
            [
                SyntaxFactory.AccessorDeclaration(SyntaxKind.GetAccessorDeclaration).WithSemicolonToken(SyntaxFactory.Token(SyntaxKind.SemicolonToken)),
                SyntaxFactory.AccessorDeclaration(SyntaxKind.SetAccessorDeclaration)
                    .WithModifiers(SyntaxFactory.TokenList(SyntaxFactory.Token(SyntaxKind.PrivateKeyword)))
                    .WithSemicolonToken(SyntaxFactory.Token(SyntaxKind.SemicolonToken)),
            ])).NormalizeWhitespace();

        return SyntaxFactory.PropertyDeclaration(type.WithTrailingTrivia(SyntaxFactory.Space), SyntaxFactory.Identifier(move.Navigation).WithTrailingTrivia(SyntaxFactory.Space))
            .WithModifiers(node.Modifiers)
            .WithAccessorList(accessors)
            .WithLeadingTrivia(node.GetLeadingTrivia())
            .WithTrailingTrivia(node.GetTrailingTrivia());
    }

    private static IdentifierNameSyntax Renamed(IdentifierNameSyntax name, string to) =>
        name.WithIdentifier(SyntaxFactory.Identifier(name.Identifier.LeadingTrivia, to, name.Identifier.TrailingTrivia));

    // `x.VehicleId` — `x.Vehicle?.Id`, or `x.Vehicle.Id` for a required one; parenthesized where more is read off it.
    private static ExpressionSyntax Read(ExpressionSyntax access, Move move)
    {
        var holder = access is MemberAccessExpressionSyntax member ? member.Expression.WithoutTrivia() + "." : "";
        var read = holder + move.Navigation + (move.Optional ? "?.Id" : ".Id");
        var expression = SyntaxFactory.ParseExpression(
            access.Parent is MemberAccessExpressionSyntax or ConditionalAccessExpressionSyntax or ElementAccessExpressionSyntax or InvocationExpressionSyntax &&
            move.Optional
                ? "(" + read + ")"
                : read);
        return expression.WithTriviaFrom(access);
    }

    // `HasForeignKey(…)` of a HasOne…WithMany…HasForeignKey chain the use sits in.
    private static InvocationExpressionSyntax? Relationship(IdentifierNameSyntax name) =>
        name.Ancestors().OfType<InvocationExpressionSyntax>().FirstOrDefault() is { } call && Is(call, "HasForeignKey")
            ? call
            : null;

    // The configuration call whose lambda the use sits in: `HasIndex`, `Property`, `NoOverlap`, ….
    private static InvocationExpressionSyntax? Configured(IdentifierNameSyntax name) =>
        name.Ancestors().OfType<LambdaExpressionSyntax>().FirstOrDefault() is { Parent: ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax call } } &&
        NameOf(call) is "HasIndex" or "Property" or "NoOverlap" or "HasAlternateKey" or "HasKey" or "Unique" or "Covering"
            ? call
            : null;

    private static Stack<InvocationExpressionSyntax> Calls(ExpressionSyntax expression)
    {
        var calls = new Stack<InvocationExpressionSyntax>();
        for (var current = expression; current is InvocationExpressionSyntax call; current = (call.Expression as MemberAccessExpressionSyntax)?.Expression)
        {
            calls.Push(call);
        }

        return calls;
    }

    private static bool Is(InvocationExpressionSyntax call, string name) => string.Equals(NameOf(call), name, StringComparison.Ordinal);

    private static string? NameOf(InvocationExpressionSyntax call) => call.Expression switch
    {
        MemberAccessExpressionSyntax { Name: var name } => name.Identifier.ValueText,
        SimpleNameSyntax name => name.Identifier.ValueText,
        _ => null,
    };

    // A use's whole expression: `x.VehicleId` out of any parentheses.
    private static ExpressionSyntax Outer(ExpressionSyntax access)
    {
        var outer = access;
        while (outer.Parent is ParenthesizedExpressionSyntax parenthesized)
        {
            outer = parenthesized;
        }

        return outer;
    }

    private static bool InExpressionTree(SyntaxNode node, SemanticModel model) =>
        node.Ancestors().OfType<LambdaExpressionSyntax>().Any(lambda =>
            model.GetTypeInfo(lambda).ConvertedType is INamedTypeSymbol { OriginalDefinition: var definition } &&
            string.Equals(definition.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat).Replace("global::", ""), "System.Linq.Expressions.Expression<TDelegate>", StringComparison.Ordinal));

    private static bool SameReference(ExpressionSyntax other, IPropertySymbol property, SemanticModel model) =>
        SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(other).Symbol, property);

    // `{ get; private set; }`, `{ get; }`, `{ get; private init; }`: nothing on it but what the reference repeats.
    private static bool IsPlainId(PropertyDeclarationSyntax node) =>
        node.AttributeLists.Count == 0 &&
        node.Initializer is null &&
        node.AccessorList is { } accessors &&
        !HasBody(node) &&
        accessors.Accessors.All(static a => a.Keyword.IsKind(SyntaxKind.GetKeyword) || a.Modifiers.Any(static m => m.IsKind(SyntaxKind.PrivateKeyword)));

    private static bool HasBody(PropertyDeclarationSyntax node) =>
        node.ExpressionBody is not null ||
        node.AccessorList?.Accessors.Any(static a => a.Body is not null || a.ExpressionBody is not null) == true;

    // A typed id converts to its reference by itself: a record struct of the app's, not a plain key.
    private static bool IsTypedId(ITypeSymbol key) =>
        key is INamedTypeSymbol { IsRecord: true, IsValueType: true, SpecialType: SpecialType.None } named &&
        !string.Equals(named.ContainingNamespace?.ToDisplayString(), "System", StringComparison.Ordinal);

    private sealed class Move(IPropertySymbol property, INamedTypeSymbol aggregate, ITypeSymbol key, string navigation, bool optional, bool typed)
    {
        public IPropertySymbol Property { get; } = property;

        public INamedTypeSymbol Aggregate { get; } = aggregate;

        public ITypeSymbol Key { get; } = key;

        public string Navigation { get; } = navigation;

        public bool Optional { get; } = optional;

        public bool Typed { get; } = typed;
    }

    private sealed class Use(DocumentId document, IdentifierNameSyntax node, SemanticModel model)
    {
        public DocumentId Document { get; } = document;

        public IdentifierNameSyntax Node { get; } = node;

        public SemanticModel Model { get; } = model;
    }
}
