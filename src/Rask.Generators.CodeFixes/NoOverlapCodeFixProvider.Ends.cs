using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Editing;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Rask.Generators.CodeFixes;

// The two-ends overload: `b.NoOverlap(x => x.Room, x => x.StartsAt, x => x.EndsAt, "…")` over two properties of the row
// becomes a range of its own, `record BookingPeriod(DateTime StartsAt, DateTime? EndsAt) : Range(StartsAt, EndsAt),
// Exclusive<Room>`, held as `Period` where they were and stored in their columns (`b.ComplexProperty(x => x.Period, …)`),
// each end read as before through it (`public DateTime StartsAt => Period.StartsAt`).
//
// Offered only where Configure states both columns' names (`b.Property(x => x.StartsAt).HasColumnName("…")`): a column named
// by the app's naming rule would be named again after the range's path, and the migration would rename it. Each of those
// lines moves onto the range's member, whatever else it says (a precision, a conversion). A write to an end is the app's to
// change: `Period = new(from, to)`.
public sealed partial class NoOverlapCodeFixProvider
{
    private const string RangeProperty = "Period";

    // What the two-ends fix writes: the two ends, the range's type and marker, the lines that name their columns.
    private sealed class EndsPlan(
        IPropertySymbol start, IPropertySymbol end, string rangeType, string marker, ExpressionStatementSyntax startColumn, ExpressionStatementSyntax endColumn)
    {
        public IPropertySymbol Start { get; } = start;

        public IPropertySymbol End { get; } = end;

        public string RangeType { get; } = rangeType;

        public string Marker { get; } = marker;

        public ExpressionStatementSyntax StartColumn { get; } = startColumn;

        public ExpressionStatementSyntax EndColumn { get; } = endColumn;
    }

    private static EndsPlan? PlanEnds(MemberAccessExpressionSyntax access, InvocationExpressionSyntax call, SemanticModel model, CancellationToken token)
    {
        var arguments = call.ArgumentList.Arguments;
        if (arguments.Count is not (3 or 4) || Steps(call) is not { } steps || call.Parent is not MemberAccessExpressionSyntax and not ExpressionStatementSyntax ||
            model.GetSymbolInfo(access, token).Symbol is not null ||
            model.GetTypeInfo(access.Expression, token).Type is not INamedTypeSymbol { Name: "EntityTypeBuilder", TypeArguments.Length: 1 } builder ||
            builder.TypeArguments[0] is not INamedTypeSymbol entity ||
            call.FirstAncestorOrSelf<TypeDeclarationSyntax>() is not { } holder ||
            !SymbolEqualityComparer.Default.Equals(model.GetDeclaredSymbol(holder, token), entity) ||
            Named(arguments[0].Expression) is not { } keys ||
            Named(arguments[1].Expression) is not { Count: 1 } starts || Named(arguments[2].Expression) is not { Count: 1 } ends ||
            Property(entity, starts[0]) is not { SetMethod: not null } start || Property(entity, ends[0]) is not { SetMethod: not null } end ||
            !SymbolEqualityComparer.Default.Equals(Held(start.Type), Held(end.Type)) || Held(start.Type).SpecialType == SpecialType.System_String ||
            entity.GetMembers(RangeProperty).Length > 0 ||
            call.FirstAncestorOrSelf<MethodDeclarationSyntax>() is not { Body: { } body } ||
            ColumnLine(body, start.Name, model, token) is not { } startColumn || ColumnLine(body, end.Name, model, token) is not { } endColumn ||
            MarkerOf(entity, keys, steps, model) is not { } marker)
        {
            return null;
        }

        return new EndsPlan(start, end, entity.Name + RangeProperty, marker, startColumn, endColumn);
    }

    // `b.Property(x => x.StartsAt).HasColumnName("…")…;`: the statement that names the end's column, or null.
    private static ExpressionStatementSyntax? ColumnLine(BlockSyntax body, string end, SemanticModel model, CancellationToken token) =>
        body.Statements.OfType<ExpressionStatementSyntax>().FirstOrDefault(statement =>
            PropertyCall(statement.Expression) is { } property &&
            Named(property.ArgumentList.Arguments[0].Expression) is { Count: 1 } named && string.Equals(named[0], end, StringComparison.Ordinal) &&
            statement.Expression.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().Any(i =>
                i.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "HasColumnName" } &&
                model.GetSymbolInfo(i, token).Symbol is not null));

    // The innermost call of a chain, when it is `<builder>.Property(…)` with one argument.
    private static InvocationExpressionSyntax? PropertyCall(ExpressionSyntax chain)
    {
        var current = chain;
        while (current is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax step } invocation)
        {
            if (step.Expression is IdentifierNameSyntax && string.Equals(step.Name.Identifier.ValueText, "Property", StringComparison.Ordinal))
            {
                return invocation.ArgumentList.Arguments.Count == 1 ? invocation : null;
            }

            current = step.Expression;
        }

        return null;
    }

    private static async Task<Solution> FixEndsAsync(Document document, InvocationExpressionSyntax call, EndsPlan plan, CancellationToken token)
    {
        var editor = await DocumentEditor.CreateAsync(document, token).ConfigureAwait(false);
        if (await DeclarationOf(plan.Start, token).ConfigureAwait(false) is not { } start ||
            await DeclarationOf(plan.End, token).ConfigureAwait(false) is not { } end ||
            start.SyntaxTree != editor.OriginalRoot.SyntaxTree || end.SyntaxTree != editor.OriginalRoot.SyntaxTree ||
            call.FirstAncestorOrSelf<ExpressionStatementSyntax>() is not { } rule ||
            start.FirstAncestorOrSelf<TypeDeclarationSyntax>() is not { } entity)
        {
            return document.Project.Solution;
        }

        var builder = ((MemberAccessExpressionSyntax)call.Expression).Expression.ToString();
        var row = Parameter(call.ArgumentList.Arguments[1].Expression) ?? "x";
        var mapping = ParseStatement(
                builder + ".ComplexProperty(" + row + " => " + row + "." + RangeProperty + ", r =>" + "\n" + "{" + "\n" +
                "    " + OnMember(plan.StartColumn, plan.Start.Name) + "\n" +
                "    " + OnMember(plan.EndColumn, plan.End.Name) + "\n" + "});")
            .WithLeadingTrivia(rule.GetLeadingTrivia())
            .WithTrailingTrivia(rule.GetTrailingTrivia())
            .WithAdditionalAnnotations(Microsoft.CodeAnalysis.Formatting.Formatter.Annotation);
        editor.ReplaceNode(rule, mapping);
        editor.RemoveNode(plan.StartColumn, SyntaxRemoveOptions.KeepNoTrivia);
        editor.RemoveNode(plan.EndColumn, SyntaxRemoveOptions.KeepNoTrivia);

        // The ends are read as before, through the range; the range is the one stored property.
        var held = ParseMemberDeclaration("public " + plan.RangeType + " " + RangeProperty + " { get; private set; } = null!;")!
            .WithLeadingTrivia(start.GetLeadingTrivia())
            .WithTrailingTrivia(ElasticCarriageReturnLineFeed);
        editor.InsertBefore(start, held);
        editor.ReplaceNode(start, Forwarding(start));
        editor.ReplaceNode(end, Forwarding(end));

        var range = ParseMemberDeclaration(
                "public sealed partial record " + plan.RangeType + "(" + start.Type.WithoutTrivia() + " " + plan.Start.Name + ", " +
                end.Type.WithoutTrivia() + " " + plan.End.Name + ") : Range(" + plan.Start.Name + ", " + plan.End.Name + "), " + plan.Marker + ";")!
            .WithLeadingTrivia(ElasticCarriageReturnLineFeed)
            .WithTrailingTrivia(ElasticCarriageReturnLineFeed);
        editor.InsertAfter(entity, range);

        if (editor.GetChangedRoot() is not CompilationUnitSyntax unit)
        {
            return document.Project.Solution;
        }

        if (!unit.Usings.Any(static u => string.Equals(u.Name?.ToString(), ValuesNamespace, StringComparison.Ordinal)))
        {
            unit = unit.AddUsings(UsingDirective(ParseName(ValuesNamespace)).WithTrailingTrivia(ElasticCarriageReturnLineFeed));
        }

        return document.Project.Solution.WithDocumentSyntaxRoot(document.Id, unit);
    }

    private static async Task<PropertyDeclarationSyntax?> DeclarationOf(IPropertySymbol property, CancellationToken token) =>
        property.DeclaringSyntaxReferences.FirstOrDefault() is { } reference
            ? await reference.GetSyntaxAsync(token).ConfigureAwait(false) as PropertyDeclarationSyntax
            : null;

    // `b.Property(x => x.StartsAt).HasColumnName("starts_at");` → `r.Property(p => p.StartsAt).HasColumnName("starts_at");`
    private static string OnMember(ExpressionStatementSyntax line, string end)
    {
        var property = PropertyCall(line.Expression)!;
        var moved = line.Expression.ReplaceNode(
            property,
            ParseExpression("r.Property(p => p." + end + ")"));
        return moved.WithoutTrivia() + ";";
    }

    // `public DateTime StartsAt { get; private set; }` → `public DateTime StartsAt => Period.StartsAt;`
    private static PropertyDeclarationSyntax Forwarding(PropertyDeclarationSyntax end) =>
        end.WithAccessorList(null)
            .WithInitializer(null)
            .WithExpressionBody(ArrowExpressionClause(ParseExpression(RangeProperty + "." + end.Identifier.ValueText)))
            .WithSemicolonToken(Token(SyntaxKind.SemicolonToken))
            .WithTrailingTrivia(end.GetTrailingTrivia());

    private static string? Parameter(ExpressionSyntax lambda) => lambda switch
    {
        SimpleLambdaExpressionSyntax simple => simple.Parameter.Identifier.ValueText,
        ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters.Count: 1 } parenthesized => parenthesized.ParameterList.Parameters[0].Identifier.ValueText,
        _ => null,
    };
}
