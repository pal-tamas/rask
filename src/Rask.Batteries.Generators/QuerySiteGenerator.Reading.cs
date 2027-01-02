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
    private sealed class SiteReading(Compilation compilation, INamedTypeSymbol component, string query, CancellationToken token)
    {
        private readonly HashSet<ISymbol> _followed = new(SymbolEqualityComparer.Default);
        private readonly HashSet<string> _keyed = new(System.StringComparer.Ordinal);
        private bool _unproven;

        public HashSet<INamedTypeSymbol> Reads { get; } = new(SymbolEqualityComparer.Default);

        public List<string> Key { get; } = [];

        public HashSet<string> Accessors { get; } = new(System.StringComparer.Ordinal);

        /// <summary>The component's <c>[QueryParam]</c> members it reads, and those of them that say which page of the rows it reads.</summary>
        public HashSet<string> Addressed { get; } = new(System.StringComparer.Ordinal);

        /// <inheritdoc cref="Addressed" />
        public HashSet<string> PagedBy { get; } = new(System.StringComparer.Ordinal);

        public bool UsesItems { get; private set; }

        /// <summary>Whether it reads the rows of the query it is the lambda of.</summary>
        public bool ReadsItself { get; private set; }

        /// <summary>
        ///     Whether the read is proven to answer alike for every session of a tenant: it reads nothing off the
        ///     component, and everything it reaches is read through or a library member that knows no user, clock or chance.
        /// </summary>
        public bool TenantOnly => !_unproven;

        /// <summary>Something the read reaches could not be proven the tenant's alone: the query stays the session's.</summary>
        public void Unproven() => _unproven = true;

        /// <summary>Reads <paramref name="body" />; <paramref name="own" /> when <c>this</c> in it is the component.</summary>
        public void Walk(IOperation body, int depth, bool own = true)
        {
            QueryCalls.CollectReads(body, compilation, Reads);
            NamedAggregates(body.Syntax);
            if (own)
            {
                Paged(body.Syntax);
            }

            foreach (var operation in body.DescendantsAndSelf())
            {
                token.ThrowIfCancellationRequested();
                switch (operation)
                {
                    case IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance } when own:
                        // The component itself: whatever it holds is this session's.
                        Unproven();
                        break;
                    case IFieldReferenceOperation { Field: var field, Instance: IInstanceReferenceOperation } when own:
                        Field(field);
                        break;
                    case IFieldReferenceOperation { Field: var field }:
                        Reached(field);
                        break;
                    case IPropertyReferenceOperation { Property: var property, Instance: IInstanceReferenceOperation } when own:
                        Property(property, depth);
                        break;
                    case IPropertyReferenceOperation { Property: var property }:
                        Through(property, depth, own);
                        break;
                    case IParameterReferenceOperation { Parameter: var parameter } when own:
                        Captured(parameter);
                        break;
                    case IInvocationOperation call:
                        Follow(call, depth, own);
                        break;
                    case IMethodReferenceOperation { Method: var method, Instance: var on }:
                        Enter(method, depth, own && InComponent(method) && (method.IsStatic || on is IInstanceReferenceOperation));
                        break;
                    case IObjectCreationOperation { Constructor: { } constructor }:
                        Enter(constructor, depth, own: false);
                        break;
                    case IInvalidOperation invalid:
                        Unbound(invalid, depth, own);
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
            if (own && !method.IsStatic)
            {
                // An instance method of the component is run on it: what it reads is the session's.
                Unproven();
            }

            if (Body(method) is not { } body)
            {
                Unproven();
                return;
            }

            if (_followed.Add(method.OriginalDefinition))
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

        // The member that says which page is read: what `.Paginate(Page, …)` and `.Skip((Page - 1) * 20)` are handed. By the
        // code, since a call on an aggregate binds to nothing here.
        private void Paged(SyntaxNode body)
        {
            foreach (var call in body.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>())
            {
                if (call is { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Paginate" or "Skip" }, ArgumentList.Arguments: { Count: > 0 } handed })
                {
                    PagedBy.UnionWith(AddressedIn(handed[0].Expression, 0));
                }
            }
        }

        private IEnumerable<string> AddressedIn(SyntaxNode code, int depth)
        {
            var model = compilation.GetSemanticModel(code.SyntaxTree);
            foreach (var name in code.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>())
            {
                if (model.GetSymbolInfo(name, token).Symbol is not IPropertySymbol property || !InComponent(property))
                {
                    continue;
                }

                if (IsAddressed(property))
                {
                    yield return property.Name;
                }
                else if (depth < MaxDepth && Body(property.GetMethod) is { } getter)
                {
                    // A computed one, `Start => (Page - 1) * 20`, is what it reads.
                    foreach (var read in AddressedIn(getter.Syntax, depth + 1))
                    {
                        yield return read;
                    }
                }
            }
        }

        private static bool IsAddressed(IPropertySymbol property) =>
            property.GetAttributes().Any(static a => a.AttributeClass is { Name: "QueryParamAttribute", ContainingNamespace: var ns } &&
                                                     string.Equals(ns.ToDisplayString(), "Rask.Core.Routing", System.StringComparison.Ordinal));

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

            if (IsAddressed(property))
            {
                Addressed.Add(property.Name);
            }

            if (QueryCalls.IsQueryType(property.Type))
            {
                if (string.Equals(property.Name, query, System.StringComparison.Ordinal))
                {
                    ReadsItself = true;
                    return;
                }

                // Another query's rows: this one reads again when they land.
                var rows = ((INamedTypeSymbol)property.Type).TypeArguments[0];
                AddKey(IsNameable(property.Type)
                    ? Wrap(Access(property) + ".Data", rows)
                    : Wrap("global::Rask.Core.QuerySites.RowsOf(" + Reflected(property) + ")", rows, isObject: true));

                return;
            }

            if (property.SetMethod is null && !IsValueLike(property.Type) && !IsMutable(property.Type) &&
                Body(property.GetMethod) is { } getter && _followed.Add(property))
            {
                // A computed property (`Sorted`, a ModelQuery) is read through: what it reads is the key.
                Walk(getter, depth + 1);
                return;
            }

            // A computed value is keyed as it is, and what it is computed of isn't: only whether that is these very rows.
            ReadsItself |= Body(property.GetMethod) is { } computed && ComesBack(computed, new HashSet<ISymbol>(SymbolEqualityComparer.Default));
            Value(property, property.Type);
        }

        private bool ComesBack(IOperation body, HashSet<ISymbol> seen)
        {
            return body.DescendantsAndSelf().Any(operation => operation switch
            {
                IPropertyReferenceOperation { Property: var read, Instance: IInstanceReferenceOperation } when QueryCalls.IsQueryType(read.Type) =>
                    string.Equals(read.Name, query, System.StringComparison.Ordinal),
                IPropertyReferenceOperation { Property: var read, Instance: IInstanceReferenceOperation } => Through(read.GetMethod),
                IInvocationOperation { TargetMethod: var called, Instance: IInstanceReferenceOperation } => Through(called),
                _ => false,
            });

            bool Through(IMethodSymbol? into) => into is not null && InComponent(into) && seen.Add(into) && Body(into) is { } on && ComesBack(on, seen);
        }

        // A primary-constructor parameter is component state the compiler keeps in a field named <name>P. A service
        // (`store`, `route`) is the same one for the component's life: only a value (`int id`) is keyed.
        private void Captured(IParameterSymbol parameter)
        {
            if (parameter.ContainingSymbol is IMethodSymbol { MethodKind: MethodKind.Constructor })
            {
                // A primary-constructor parameter, a service or a value, is the component's.
                Unproven();
            }

            if (parameter.ContainingSymbol is not IMethodSymbol { MethodKind: MethodKind.Constructor } constructor ||
                !InComponent(constructor) || !IsPrimary(constructor) || !IsValueLike(parameter.Type) || IsCollection(parameter.Type))
            {
                return;
            }

            if (!IsNameable(parameter.Type))
            {
                AddKey(Reflected(constructor.ContainingType, "<" + parameter.Name + ">P", isField: true));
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
            if (QueryCalls.IsQuery(method) || QueryCalls.IsCommand(method))
            {
                Unproven();
                return;
            }

            if (method.MethodKind == MethodKind.DelegateInvoke)
            {
                // Whatever the delegate holds is not known here.
                Unproven();
                return;
            }

            var ownMember = own && InComponent(method) && (method.IsStatic || call.Instance is IInstanceReferenceOperation);
            Enter(method, depth, ownMember);
        }

        // A member the read runs: read through when it has a body in source, else vetted as a library's.
        private void Enter(IMethodSymbol method, int depth, bool own)
        {
            if (TenantWide.IsRefused(method))
            {
                Unproven();
                return;
            }

            if (Body(method) is not { } body)
            {
                if (!IsPlainState(method) && !TenantWide.IsLibrarySafe(method))
                {
                    Unproven();
                }

                return;
            }

            if (method.IsVirtual || method.IsOverride || method.IsAbstract)
            {
                // The body read may not be the one that runs.
                Unproven();
            }

            if (depth >= MaxDepth)
            {
                if (!_followed.Contains(method.OriginalDefinition))
                {
                    Unproven();
                }

                return;
            }

            if (_followed.Add(method.OriginalDefinition))
            {
                Walk(body, depth + 1, own);
            }
        }

        // A property read off something other than the component: its getter is run like a method.
        private void Through(IPropertySymbol property, int depth, bool own)
        {
            if (property.GetMethod is { } getter)
            {
                Enter(getter, depth, own && InComponent(property) && property.IsStatic);
            }
            else if (TenantWide.IsRefused(property))
            {
                Unproven();
            }
        }

        // A field read anywhere: one that holds a value per flow (AsyncLocal, [ThreadStatic]) or the session's is refused.
        private void Reached(IFieldSymbol field)
        {
            if (TenantWide.IsRefused(field) || TenantWide.IsRefused(field.Type) ||
                field.GetAttributes().Any(static a => string.Equals(a.AttributeClass?.Name, "ThreadStaticAttribute", System.StringComparison.Ordinal)))
            {
                Unproven();
            }
        }

        // A member a source type holds with no body of its own to run: an auto-property's accessor, a constructor with
        // no body (a record's, a primary one), what the compiler writes for a record.
        private bool IsPlainState(IMethodSymbol method)
        {
            // An interface's or an abstract member has no body here, and the one that runs is not known.
            if (method.ContainingType is not { DeclaringSyntaxReferences.Length: > 0, TypeKind: not TypeKind.Interface } || method.IsAbstract)
            {
                return false;
            }

            return method.MethodKind == MethodKind.Constructor || method.IsImplicitlyDeclared ||
                   method.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(token) is AccessorDeclarationSyntax { Body: null, ExpressionBody: null };
        }

        // A call the generator cannot bind — a member the build generates, `Note.Where(…)`, `row.Name` off a read face.
        // It is the tenant's when it is made on an aggregate, a library type or a value the read holds; a generated
        // `Current` on anything but the tenant is the session's own row, and a name that binds to nothing is not known.
        private void Unbound(IOperation invalid, int depth, bool own)
        {
            Handed(invalid.Syntax, depth, own);

            // A call of a method that is there, handed a value whose type the build generates (`Twice(notes.Count)`):
            // what runs is one of the methods the name finds, each read through as if the call had bound.
            if (invalid.Syntax is InvocationExpressionSyntax unbound && Candidates(unbound) is { Length: > 0 } candidates)
            {
                EnterCandidates(candidates, depth, own, IsOnThis(unbound.Expression));
                return;
            }

            var target = invalid.Syntax switch
            {
                InvocationExpressionSyntax call => call.Expression,
                MemberAccessExpressionSyntax access => access,
                _ => null,
            };

            if (target is SimpleNameSyntax)
            {
                // A bare call the build generates: on the component, or a using static nothing here shows.
                Unproven();
                return;
            }

            if (target is MemberAccessExpressionSyntax member)
            {
                UnboundMember(member);
            }
        }

        // `Page(Company.Where(…), WithLines)`: a method handed on is run by the call. In one that binds to nothing here it is no reference
        // either, so it is found by its name.
        private void Handed(SyntaxNode code, int depth, bool own)
        {
            if (code is not InvocationExpressionSyntax { ArgumentList.Arguments: { Count: > 0 } handed })
            {
                return;
            }

            var model = compilation.GetSemanticModel(code.SyntaxTree);
            foreach (var name in handed.Select(static argument => argument.Expression))
            {
                if (name is not (SimpleNameSyntax or MemberAccessExpressionSyntax))
                {
                    continue;
                }

                foreach (var method in model.GetMemberGroup(name, token).OfType<IMethodSymbol>().Where(static method => method.DeclaringSyntaxReferences.Length > 0))
                {
                    var isOwn = own && InComponent(method) && (method.IsStatic || IsOnThis(name));
                    if (isOwn && !method.IsStatic)
                    {
                        Unproven();
                    }

                    Enter(method, depth, isOwn);
                }
            }
        }

        // Named bare or off `this`: a call on the component itself.
        private static bool IsOnThis(ExpressionSyntax name) => name is SimpleNameSyntax or MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax };

        private void EnterCandidates(IMethodSymbol[] candidates, int depth, bool own, bool isOnThis)
        {
            foreach (var candidate in candidates)
            {
                if (own && InComponent(candidate) && !candidate.IsStatic)
                {
                    Unproven();
                }

                Enter(candidate, depth, own && InComponent(candidate) && (candidate.IsStatic || isOnThis));
            }
        }

        // `x.Name` that binds to nothing: the tenant's when made on an aggregate, a library type or a value the read holds.
        private void UnboundMember(MemberAccessExpressionSyntax member)
        {
            var model = compilation.GetSemanticModel(member.SyntaxTree);
            var receiver = SymbolOf(model, member.Expression);
            var receiverType = receiver as ITypeSymbol ?? model.GetTypeInfo(member.Expression, token).Type;
            if (string.Equals(member.Name.Identifier.ValueText, "Current", System.StringComparison.Ordinal) && !TenantWide.IsTenant(receiverType))
            {
                Unproven();
                return;
            }

            // What it is made on binds to nothing either (`row.Supply`, `Note.Where(…)`): the name the chain starts from.
            if (receiver is null)
            {
                receiver = SymbolOf(model, Leftmost(member.Expression));
                if (receiver is null)
                {
                    Unproven();
                    return;
                }
            }

            var known = receiver switch
            {
                // `Note.Where(…)`: a read face the build generates onto an aggregate.
                INamedTypeSymbol type when AggregateShape.IsEntity(type) => true,
                INamedTypeSymbol type => type.DeclaringSyntaxReferences.Length == 0 && TenantWide.IsLibrarySafe(type),
                INamespaceSymbol => false,
                _ => true, // a value the read holds: a local, a parameter, what a call answered
            };

            if (!known)
            {
                Unproven();
            }
        }

        private IMethodSymbol[] Candidates(InvocationExpressionSyntax call)
        {
            var info = compilation.GetSemanticModel(call.SyntaxTree).GetSymbolInfo(call, token);
            return info.CandidateSymbols.OfType<IMethodSymbol>().ToArray();
        }

        private ISymbol? SymbolOf(SemanticModel model, ExpressionSyntax expression)
        {
            var info = model.GetSymbolInfo(expression, token);
            return info.Symbol ?? info.CandidateSymbols.FirstOrDefault();
        }

        // `a.B().C!.D` → `a`.
        private static ExpressionSyntax Leftmost(ExpressionSyntax expression)
        {
            while (true)
            {
                switch (expression)
                {
                    case MemberAccessExpressionSyntax access:
                        expression = access.Expression;
                        break;
                    case InvocationExpressionSyntax call:
                        expression = call.Expression;
                        break;
                    case ElementAccessExpressionSyntax element:
                        expression = element.Expression;
                        break;
                    case PostfixUnaryExpressionSyntax postfix:
                        expression = postfix.Operand;
                        break;
                    case ParenthesizedExpressionSyntax parenthesized:
                        expression = parenthesized.Expression;
                        break;
                    case AwaitExpressionSyntax awaited:
                        expression = awaited.Expression;
                        break;
                    default:
                        return expression;
                }
            }
        }

        private void Value(ISymbol member, ITypeSymbol type)
        {
            if (!IsNameable(type))
            {
                Unnameable(member, type);
                return;
            }

            var read = Access(member);

            if (!IsMutable(type))
            {
                AddKey(Wrap(read, type));
                return;
            }

            // A mutable class — a filter a handler sets in place — is keyed by what it holds, not by which one it is.
            foreach (var settable in Settable((INamedTypeSymbol)type))
            {
                AddKey(Wrap(read + "?." + settable.Name, settable.Type));
            }
        }

        // A type no code outside the component can write, a class nested in it for itself, or one the build generates beside this: state all the same.
        private void Unnameable(ISymbol member, ITypeSymbol type)
        {
            var read = compilation.IsSymbolAccessibleWithin(member, compilation.Assembly) ? "c." + member.Name : Reflected(member);
            if (!IsMutable(type))
            {
                AddKey(Wrap(read, type, isObject: true));
                return;
            }

            // Kept by the trimmer by name: the generated code cannot write typeof of it.
            Accessors.Add(
                "    [global::System.Diagnostics.CodeAnalysis.DynamicDependency(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicProperties, "
                + CodeText.Literal(MetadataNameOf((INamedTypeSymbol)type)) + ", " + CodeText.Literal(compilation.AssemblyName ?? "") + ")]\n    [global::System.Runtime.CompilerServices.ModuleInitializer]\n    internal static void __Keep_"
                + Safe(type.ToDisplayString()) + "()\n    {\n    }");
            foreach (var settable in Settable((INamedTypeSymbol)type))
            {
                AddKey(Wrap("global::Rask.Core.QuerySites.MemberOf(" + read + ", " + CodeText.Literal(settable.Name) + ")", settable.Type, isObject: true));
            }
        }

        private static string MetadataNameOf(INamedTypeSymbol type)
        {
            if (type.ContainingType is { } outer)
            {
                return MetadataNameOf(outer) + "+" + type.MetadataName;
            }

            var ns = type.ContainingNamespace is { IsGlobalNamespace: false } named ? named.ToDisplayString() + "." : "";
            return ns + type.MetadataName;
        }

        private string Reflected(ISymbol member) => Reflected(member.ContainingType, member.Name, member is IFieldSymbol);

        private string Reflected(INamedTypeSymbol owner, string name, bool isField)
        {
            var holder = "__Raw_" + Safe(owner.Name) + "_" + Safe(name);
            var kind = isField ? "Field" : "Property";
            Accessors.Add(
                "    private static readonly global::System.Reflection." + kind + "Info " + holder + " = typeof(" + owner.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
                + ").Get" + kind + "(" + CodeText.Literal(name)
                + ", global::System.Reflection.BindingFlags.Instance | global::System.Reflection.BindingFlags.Public | global::System.Reflection.BindingFlags.NonPublic)!;");
            return holder + ".GetValue(c)";
        }

        private void AddKey(string read)
        {
            if (_keyed.Add(read))
            {
                Key.Add(read);
            }
        }

        private string Wrap(string read, ITypeSymbol type, bool isObject = false)
        {
            if (!IsCollection(type))
            {
                return read;
            }

            UsesItems = true;
            return "__Items.Of(" + read + (isObject ? " as global::System.Collections.IEnumerable" : "") + ")";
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
