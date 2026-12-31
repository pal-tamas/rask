using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>
///     An expression-bodied getter of an entity — <c>public bool Counts =&gt; MergedParentId == null &amp;&amp; State ==
///     ParcelState.Normal;</c> — read at compile time as a query reads it: why no query can hold its body (RASK297), and
///     otherwise the body written out again, over the entity and over its read face, for generated code to hand Rask.
/// </summary>
/// <remarks>
///     <para>
///         Rask inlines the body wherever a query reads the getter, so the body must be one an expression tree holds and a
///         read face can say: members of the row and of what it holds, constants, operators, <c>?:</c>, LINQ over its
///         children with expression lambdas, and methods of .NET, EF Core and Rask. A method of the app, a field, a
///         pattern, <c>?.</c>, a block lambda and a getter with a block body are refused, naming the part.
///     </para>
///     <para>
///         The body is written out with every name in full — a type, an enum's member, a constant, an extension method
///         called as the static method it is — so it compiles in a generated file that has none of the app's usings.
///         A <c>BelongsTo</c> the read face holds as its column is read there as <c>VehicleId</c>.
///     </para>
/// </remarks>
internal sealed class QueriedGetterBody
{
    /// <summary>The lambda's parameter in the generated code.</summary>
    public const string Row = "__row";

    private const string NotMapped = "System.ComponentModel.DataAnnotations.Schema.NotMappedAttribute";

    private static readonly SymbolDisplayFormat TypeFormat =
        SymbolDisplayFormat.FullyQualifiedFormat.AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    private readonly Compilation _compilation;
    private readonly INamedTypeSymbol _entity;
    private readonly SemanticModel _model;
    private readonly HashSet<IPropertySymbol> _reading;
    private readonly CancellationToken _token;
    private string _receiver = Row;
    private bool _read;

    private QueriedGetterBody(
        Compilation compilation, INamedTypeSymbol entity, SemanticModel model, HashSet<IPropertySymbol> reading, CancellationToken token)
    {
        _compilation = compilation;
        _entity = entity;
        _model = model;
        _reading = reading;
        _token = token;
    }

    /// <summary>Why no query can hold the body — the part, and why — or null when one can.</summary>
    public string? Problem { get; private set; }

    /// <summary>The body over the entity, as <see cref="Row" />'s.</summary>
    public string Write { get; private set; } = "";

    /// <summary>The body over the read face, as <see cref="Row" />'s.</summary>
    public string Read { get; private set; } = "";

    /// <summary>The body over the read face, as its own: the face's getter.</summary>
    public string ReadOwn { get; private set; } = "";

    /// <summary>
    ///     Whether <paramref name="property" /> is a getter a query inlines: a public, expression-bodied getter of no stored
    ///     state — not a child collection behind a field, not a <c>BelongsTo</c> (a computed one is a column), not an entity,
    ///     and not <c>[NotMapped]</c>, which keeps a getter to C#.
    /// </summary>
    public static bool IsCandidate(IPropertySymbol property) =>
        property is { IsStatic: false, IsIndexer: false, IsAbstract: false, SetMethod: null, DeclaredAccessibility: Accessibility.Public } &&
        property.GetMethod is { DeclaredAccessibility: Accessibility.Public } &&
        property.ExplicitInterfaceImplementations.Length == 0 &&
        !BelongsToShape.Is(property) &&
        !IsNotMapped(property) &&
        !HoldsEntities(property.Type) &&
        !HasBackingField(property) &&
        GeneratedModelShape.DescribeValueCollection(property.ContainingType, property) is null &&
        BodyOf(property) is not null;

    /// <summary>
    ///     Why a query cannot read <paramref name="property" /> of <paramref name="entity" />, a getter of no stored state;
    ///     null when it can, or when the property is a column, a child or a reference a query reads as it is.
    /// </summary>
    public static string? Unqueryable(IPropertySymbol property, INamedTypeSymbol entity, Compilation compilation, CancellationToken token)
    {
        if (property is not { IsStatic: false, IsIndexer: false, SetMethod: null } || HasBackingField(property) ||
            HoldsEntities(property.Type) || BelongsToShape.Is(property) || IsFramework(property.ContainingType) ||
            GeneratedModelShape.DescribeValueCollection(property.ContainingType, property) is not null)
        {
            return null;
        }

        if (IsNotMapped(property))
        {
            return "it is [NotMapped], which keeps it to C#";
        }

        if (IsCandidate(property))
        {
            return Of(property, entity, compilation, token).Problem;
        }

        return BodyOf(property) is null && property.DeclaringSyntaxReferences.Length > 0
            ? "it computes in a block body, which a query cannot read: write it as => …"
            : null;
    }

    /// <summary>The getter's body — <c>=&gt; …</c> or <c>{ get =&gt; …; }</c> — or null when it has none in source.</summary>
    public static ExpressionSyntax? BodyOf(IPropertySymbol property)
    {
        if (property.DeclaringSyntaxReferences.Select(static r => r.GetSyntax()).OfType<PropertyDeclarationSyntax>().FirstOrDefault() is not { } declaration)
        {
            return null;
        }

        if (declaration.ExpressionBody is { } arrow)
        {
            return arrow.Expression;
        }

        return declaration.AccessorList?.Accessors is { Count: 1 } accessors && accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration)
            ? accessors[0].ExpressionBody?.Expression
            : null;
    }

    /// <summary>Reads the body of <paramref name="getter" />, a candidate (<see cref="IsCandidate" />), as <paramref name="entity" />'s.</summary>
    public static QueriedGetterBody Of(IPropertySymbol getter, INamedTypeSymbol entity, Compilation compilation, CancellationToken token) =>
        Of(getter, entity, compilation, new HashSet<IPropertySymbol>(SymbolEqualityComparer.Default), token);

    private static QueriedGetterBody Of(
        IPropertySymbol getter, INamedTypeSymbol entity, Compilation compilation, HashSet<IPropertySymbol> reading, CancellationToken token)
    {
        var body = BodyOf(getter)!;
        var read = new QueriedGetterBody(compilation, entity, compilation.GetSemanticModel(body.SyntaxTree), reading, token);
        reading.Add(getter);
        read.Write = read.Render(body);
        if (read.Problem is null)
        {
            read._read = true;
            read.Read = read.Render(body);
            read._receiver = "this";
            read.ReadOwn = read.Render(body);
        }

        reading.Remove(getter);
        return read;
    }

    private string Render(ExpressionSyntax node)
    {
        _token.ThrowIfCancellationRequested();
        if (Problem is not null)
        {
            return "";
        }

        switch (node)
        {
            case ParenthesizedExpressionSyntax parenthesized:
                return "(" + Render(parenthesized.Expression) + ")";
            case LiteralExpressionSyntax literal:
                return literal.Token.Text;
            case DefaultExpressionSyntax typed:
                return "default(" + Type(typed.Type) + ")";
            case PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } suppressed:
                return Render(suppressed.Operand) + "!";
            case PrefixUnaryExpressionSyntax prefix when prefix.Kind() is SyntaxKind.UnaryMinusExpression or SyntaxKind.UnaryPlusExpression
                or SyntaxKind.LogicalNotExpression or SyntaxKind.BitwiseNotExpression:
                return prefix.OperatorToken.Text + "(" + Render(prefix.Operand) + ")";
            case CastExpressionSyntax cast:
                return "((" + Type(cast.Type) + ")(" + Render(cast.Expression) + "))";
            case BinaryExpressionSyntax binary when binary.Kind() is not (SyntaxKind.IsExpression or SyntaxKind.AsExpression):
                return "(" + Render(binary.Left) + " " + binary.OperatorToken.Text + " " + Render(binary.Right) + ")";
            case ConditionalExpressionSyntax conditional:
                return "(" + Render(conditional.Condition) + " ? " + Render(conditional.WhenTrue) + " : " + Render(conditional.WhenFalse) + ")";
            case ThisExpressionSyntax:
                return _receiver;
            case IdentifierNameSyntax name:
                return Name(name);
            case MemberAccessExpressionSyntax { RawKind: (int)SyntaxKind.SimpleMemberAccessExpression } access:
                return Access(access);
            case InvocationExpressionSyntax call:
                return Call(call);
            case BaseObjectCreationExpressionSyntax creation:
                return Creation(creation);
            case ImplicitArrayCreationExpressionSyntax array:
                return "new[] { " + string.Join(", ", array.Initializer.Expressions.Select(Render)) + " }";
            case ArrayCreationExpressionSyntax { Initializer: { } initializer } array
                when array.Type.RankSpecifiers.All(static r => r.Sizes.All(static s => s is OmittedArraySizeExpressionSyntax)):
                return "new " + Type(array.Type.ElementType) + "[] { " + string.Join(", ", initializer.Expressions.Select(Render)) + " }";
            case ElementAccessExpressionSyntax element:
                return Render(element.Expression) + "[" + string.Join(", ", element.ArgumentList.Arguments.Select(Argument)) + "]";
            case IsPatternExpressionSyntax or SwitchExpressionSyntax or BinaryExpressionSyntax:
                return Refuse(node, "tests a pattern or a type, which a query cannot hold: write == null, != null or a comparison");
            case ConditionalAccessExpressionSyntax:
                return Refuse(node, "reads through ?., which a query cannot hold: compare with null and use ?: or ??");
            case InterpolatedStringExpressionSyntax:
                return Refuse(node, "formats text, which no database does as C# does: join the parts with +");
            case LambdaExpressionSyntax:
                return Refuse(node, "is a lambda outside a call, which a query cannot hold");
            default:
                return Refuse(node, "is not one a query can hold");
        }
    }

    // `State`, `Kind`, `part`: a member of the row, a constant, or a lambda's parameter.
    private string Name(IdentifierNameSyntax name) =>
        _model.GetSymbolInfo(name, _token).Symbol switch
        {
            IParameterSymbol => name.Identifier.Text,
            IFieldSymbol { IsStatic: true } field => Static(field, name),
            IFieldSymbol { IsConst: true } constant => Static(constant, name),
            IPropertySymbol { IsStatic: true } shared => Static(shared, name),
            IPropertySymbol property => Member(property, _receiver, _entity, name),
            IFieldSymbol field => Member(field, _receiver, _entity, name),
            IMethodSymbol => Refuse(name, "names a method without calling it, which a query cannot hold"),
            _ => Refuse(name, "is not a member of the row, which is all a query reads"),
        };

    // `part.Quantity`, `Number.Value`, `ParcelState.Normal`, `this.State`.
    private string Access(MemberAccessExpressionSyntax access)
    {
        var member = _model.GetSymbolInfo(access, _token).Symbol;
        if (_model.GetSymbolInfo(access.Expression, _token).Symbol is INamespaceOrTypeSymbol)
        {
            return member is IFieldSymbol or IPropertySymbol { IsStatic: true }
                ? Static(member, access)
                : Refuse(access, "names a method without calling it, which a query cannot hold");
        }

        if (access.Expression is ThisExpressionSyntax)
        {
            return member is IPropertySymbol or IFieldSymbol
                ? Member(member, _receiver, _entity, access)
                : Refuse(access, "names a method without calling it, which a query cannot hold");
        }

        if (access.Expression is BaseExpressionSyntax)
        {
            return Refuse(access, "reads through base, which a query cannot hold");
        }

        if (member is not (IPropertySymbol or IFieldSymbol))
        {
            return Refuse(access, "names a method without calling it, which a query cannot hold");
        }

        var held = _model.GetTypeInfo(access.Expression, _token).Type;
        if (held is not null && BelongsToShape.Reference(held) is not null)
        {
            return Refuse(access, $"reads {access.Name} of a reference, which is its id already: compare the reference itself");
        }

        var receiver = Render(access.Expression);
        return member.ContainingType is { } declaring && AggregateShape.IsEntity(declaring)
            ? Member(member, receiver, NullableShape.Underlying(held ?? declaring) as INamedTypeSymbol ?? declaring, access)
            : receiver + "." + access.Name.Identifier.Text;
    }

    // A member of an entity — the row's own, or a child's in a lambda: a column, what holds columns, or another getter.
    private string Member(ISymbol member, string receiver, INamedTypeSymbol owner, SyntaxNode at)
    {
        if (member is not IPropertySymbol property)
        {
            return Refuse(at, $"reads the field {member.Name}, which no query sees: read the property that holds it");
        }

        if (property.GetMethod?.DeclaredAccessibility != Accessibility.Public)
        {
            return Refuse(at, $"reads {property.Name}, whose getter is not public: a query reads the row through its public members");
        }

        if (IsNotMapped(property))
        {
            return Refuse(at, $"reads {property.Name}, which is [NotMapped]: no column holds it");
        }

        if (AggregateShape.IsPassword(NullableShape.Underlying(property.Type)) || AggregateShape.IsSecret(property.Type) ||
            AggregateShape.HoldsSecret(property.Type))
        {
            return Refuse(at, $"reads {property.Name}, a secret, which no query reads");
        }

        if (IsFramework(property.ContainingType) && Framework(property, owner, at) is { } refused)
        {
            return refused;
        }

        if (IsCandidate(property))
        {
            if (Getter(property, owner, at) is { } inner)
            {
                return inner;
            }
        }
        else if (property.SetMethod is null && !HasBackingField(property) && !HoldsEntities(property.Type) &&
                 !BelongsToShape.Is(property) && !IsFramework(property.ContainingType) &&
                 GeneratedModelShape.DescribeValueCollection(property.ContainingType, property) is null)
        {
            return Refuse(at, $"reads {property.Name}, which C# computes in a block body, so no query can");
        }

        return receiver + "." + (_read && BelongsToShape.Is(property) ? BelongsToShape.KeyName(property) : property.Name);
    }

    // Another getter: inlined in turn, so its body must hold too.
    private string? Getter(IPropertySymbol getter, INamedTypeSymbol owner, SyntaxNode at)
    {
        if (_reading.Contains(getter))
        {
            return Refuse(at, $"reads {getter.Name}, which reads itself back");
        }

        var inner = Of(getter, owner, _compilation, _reading, _token);
        return inner.Problem is { } problem ? Refuse(at, $"reads {getter.Name}, whose body a query cannot hold: {problem}") : null;
    }

    // Id and Version: the columns Rask's own bases give a row — every row its Id, every aggregate its Version. A stamp or an
    // ArchivedAt is the class's own declaration, a column like any other.
    private string? Framework(IPropertySymbol property, INamedTypeSymbol entity, SyntaxNode at)
    {
        var has = property.Name switch
        {
            "Id" => true,
            "Version" => AggregateShape.HasVersion(entity),
            _ => false,
        };

        return has ? null : Refuse(at, $"reads {property.Name}, a column '{entity.Name}' does not have");
    }

    // A constant, an enum's member, a static value: named in full, so the generated file reaches it.
    private string Static(ISymbol member, SyntaxNode at)
    {
        if (member is IFieldSymbol { IsConst: true, ConstantValue: var value } constant && constant.ContainingType.TypeKind != TypeKind.Enum)
        {
            // The compiler keeps an enum's constant as its number, which is no value of the enum until it says so.
            if (constant.Type is INamedTypeSymbol { TypeKind: TypeKind.Enum } kind && AggregateShape.IsNameableFromGeneratedCode(kind))
            {
                return "((" + kind.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + ")(" + System.Convert.ToString(value, CultureInfo.InvariantCulture) + "))";
            }

            if (Literal(value) is { } literal)
            {
                return literal;
            }
        }

        if (!AggregateShape.IsNameableFromGeneratedCode(member.ContainingType) ||
            member.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal) ||
            (member is IPropertySymbol { GetMethod: { } getter } && getter.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal)))
        {
            return Refuse(at, $"reads {member.Name}, which is not public: generated code names it, so make it internal or public");
        }

        return member.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + "." + member.Name;
    }

    // The type a static call is made on, as the source writes it: `ParcelDay.Create(…)` stays on ParcelDay, though the
    // compilation this generator reads binds it to the inherited Day.Create — the value object generator's `new static
    // Create` on ParcelDay is not in it yet, and naming Day would hand back a Day where a ParcelDay is held (CS0266).
    private INamedTypeSymbol StaticReceiver(InvocationExpressionSyntax call, IMethodSymbol method) =>
        call.Expression is MemberAccessExpressionSyntax on &&
        _model.GetSymbolInfo(on.Expression, _token).Symbol is INamedTypeSymbol written &&
        InheritsFrom(written, method.ContainingType)
            ? written
            : method.ContainingType;

    private static bool InheritsFrom(INamedTypeSymbol type, INamedTypeSymbol declaring)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, declaring.OriginalDefinition))
            {
                return true;
            }
        }

        return false;
    }

    // A method of .NET, EF Core or Rask, written as the static method it is when it extends; never one of the app.
    private string Call(InvocationExpressionSyntax call)
    {
        if (call.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" } &&
            _model.GetConstantValue(call, _token) is { HasValue: true, Value: string named })
        {
            return SymbolDisplay.FormatLiteral(named, quote: true);
        }

        if (_model.GetSymbolInfo(call, _token).Symbol is not IMethodSymbol method)
        {
            return Refuse(call, "calls a method the compiler could not resolve");
        }

        var declared = method.ReducedFrom ?? method;
        if (IsApps(declared.ContainingAssembly))
        {
            return Refuse(call, $"calls {declared.ContainingType.Name}.{method.Name}(), a method of the app, which no database can run");
        }

        var typeArguments = (call.Expression as MemberAccessExpressionSyntax)?.Name as GenericNameSyntax ?? call.Expression as GenericNameSyntax;
        var generic = typeArguments is null ? "" : "<" + string.Join(", ", typeArguments.TypeArgumentList.Arguments.Select(Type)) + ">";
        var arguments = call.ArgumentList.Arguments.Select(Argument).ToList();

        if (method.ReducedFrom is not null || IsExtensionBlock(method.ContainingType))
        {
            var receiver = call.Expression is MemberAccessExpressionSyntax extended ? Render(extended.Expression) : _receiver;
            var holder = IsExtensionBlock(declared.ContainingType) ? declared.ContainingType.ContainingType : declared.ContainingType;
            return holder.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + "." + method.Name + generic + "(" +
                   string.Join(", ", new[] { receiver }.Concat(arguments)) + ")";
        }

        if (method.IsStatic)
        {
            return StaticReceiver(call, method).ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + "." + method.Name + generic + "(" +
                   string.Join(", ", arguments) + ")";
        }

        return call.Expression is MemberAccessExpressionSyntax { Expression: not (ThisExpressionSyntax or BaseExpressionSyntax) } on
            ? Render(on.Expression) + "." + method.Name + generic + "(" + string.Join(", ", arguments) + ")"
            : Refuse(call, $"calls {method.Name}(), a method of the row, which no database can run");
    }

    private string Argument(ArgumentSyntax argument)
    {
        if (!argument.RefKindKeyword.IsKind(SyntaxKind.None))
        {
            return Refuse(argument, "passes a ref or out argument, which a query cannot hold");
        }

        var name = argument.NameColon is { } colon ? colon.Name.Identifier.Text + ": " : "";
        return name + (argument.Expression is LambdaExpressionSyntax lambda ? Lambda(lambda) : Render(argument.Expression));
    }

    // `part => part.Quantity.Value`: an expression lambda handed to LINQ, over a child or a value.
    private string Lambda(LambdaExpressionSyntax lambda)
    {
        if (lambda.Block is not null || lambda.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword) || lambda.ExpressionBody is not { } body)
        {
            return Refuse(lambda, "is a lambda with a block body, which a query cannot hold");
        }

        var parameters = lambda switch
        {
            SimpleLambdaExpressionSyntax simple => simple.Parameter.Identifier.Text,
            ParenthesizedLambdaExpressionSyntax list => "(" + string.Join(", ", list.ParameterList.Parameters.Select(p =>
                (p.Type is null ? "" : Type(p.Type) + " ") + p.Identifier.Text)) + ")",
            _ => Refuse(lambda, "is not a lambda a query can hold"),
        };

        return parameters + " => " + Render(body);
    }

    // `new Litres(…)`: a value object of the app, or a value of .NET; never another class of the app.
    private string Creation(BaseObjectCreationExpressionSyntax creation)
    {
        if (_model.GetTypeInfo(creation, _token).Type is not INamedTypeSymbol type || creation.Initializer is not null)
        {
            return Refuse(creation, "makes an object a query cannot hold");
        }

        if (AggregateShape.IsEntity(type) || (IsApps(type.ContainingAssembly) && !AggregateShape.IsValueObjectType(type)))
        {
            return Refuse(creation, $"makes a {type.Name}, a type of the app, which no database can");
        }

        var arguments = creation.ArgumentList?.Arguments.Select(Argument) ?? [];
        return "new " + type.ToDisplayString(TypeFormat) + "(" + string.Join(", ", arguments) + ")";
    }

    // A type named in full — never an entity, which the read face calls by another name.
    private string Type(TypeSyntax syntax)
    {
        if (syntax is PredefinedTypeSyntax)
        {
            return syntax.ToString();
        }

        if (_model.GetTypeInfo(syntax, _token).Type is not { TypeKind: not TypeKind.Error } type)
        {
            return Refuse(syntax, "names a type the compiler could not resolve");
        }

        // The entity itself, also where it is a type argument or an array's element: `IEnumerable<ParcelPart>`.
        return Names(type).FirstOrDefault(AggregateShape.IsEntity) is { } entity
            ? Refuse(syntax, $"names the entity {entity.Name}, which a query of the read face calls by its face's name")
            : type.ToDisplayString(TypeFormat);
    }

    private string Refuse(SyntaxNode node, string why)
    {
        Problem ??= $"'{node}' {why}";
        return "";
    }

    // Of this compilation, or of an assembly that is not .NET's, EF Core's or Rask's: the app's, which no database runs.
    private bool IsApps(IAssemblySymbol? assembly)
    {
        if (assembly is null || SymbolEqualityComparer.Default.Equals(assembly, _compilation.Assembly))
        {
            return true;
        }

        var name = assembly.Name;
        return !(name is "mscorlib" or "netstandard" or "System" or "Rask" ||
                 name.StartsWith("System.", StringComparison.Ordinal) ||
                 name.StartsWith("Microsoft.", StringComparison.Ordinal) ||
                 name.StartsWith("Rask.", StringComparison.Ordinal));
    }

    private static string? Literal(object? value) => value switch
    {
        null => "null",
        string text => SymbolDisplay.FormatLiteral(text, quote: true),
        char letter => SymbolDisplay.FormatLiteral(letter, quote: true),
        bool flag => flag ? "true" : "false",
        int number => number.ToString(CultureInfo.InvariantCulture),
        long number => number.ToString(CultureInfo.InvariantCulture) + "L",
        decimal number => number.ToString(CultureInfo.InvariantCulture) + "m",
        double number when !double.IsNaN(number) && !double.IsInfinity(number) => number.ToString("R", CultureInfo.InvariantCulture) + "d",
        _ => null,
    };

    private static IEnumerable<ITypeSymbol> Names(ITypeSymbol type)
    {
        yield return type;
        if (type is INamedTypeSymbol named)
        {
            foreach (var argument in named.TypeArguments.SelectMany(Names))
            {
                yield return argument;
            }
        }
        else if (type is IArrayTypeSymbol array)
        {
            foreach (var element in Names(array.ElementType))
            {
                yield return element;
            }
        }
    }

    private static bool IsExtensionBlock(INamedTypeSymbol? type) =>
        type is not null && string.Equals(type.TypeKind.ToString(), "Extension", StringComparison.Ordinal);

    private static bool IsFramework(INamedTypeSymbol? type) =>
        type is { Name: "Entity" or "Aggregate", TypeArguments.Length: 1 } &&
        string.Equals(type.ContainingNamespace?.ToDisplayString(), "Rask.Data", StringComparison.Ordinal);

    private static bool IsNotMapped(IPropertySymbol property) =>
        property.GetAttributes().Any(static a => string.Equals(a.AttributeClass?.ToDisplayString(), NotMapped, StringComparison.Ordinal));

    private static bool HasBackingField(IPropertySymbol property) =>
        property.ContainingType.GetMembers().OfType<IFieldSymbol>()
            .Any(f => SymbolEqualityComparer.Default.Equals(f.AssociatedSymbol, property));

    // An entity, or a collection of them: a child list behind a field, or another row — never a value a query computes.
    private static bool HoldsEntities(ITypeSymbol type) =>
        AggregateShape.IsEntity(NullableShape.Underlying(type)) ||
        (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Collections_Generic_IEnumerable_T } sequence &&
         AggregateShape.IsEntity(sequence.TypeArguments[0])) ||
        type.AllInterfaces.Any(static i =>
            i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T && AggregateShape.IsEntity(i.TypeArguments[0]));
}
