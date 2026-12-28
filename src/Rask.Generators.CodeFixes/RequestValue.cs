using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Rask.Generators.Shared;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     What an argument of a listed entry is as the member of the request: the value a value object holds
///     (<c>ProductName.Create("Tea")</c> → <c>"Tea"</c>, <c>name</c> → <c>name.Value</c>), a value object of several values as its
///     group, rows as the request's own rows, anything else as it is written.
/// </summary>
/// <param name="request">The request the member is of; its groups and rows are nested in it.</param>
/// <param name="model">The semantic model of the call's tree.</param>
/// <param name="cancellationToken">Cancels the look-ups.</param>
internal sealed class RequestValue(INamedTypeSymbol request, SemanticModel model, CancellationToken cancellationToken)
{
    /// <summary>The members as an object initializer sets them (<c>Name = "Tea"</c>), or null when one cannot be written.</summary>
    /// <param name="given">Each member and the argument it was given as.</param>
    /// <returns>The assignment of each argument, an empty text for a null list; or null.</returns>
    public List<string>? Assignments(IEnumerable<(IPropertySymbol Member, ArgumentSyntax Argument)> given) =>
        Assignments(given.Select(static g => (g.Member, g.Argument.Expression)));

    private List<string>? Assignments(IEnumerable<(IPropertySymbol Member, ExpressionSyntax Given)> given)
    {
        var assignments = new List<string>();
        foreach (var (member, value) in given)
        {
            // A null list is one nothing is said of: left out, as an optional left out is.
            if (IsList(member.Type) && IsNothing(value))
            {
                assignments.Add("");
                continue;
            }

            if (Of(value, member.Type) is not { } written)
            {
                return null;
            }

            assignments.Add(member.Name + " = " + written);
        }

        return assignments;
    }

    // The argument as a value of the member's type, or null when nothing written here says the same.
    private string? Of(ExpressionSyntax given, ITypeSymbol member)
    {
        if (IsNothing(given))
        {
            return given.ToString();
        }

        if (RowOf(member) is { } row)
        {
            return Rows(given, row);
        }

        if (member is INamedTypeSymbol group && IsNested(group))
        {
            return Group(given, group);
        }

        return Single(given, member) ?? (IsList(member) ? "[.. " + given + "]" : null);
    }

    private string? Single(ExpressionSyntax given, ITypeSymbol member)
    {
        // `new("Tea")`, whose type was the parameter's: the text, where that was a value object of one; else a value of the member's own type.
        if (given is ImplicitObjectCreationExpressionSyntax { ArgumentList.Arguments: var written })
        {
            return written.Count == 1 && IsPlain(member) ? written[0].Expression.ToString() : given.ToString();
        }

        // The one value a value object is made of, where it is made in place.
        if (MadeOf(given) is { Count: 1 } made && ValueOf(model.GetTypeInfo(given, cancellationToken).Type) is not null && Converts(made[0].Expression, member))
        {
            return made[0].Expression.ToString();
        }

        if (Converts(given, member))
        {
            return given.ToString();
        }

        var type = model.GetTypeInfo(given, cancellationToken);
        if (type.Type is null or IErrorTypeSymbol)
        {
            // What does not bind is told by the compiler where it is.
            return given.ToString();
        }

        var optional = type.Type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T || type.Nullability.FlowState == NullableFlowState.MaybeNull;
        var read = Primary(given) + (optional ? "?." : ".");
        if (HeldValue.ReadAs(type.Type, optional, member, model.Compilation) is { } held)
        {
            return read + held;
        }

        return ValueOf(type.Type) is { } value && model.Compilation.ClassifyCommonConversion(value, member).IsImplicit ? read + "Value" : null;
    }

    // `new() { From = from, To = to }` of a value object of several values made in place; one in hand as it is, which converts.
    private string? Group(ExpressionSyntax given, INamedTypeSymbol group)
    {
        if (MadeOf(given) is { Count: > 1 } made && RequestCall.MembersFor(made, group) is { } members && Assignments(members) is { } set)
        {
            return Creation("new()", set);
        }

        return Converts(given, group) ? given.ToString() : null;
    }

    // Rows written in place as the request's own: a collection of them, or what makes them spread into one.
    private string? Rows(ExpressionSyntax given, INamedTypeSymbol row)
    {
        switch (given)
        {
            case CollectionExpressionSyntax collection:
                return Elements(collection, collection.Elements.OfType<ExpressionElementSyntax>().Select(static e => e.Expression), row)?.ToString();
            case ImplicitArrayCreationExpressionSyntax array:
                return Listed(array.Initializer, row);
            case ArrayCreationExpressionSyntax { Initializer: { } initializer }:
                return Listed(initializer, row);
            case ObjectCreationExpressionSyntax { Initializer: { RawKind: (int)SyntaxKind.CollectionInitializerExpression } initializer, ArgumentList: null or { Arguments.Count: 0 } }:
                return Listed(initializer, row);
            default:
                return Elements(given, [], row) is { } spread && !spread.IsEquivalentTo(given) ? "[.. " + spread + "]" : null;
        }
    }

    // The rows an array or a list was initialized with, as a collection expression of the request's own.
    private string? Listed(InitializerExpressionSyntax initializer, INamedTypeSymbol row)
    {
        if (Elements(initializer, initializer.Expressions, row) is not { } written)
        {
            return null;
        }

        var text = written.ToString();
        var inner = text.Substring(1, text.Length - 2);
        return "[" + (inner.IndexOf('\n') < 0 ? inner.Trim() : inner) + "]";
    }

    // The rows made anywhere in `within` written as the request's: target-typed where one is an element itself, by its type where
    // a lambda or a call makes it. Null when a row is not made here, so nothing here says what it holds.
    private T? Elements<T>(T within, IEnumerable<ExpressionSyntax> elements, INamedTypeSymbol row)
        where T : SyntaxNode
    {
        var direct = new HashSet<ExpressionSyntax>(elements);
        var written = new Dictionary<SyntaxNode, string>();
        foreach (var made in within.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>())
        {
            var old = made is ObjectCreationExpressionSyntax { Type: var type }
                ? IsOldRow(type)
                : direct.Contains(made);
            if (!old)
            {
                continue;
            }

            if (SaidOf(made, row) is not { } members || Assignments(members) is not { } set)
            {
                return null;
            }

            written[made] = Creation(direct.Contains(made) ? "new()" : "new " + row.ToMinimalDisplayString(model, within.SpanStart), set);
        }

        return direct.All(written.ContainsKey) && SpreadsMade(within, written)
            ? within.ReplaceNodes(written.Keys, (old, _) => SyntaxFactory.ParseExpression(written[old]).WithTriviaFrom(old))
            : null;
    }

    // What a row is made of, by the members of the request's own: its parameters, or the members it sets.
    private static List<(IPropertySymbol Member, ExpressionSyntax Given)>? SaidOf(BaseObjectCreationExpressionSyntax made, INamedTypeSymbol row)
    {
        if (made.Initializer is null)
        {
            return made.ArgumentList is { } arguments
                ? RequestCall.MembersFor(arguments.Arguments, row)?.ConvertAll(static g => (g.Member, g.Argument.Expression))
                : null;
        }

        var members = RequestCall.MembersOf(row);
        var said = new List<(IPropertySymbol Member, ExpressionSyntax Given)>();
        foreach (var expression in made.Initializer.Expressions)
        {
            if (expression is not AssignmentExpressionSyntax { Left: IdentifierNameSyntax { Identifier.ValueText: var name }, Right: var given } ||
                members.Find(m => string.Equals(m.Name, name, StringComparison.Ordinal)) is not { } member)
            {
                return null;
            }

            said.Add((member, given));
        }

        return made.ArgumentList is null or { Arguments.Count: 0 } ? said : null;
    }

    // Every spread of the collection makes its rows itself; one of rows held elsewhere has nothing to rewrite.
    private static bool SpreadsMade(SyntaxNode within, Dictionary<SyntaxNode, string> written) =>
        within is not CollectionExpressionSyntax collection ||
        collection.Elements.OfType<SpreadElementSyntax>().All(spread => written.Keys.Any(made => spread.Span.Contains(made.Span)));

    // `WheelRow`, the row type generated for an app's own drafts, which an entry's list used to take.
    private static bool IsOldRow(TypeSyntax type) => type switch
    {
        QualifiedNameSyntax qualified => IsOldRow(qualified.Right),
        IdentifierNameSyntax name => name.Identifier.ValueText.EndsWith("Row", StringComparison.Ordinal),
        _ => false,
    };

    /// <summary><c>new() { Name = "Tea" }</c>, or <c>new()</c> with nothing set.</summary>
    /// <param name="created">How it is made: <c>new()</c>, or <c>new</c> and its type.</param>
    /// <param name="assignments">What is set; an empty one is left out.</param>
    /// <returns>The creation.</returns>
    public static string Creation(string created, IEnumerable<string> assignments)
    {
        var set = string.Join(", ", assignments.Where(static a => a.Length > 0));
        if (set.Length > 0)
        {
            return created + " { " + set + " }";
        }

        return created.EndsWith("()", StringComparison.Ordinal) ? created : created + "()";
    }

    // What `V.Create(a, b)` or `new V(a, b)` makes a value object of; null for any other expression.
    private IReadOnlyList<ArgumentSyntax>? MadeOf(ExpressionSyntax given) => given switch
    {
        ObjectCreationExpressionSyntax { Initializer: null, ArgumentList: { } arguments } => arguments.Arguments,
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Create" } access } call
            when model.GetSymbolInfo(access.Expression, cancellationToken).Symbol is INamedTypeSymbol made &&
                 SymbolEqualityComparer.Default.Equals(made, model.GetTypeInfo(call, cancellationToken).Type) => call.ArgumentList.Arguments,
        _ => null,
    };

    // The type of the one value a value object holds: `string` of a `ProductName`, nullable or not.
    private static ITypeSymbol? ValueOf(ITypeSymbol? type)
    {
        var bare = type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable ? nullable.TypeArguments[0] : type;
        for (var current = bare; current is not null; current = current.BaseType)
        {
            if (current.GetMembers("Value").OfType<IPropertySymbol>().FirstOrDefault(static p => !p.IsStatic) is { } value)
            {
                return value.Type;
            }
        }

        return null;
    }

    // A text, a number or a bool, nullable or not.
    private static bool IsPlain(ITypeSymbol member) =>
        member.SpecialType != SpecialType.None ||
        (member is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable && nullable.TypeArguments[0].SpecialType != SpecialType.None);

    private bool Converts(ExpressionSyntax given, ITypeSymbol member) => model.ClassifyConversion(given, member) is { Exists: true, IsImplicit: true };

    private bool IsNested(INamedTypeSymbol type) => SymbolEqualityComparer.Default.Equals(type.ContainingType, request);

    private INamedTypeSymbol? RowOf(ITypeSymbol member) =>
        IsList(member) && ((INamedTypeSymbol)member).TypeArguments[0] is INamedTypeSymbol row && IsNested(row) ? row : null;

    private static bool IsList(ITypeSymbol member) => member is INamedTypeSymbol { Name: "List", TypeArguments.Length: 1 };

    private static bool IsNothing(ExpressionSyntax given) =>
        given.IsKind(SyntaxKind.NullLiteralExpression) || given.IsKind(SyntaxKind.DefaultLiteralExpression);

    /// <summary><paramref name="given" /> as a member is read off it: in brackets, unless it stands alone.</summary>
    /// <param name="given">The expression.</param>
    /// <returns>Its text.</returns>
    internal static string Primary(ExpressionSyntax given) =>
        given is IdentifierNameSyntax or MemberAccessExpressionSyntax or InvocationExpressionSyntax or ElementAccessExpressionSyntax or
            ParenthesizedExpressionSyntax or ThisExpressionSyntax or ObjectCreationExpressionSyntax
            ? given.ToString()
            : "(" + given + ")";
}
