using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

public sealed partial class QuerySiteGenerator
{
    // How far a read is followed through the methods it calls.
    private const int MaxDepth = 4;

    private static readonly SymbolDisplayFormat TypeFormat =
        SymbolDisplayFormat.FullyQualifiedFormat.AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    /// <summary>
    ///     One query lambda read through: the aggregates it reaches, and the component state it reads — each as the C#
    ///     that reads it off <c>c</c>, the component — with the accessors that reach the private ones.
    /// </summary>
    private sealed class SiteReading(Compilation compilation, INamedTypeSymbol component, CancellationToken token)
    {
        private readonly HashSet<ISymbol> _followed = new(SymbolEqualityComparer.Default);
        private readonly HashSet<string> _keyed = new(System.StringComparer.Ordinal);

        public HashSet<INamedTypeSymbol> Reads { get; } = new(SymbolEqualityComparer.Default);

        public List<string> Key { get; } = [];

        public HashSet<string> Accessors { get; } = new(System.StringComparer.Ordinal);

        public bool UsesItems { get; private set; }

        /// <summary>Reads <paramref name="body" />; <paramref name="own" /> when <c>this</c> in it is the component.</summary>
        public void Walk(IOperation body, int depth, bool own = true)
        {
            QueryCalls.CollectReads(body, compilation, Reads);
            NamedAggregates(body.Syntax);
            foreach (var operation in body.DescendantsAndSelf())
            {
                token.ThrowIfCancellationRequested();
                switch (operation)
                {
                    case IFieldReferenceOperation { Field: var field, Instance: IInstanceReferenceOperation } when own:
                        Field(field);
                        break;
                    case IPropertyReferenceOperation { Property: var property, Instance: IInstanceReferenceOperation } when own:
                        Property(property, depth);
                        break;
                    case IParameterReferenceOperation { Parameter: var parameter } when own:
                        Captured(parameter);
                        break;
                    case IInvocationOperation call:
                        Follow(call, depth, own);
                        break;
                }
            }
        }

        /// <summary>
        ///     Reads <paramref name="method" />, a query's method group, as <c>() =&gt; method()</c> calls it:
        ///     <paramref name="onComponent" /> when it is named bare or off <c>this</c>.
        /// </summary>
        public void Call(IMethodSymbol method, bool onComponent)
        {
            var own = InComponent(method) && (method.IsStatic || (onComponent && method.MethodKind != MethodKind.LocalFunction));
            if (Body(method) is { } body && _followed.Add(method.OriginalDefinition))
            {
                Walk(body, 1, own);
            }
        }

        // `Note.Where(…)` binds to nothing in a generator's compilation (the member is generated), so no operation is
        // typed by Note: the aggregate is read where the code names it.
        private void NamedAggregates(SyntaxNode body)
        {
            var model = compilation.GetSemanticModel(body.SyntaxTree);
            foreach (var name in body.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>())
            {
                if (model.GetSymbolInfo(name, token).Symbol is INamedTypeSymbol type && AggregateShape.IsEntity(type) &&
                    type.DeclaringSyntaxReferences.Length > 0)
                {
                    Reads.Add(type.OriginalDefinition);
                }
            }
        }

        private void Field(IFieldSymbol field)
        {
            // A static or a const is no state of the instance; a member an object initializer sets (`new Filter { X = … }`)
            // is not the component's. The backing field a `field` accessor reads is the property's, keyed or followed as it.
            if (field.IsStatic || field.IsConst || field.IsImplicitlyDeclared || !InComponent(field))
            {
                return;
            }

            // A readonly field of a value that cannot change in place holds the same thing for the component's life.
            if (field.IsReadOnly && !IsMutable(field.Type) && !IsCollection(field.Type))
            {
                return;
            }

            Value(field, field.Type);
        }

        private void Property(IPropertySymbol property, int depth)
        {
            if (property.IsStatic || property.IsIndexer || !InComponent(property) || QueryCalls.IsCommandType(property.Type))
            {
                return;
            }

            if (QueryCalls.IsQueryType(property.Type))
            {
                // Another query's rows: this one reads again when they land.
                if (IsNameable(property.Type))
                {
                    var rows = ((INamedTypeSymbol)property.Type).TypeArguments[0];
                    AddKey(Wrap(Access(property) + ".Data", rows));
                }

                return;
            }

            if (property.SetMethod is null && !IsValueLike(property.Type) && !IsMutable(property.Type) &&
                Body(property.GetMethod) is { } getter && _followed.Add(property))
            {
                // A computed property (`Sorted`, a ModelQuery) is read through: what it reads is the key.
                Walk(getter, depth + 1);
                return;
            }

            Value(property, property.Type);
        }

        // A primary-constructor parameter is component state the compiler keeps in a field named <name>P. A service
        // (`store`, `route`) is the same one for the component's life: only a value (`int id`) is keyed.
        private void Captured(IParameterSymbol parameter)
        {
            if (parameter.ContainingSymbol is not IMethodSymbol { MethodKind: MethodKind.Constructor } constructor ||
                !InComponent(constructor) || !IsPrimary(constructor) || !IsValueLike(parameter.Type) || IsCollection(parameter.Type) ||
                !IsNameable(parameter.Type))
            {
                return;
            }

            var owner = constructor.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            var accessor = "__Captured_" + Safe(constructor.ContainingType.Name) + "_" + Safe(parameter.Name);
            Accessors.Add(
                "    [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.Field, Name = "
                + CodeText.Literal("<" + parameter.Name + ">P") + ")]\n    private static extern ref " + parameter.Type.ToDisplayString(TypeFormat) + " "
                + accessor + "(" + owner + " c);");
            AddKey(accessor + "(c)");
        }

        private bool IsPrimary(IMethodSymbol constructor) =>
            constructor.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(token) is TypeDeclarationSyntax;

        private void Follow(IInvocationOperation call, int depth, bool own)
        {
            var method = call.TargetMethod;
            if (depth >= MaxDepth || QueryCalls.IsQuery(method) || QueryCalls.IsCommand(method) ||
                Body(method) is not { } body || !_followed.Add(method.OriginalDefinition))
            {
                return;
            }

            var ownMember = own && InComponent(method) && (method.IsStatic || call.Instance is IInstanceReferenceOperation);
            Walk(body, depth + 1, ownMember);
        }

        private void Value(ISymbol member, ITypeSymbol type)
        {
            if (!IsNameable(type))
            {
                return;
            }

            var read = Access(member);

            if (!IsMutable(type))
            {
                AddKey(Wrap(read, type));
                return;
            }

            // A mutable class — a filter a handler sets in place — is keyed by what it holds, not by which one it is.
            foreach (var settable in Settable((INamedTypeSymbol)type).Where(p => IsNameable(p.Type)))
            {
                AddKey(Wrap(read + "?." + settable.Name, settable.Type));
            }
        }

        private void AddKey(string read)
        {
            if (_keyed.Add(read))
            {
                Key.Add(read);
            }
        }

        private string Wrap(string read, ITypeSymbol type)
        {
            if (!IsCollection(type))
            {
                return read;
            }

            UsesItems = true;
            return "__Items.Of(" + read + ")";
        }

        // `c.Page` when a file class beside the component can read it; an [UnsafeAccessor] when it is private.
        // The member is the component's own (or a base's), so its type is one the file class can name.
        private string Access(ISymbol member)
        {
            if (compilation.IsSymbolAccessibleWithin(member, compilation.Assembly))
            {
                return "c." + member.Name;
            }

            var owner = member.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            var accessor = new StringBuilder("__");
            if (member is IFieldSymbol field)
            {
                accessor.Append("Field_").Append(Safe(field.ContainingType.Name)).Append('_').Append(Safe(field.Name));
                Accessors.Add(
                    "    [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.Field, Name = "
                    + CodeText.Literal(field.Name) + ")]\n    private static extern ref " + field.Type.ToDisplayString(TypeFormat) + " "
                    + accessor + "(" + owner + " c);");
            }
            else
            {
                var property = (IPropertySymbol)member;
                accessor.Append("Get_").Append(Safe(property.ContainingType.Name)).Append('_').Append(Safe(property.Name));
                Accessors.Add(
                    "    [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.Method, Name = "
                    + CodeText.Literal("get_" + property.Name) + ")]\n    private static extern " + property.Type.ToDisplayString(TypeFormat) + " "
                    + accessor + "(" + owner + " c);");
            }

            return accessor + "(c)";
        }

        // The body a method runs, bound — for a method, an accessor or an expression-bodied property declared in source.
        private IOperation? Body(IMethodSymbol? method)
        {
            if (method?.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(token) is not { } syntax)
            {
                return null;
            }

            SyntaxNode? body = syntax switch
            {
                BaseMethodDeclarationSyntax declared => (SyntaxNode?)declared.Body ?? declared.ExpressionBody,
                AccessorDeclarationSyntax accessor => (SyntaxNode?)accessor.Body ?? accessor.ExpressionBody,
                ArrowExpressionClauseSyntax arrow => arrow,
                LocalFunctionStatementSyntax local => (SyntaxNode?)local.Body ?? local.ExpressionBody,
                _ => null,
            };

            return body is null ? null : compilation.GetSemanticModel(body.SyntaxTree).GetOperation(body, token);
        }

        private bool InComponent(ISymbol member)
        {
            for (var type = component; type is not null; type = type.BaseType)
            {
                if (SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, member.ContainingType?.OriginalDefinition))
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsNameable(ITypeSymbol type) =>
            type is not IErrorTypeSymbol && compilation.IsSymbolAccessibleWithin(type, compilation.Assembly);

        private static bool IsMutable(ITypeSymbol type) =>
            type is INamedTypeSymbol { TypeKind: TypeKind.Class, IsRecord: false, SpecialType: SpecialType.None } named &&
            named.DeclaringSyntaxReferences.Length > 0 &&
            !IsCollection(named) && !QueryCalls.IsComponent(named) && !AggregateShape.IsEntity(named) &&
            Settable(named).Any();
    }

    private static IEnumerable<IPropertySymbol> Settable(INamedTypeSymbol type) =>
        type.GetMembers().OfType<IPropertySymbol>().Where(static p =>
            p is { IsStatic: false, IsIndexer: false, DeclaredAccessibility: Accessibility.Public, GetMethod.DeclaredAccessibility: Accessibility.Public } &&
            p.SetMethod is { DeclaredAccessibility: Accessibility.Public, IsInitOnly: false });

    // A value compared by what it holds: a number, a text, an enum, a struct, a record — or a collection, by its items.
    private static bool IsValueLike(ITypeSymbol type) =>
        type.SpecialType != SpecialType.None || type.TypeKind == TypeKind.Enum || type.IsValueType || type.IsRecord || IsCollection(type);

    private static bool IsCollection(ITypeSymbol type) =>
        type.SpecialType != SpecialType.System_String &&
        (type.TypeKind == TypeKind.Array || type.AllInterfaces.Any(static i => i.SpecialType == SpecialType.System_Collections_IEnumerable));

    private static string Safe(string name)
    {
        var safe = new StringBuilder(name.Length);
        foreach (var c in name)
        {
            safe.Append(char.IsLetterOrDigit(c) || c == '_' ? c : '_');
        }

        return safe.ToString();
    }
}
