using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>
///     The body of a computed reference — <c>public References&lt;Pistol&gt; Pistol =&gt; ModifiedPistol ?? OriginalPistol;</c> —
///     read at compile time:
///     what of it the database cannot compute (RASK295), and otherwise the same body as a lambda of the row, which generated
///     code hands Rask so it writes the column's SQL.
/// </summary>
/// <remarks>
///     The subset is what <c>b.Computed(…)</c> takes, checked here where the compiler can point at the part: the row's own
///     mapped members (its <c>References</c>s among them), constants, <c>??</c>, <c>?:</c>, arithmetic, comparisons,
///     <c>&amp;&amp;</c>, <c>||</c>, <c>!</c>, casts, <c>HasValue</c>, <c>GetValueOrDefault</c>, <c>Math.Abs</c> and
///     <c>string.Concat</c>. What is left — a <c>decimal</c> computed on, a <c>double</c> joined into text — is refused as the
///     model is built, naming it, as for <c>b.Computed(…)</c>.
/// </remarks>
internal sealed class ComputedReferenceBody
{
    /// <summary>The lambda's parameter in the generated code.</summary>
    public const string Row = "__row";

    private const string NotMapped = "System.ComponentModel.DataAnnotations.Schema.NotMappedAttribute";

    private readonly SemanticModel _model;
    private readonly INamedTypeSymbol _entity;
    private readonly CancellationToken _token;
    private readonly List<string> _problems = [];
    private readonly List<(TextSpan Span, string Text)> _edits = [];

    private ComputedReferenceBody(SemanticModel model, INamedTypeSymbol entity, CancellationToken token)
    {
        _model = model;
        _entity = entity;
        _token = token;
    }

    /// <summary>Why the database cannot compute the body, one sentence a part; none when it can.</summary>
    public IReadOnlyList<string> Problems => _problems;

    /// <summary>The body over <see cref="Row" />, every name in it reachable from a generated file.</summary>
    public string Lambda { get; private set; } = "";

    /// <summary>Reads <paramref name="body" />, the getter of a computed reference on <paramref name="entity" />.</summary>
    public static ComputedReferenceBody Read(ExpressionSyntax body, INamedTypeSymbol entity, SemanticModel model, CancellationToken token)
    {
        var read = new ComputedReferenceBody(model, entity, token);
        read.Value(body);
        read.Lambda = read.Rewritten(body);
        return read;
    }

    private void Value(ExpressionSyntax node)
    {
        _token.ThrowIfCancellationRequested();
        switch (node)
        {
            case ParenthesizedExpressionSyntax parenthesized:
                Value(parenthesized.Expression);
                return;
            case LiteralExpressionSyntax:
                return;
            case DefaultExpressionSyntax typed:
                Qualify(typed.Type);
                return;
            case PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } suppressed:
                Value(suppressed.Operand);
                return;
            case CastExpressionSyntax cast:
                Qualify(cast.Type);
                Value(cast.Expression);
                return;
            case PrefixUnaryExpressionSyntax prefix when prefix.Kind() is SyntaxKind.UnaryMinusExpression or SyntaxKind.UnaryPlusExpression or SyntaxKind.LogicalNotExpression:
                Value(prefix.Operand);
                return;
            case BinaryExpressionSyntax binary when binary.Kind() is not (SyntaxKind.IsExpression or SyntaxKind.AsExpression):
                Value(binary.Left);
                Value(binary.Right);
                return;
            case ConditionalExpressionSyntax conditional:
                Value(conditional.Condition);
                Value(conditional.WhenTrue);
                Value(conditional.WhenFalse);
                return;
            case ThisExpressionSyntax self:
                _edits.Add((self.Span, Row));
                return;
            case IdentifierNameSyntax name:
                Name(name);
                return;
            case MemberAccessExpressionSyntax { RawKind: (int)SyntaxKind.SimpleMemberAccessExpression } access:
                Access(access);
                return;
            case InvocationExpressionSyntax call:
                Call(call);
                return;
            case IsPatternExpressionSyntax or BinaryExpressionSyntax:
                Refuse(node, "tests a pattern or a type, which the database cannot: write == null, != null or a comparison");
                return;
            case ConditionalAccessExpressionSyntax:
                Refuse(node, "reads through ?., which an expression of the row cannot say: compare with null and use ?: or ??");
                return;
            default:
                Refuse(node, "is not one the database computes");
                return;
        }
    }

    // `ModifiedPistol`, `ByHand`: a member of the row, or a constant.
    private void Name(IdentifierNameSyntax name)
    {
        switch (_model.GetSymbolInfo(name, _token).Symbol)
        {
            case IFieldSymbol constant when IsConstant(constant):
                Constant(name, constant);
                return;
            case IPropertySymbol { IsStatic: true } property:
                Refuse(name, $"reads {property.Name}, a static property, which would be read once, as the model is built: write a constant");
                return;
            case ISymbol { IsStatic: false, Kind: SymbolKind.Property or SymbolKind.Field } member when IsOfTheRow(member):
                if (Unmapped(member) is { } why)
                {
                    Refuse(name, why);
                    return;
                }

                _edits.Add((new TextSpan(name.SpanStart, 0), Row + "."));
                return;
            default:
                Refuse(name, "is not a member of the row, which is all the database computes from");
                return;
        }
    }

    // `OriginalPistol.Id`, `Number.Value`, `ModifiedMileage.HasValue`, `FuelingState.Normal`, `this.Pistol`.
    private void Access(MemberAccessExpressionSyntax access)
    {
        var member = _model.GetSymbolInfo(access.Name, _token).Symbol;
        if (_model.GetSymbolInfo(access.Expression, _token).Symbol is INamespaceOrTypeSymbol)
        {
            if (member is IFieldSymbol constant && IsConstant(constant))
            {
                Constant(access, constant);
                return;
            }

            Refuse(access, $"reads {access.Name}, a static property, which would be read once, as the model is built: write a constant");
            return;
        }

        if (access.Expression is ThisExpressionSyntax self)
        {
            if (member is null || !IsOfTheRow(member))
            {
                Refuse(access, "is not a member of the row, which is all the database computes from");
                return;
            }

            if (Unmapped(member) is { } why)
            {
                Refuse(access, why);
                return;
            }

            _edits.Add((self.Span, Row));
            return;
        }

        var held = _model.GetTypeInfo(access.Expression, _token).Type;
        if (held is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } &&
            string.Equals(access.Name.Identifier.ValueText, "Value", StringComparison.Ordinal))
        {
            Refuse(access, "reads .Value, which C# throws on for a null and SQL does not: write ?? or GetValueOrDefault()");
            return;
        }

        if (held is not null && ReferencesShape.Reference(held) is not null)
        {
            Refuse(access, $"reads {access.Name} of a reference, which is its id already: write the reference itself");
            return;
        }

        if (member is IMethodSymbol || member is IPropertySymbol { IsStatic: true } || member is IFieldSymbol { IsStatic: true })
        {
            Refuse(access, "is not a member of the row, which is all the database computes from");
            return;
        }

        Value(access.Expression);
    }

    // GetValueOrDefault(), Math.Abs(…) and string.Concat(…): the only calls the database computes as C# does.
    private void Call(InvocationExpressionSyntax call)
    {
        var method = _model.GetSymbolInfo(call, _token).Symbol as IMethodSymbol;
        var takes = method switch
        {
            { Name: "GetValueOrDefault", ContainingType.OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } => true,
            { Name: "Abs", ContainingType: { Name: "Math", ContainingNamespace.Name: "System" } } => true,
            { Name: "Concat", ContainingType.SpecialType: SpecialType.System_String } => true,
            _ => false,
        };

        if (!takes)
        {
            Refuse(call, "calls a method, which the database cannot: write it with ??, ?:, arithmetic and comparisons of the row's columns");
            return;
        }

        if (call.Expression is MemberAccessExpressionSyntax { Expression: var on } && method!.IsStatic)
        {
            _edits.Add((on.Span, method.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)));
        }
        else if (call.Expression is MemberAccessExpressionSyntax { Expression: var instance })
        {
            Value(instance);
        }

        foreach (var argument in call.ArgumentList.Arguments)
        {
            Value(argument.Expression);
        }
    }

    // What makes a member of the row no column: none, or why.
    private static string? Unmapped(ISymbol member)
    {
        if (member.GetAttributes().Any(static a => string.Equals(a.AttributeClass?.ToDisplayString(), NotMapped, StringComparison.Ordinal)))
        {
            return $"reads {member.Name}, which is [NotMapped]: no column holds it";
        }

        var type = member switch
        {
            IPropertySymbol read => read.Type,
            IFieldSymbol field => field.Type,
            _ => null,
        };

        if (member is IPropertySymbol computed && ReferencesShape.IsComputed(computed))
        {
            return $"reads {member.Name}, another computed column, which a database computes nothing from";
        }

        if (type is not null && (AggregateShape.IsEntity(type.WithNullableAnnotation(NullableAnnotation.NotAnnotated)) || IsCollection(type)))
        {
            return $"reads {member.Name}, another entity, which is a row of its own: refer to it with a References";
        }

        if (member is IFieldSymbol)
        {
            return $"reads the field {member.Name}, which is no column: read the property that holds it";
        }

        var property = (IPropertySymbol)member;
        if (ReferencesShape.Reference(property.Type) is null && property.SetMethod is null && !HasBackingField(property))
        {
            return $"reads {member.Name}, which C# computes and no column holds";
        }

        return property.GetMethod?.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal
            ? null
            : $"reads {member.Name}, whose getter is {AccessOf(property)}: generated code reads the row through it, so make it internal or public";
    }

    private bool IsOfTheRow(ISymbol member)
    {
        for (var type = _entity; type is not null; type = type.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(type, member.ContainingType))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsConstant(IFieldSymbol field) => field.IsConst || field is { IsStatic: true, IsReadOnly: true };

    // A constant — an enum's member, a const, a static readonly field — named in full, so the generated file reaches it.
    private void Constant(SyntaxNode node, IFieldSymbol constant)
    {
        if (!AggregateShape.IsNameableFromGeneratedCode(constant.ContainingType) ||
            constant.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal))
        {
            Refuse(node, $"reads {constant.Name}, which is {AccessOf(constant)}: generated code names it, so make it internal or public");
            return;
        }

        _edits.Add((node.Span, constant.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + "." + constant.Name));
    }

    private void Qualify(TypeSyntax type)
    {
        if (type is PredefinedTypeSyntax)
        {
            return;
        }

        if (_model.GetTypeInfo(type, _token).Type is { TypeKind: not TypeKind.Error } resolved)
        {
            _edits.Add((type.Span, resolved.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat
                .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier))));
        }
    }

    private void Refuse(SyntaxNode node, string why) => _problems.Add($"'{node}' {why}");

    private string Rewritten(ExpressionSyntax body)
    {
        var text = body.ToString();
        var start = body.SpanStart;
        var written = new StringBuilder(text);
        foreach (var (span, replacement) in _edits.OrderByDescending(static e => e.Span.Start))
        {
            written.Remove(span.Start - start, span.Length).Insert(span.Start - start, replacement);
        }

        return written.ToString();
    }

    private static bool HasBackingField(IPropertySymbol property) =>
        property.ContainingType.GetMembers().OfType<IFieldSymbol>()
            .Any(f => SymbolEqualityComparer.Default.Equals(f.AssociatedSymbol, property));

    private static bool IsCollection(ITypeSymbol type) =>
        type.SpecialType != SpecialType.System_String &&
        type.AllInterfaces.Any(static i => i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T);

    private static string AccessOf(ISymbol member) =>
        ((member as IPropertySymbol)?.GetMethod?.DeclaredAccessibility ?? member.DeclaredAccessibility) switch
        {
            Accessibility.Private => "private",
            Accessibility.Protected => "protected",
            Accessibility.ProtectedAndInternal => "private protected",
            _ => "not public",
        };
}
