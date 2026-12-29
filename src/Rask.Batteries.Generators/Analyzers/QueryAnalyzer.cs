using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     The query rules of a component: data is read in a <c>Query(…)</c> and written through an entry or a
///     <c>Command(…)</c>, never in <c>Render</c>.
/// </summary>
/// <remarks>
///     <para>RASK260 — data read in <c>Render</c>, in a member <c>Render</c> calls, or in a lambda it runs in place (<c>Select</c>). Handlers and hooks may read.</para>
///     <para>RASK261 — an aggregate's own method called from a component: the entry loads, checks and saves.</para>
///     <para>RASK262 — a write inside a <c>Query(…)</c> lambda: a query runs again whenever it likes.</para>
///     <para>RASK263 — an <c>On(E)</c> that only reloads a query: <c>.On&lt;E&gt;()</c> on the query says it.</para>
///     <para>RASK264 — a <c>Query(…)</c>/<c>Command(…)</c> lambda reading a local or parameter of the member it is in.</para>
///     <para>RASK265 — <c>.On&lt;E&gt;()</c> on a query with <c>E</c> not an <c>IEvent</c>.</para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class QueryAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The name the RASK260 fix gives the query it extracts.</summary>
    public const string NameProperty = "Name";

    /// <summary>The type the extracted query reads, as C# names it at the read.</summary>
    public const string TypeProperty = "Type";

    /// <summary>Set ("1") when RASK261's entry takes the aggregate's version after its id.</summary>
    public const string VersionProperty = "Version";

    /// <summary>The aggregate RASK261's entry is on.</summary>
    public const string AggregateProperty = "Aggregate";

    /// <summary>The query RASK263's <c>On</c> reloads, and the event it hears.</summary>
    public const string QueryProperty = "Query";

    /// <summary>The event RASK263's <c>On</c> hears, as written.</summary>
    public const string EventProperty = "Event";

    private const int MaxDepth = 4;

    /// <summary>RASK260: Data is read in Render.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public bool Open { get; private set; }
    /// }
    ///
    /// public sealed partial class OpenOrders : Component
    /// {
    ///     protected override Component? Render() => P[$"{Order.Where(o => o.Open).Count().Result} open"];   // RASK260
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public bool Open { get; private set; }
    /// }
    ///
    /// public sealed partial class OpenOrders : Component
    /// {
    ///     private Query<int> OpenCount => Query(() => Order.Where(o => o.Open).Count());
    ///
    ///     protected override Component? Render() => P[$"{OpenCount.Data} open"];
    /// }
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask260 = Error(
        "RASK260",
        "Data is read in Render",
        "'{0}' reads data while '{1}' renders — read it in a Query: 'Query<…> X => Query(() => …){2};' and show 'X.Data'",
        "Render runs on every change and must not wait on the database or a service. A Query reads once, keeps the rows, reads "
        + "again when what it reads is saved — or, for a service's own state, when the event its '.On<E>()' names is published — "
        + "and lets Render show the rows it has.");

    /// <summary>RASK261: A component runs an aggregate's method.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public string Name { get; private set; } = "";
    ///
    ///     public void Rename(string name) => Name = name;
    /// }
    ///
    /// public sealed partial class ProductRow : Component
    /// {
    ///     public void Save(Product product) => product.Rename("Tea");   // RASK261
    ///
    ///     protected override Component? Render() => P["Tea"];
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public string Name { get; private set; } = "";
    ///
    ///     public void Rename(string name) => Name = name;
    /// }
    ///
    /// public sealed partial class ProductRow : Component
    /// {
    ///     public Task Save(Product product) => Product.Rename(product.Id, product.Version, "Tea");
    ///
    ///     protected override Component? Render() => P["Tea"];
    /// }
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask261 = Error(
        "RASK261",
        "A component runs an aggregate's method",
        "'{0}.{1}(…)' changes an aggregate this component holds, which saves nothing — call the entry 'await {0}.{1}(id, …)'",
        "Every public method of an aggregate has a generated entry that loads it, asks the roles its Configure names, runs "
        + "the method and saves, in one transaction. A component calls the entry; the aggregate it shows is a read.");

    /// <summary>RASK262: A query writes.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public string Name { get; private set; } = "";
    ///
    ///     public static Task<Product> Create(string name) => Create<Product>(() => new Product { Name = name });
    /// }
    ///
    /// public sealed partial class NewProduct : Component
    /// {
    ///     private Query<Product> Made => Query(() => Product.Create("Tea"));   // RASK262
    ///
    ///     protected override Component? Render() => P["Tea"];
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public string Name { get; private set; } = "";
    ///
    ///     public static Task<Product> Create(string name) => Create<Product>(() => new Product { Name = name });
    /// }
    ///
    /// public sealed partial class NewProduct : Component
    /// {
    ///     private Command Make => Command(() => Product.Create("Tea"));
    ///
    ///     protected override Component? Render() => P["Tea"];
    /// }
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask262 = Error(
        "RASK262",
        "A query writes",
        "'{0}' writes inside a Query — a query reads again whenever what it reads changes; write in a Command(…)",
        "A Query runs when it is first shown and again on every save it reads, so a write in it runs an unknown number of "
        + "times. Writes go in a Command(…) or a handler.");

    /// <summary>RASK263: An On only reloads a query.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public bool Open { get; private set; }
    /// }
    ///
    /// public sealed record OrdersChanged : IEvent;
    ///
    /// public sealed partial class OpenOrders : Component
    /// {
    ///     private Query<int> OpenCount => Query(() => Order.Where(o => o.Open).Count());
    ///
    ///     private void On(OrdersChanged e) => OpenCount.Reload();   // RASK263
    ///
    ///     protected override Component? Render() => P[$"{OpenCount.Data} open"];
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public bool Open { get; private set; }
    /// }
    ///
    /// public sealed record OrdersChanged : IEvent;
    ///
    /// public sealed partial class OpenOrders : Component
    /// {
    ///     private Query<int> OpenCount => Query(() => Order.Where(o => o.Open).Count()).On<OrdersChanged>();
    ///
    ///     protected override Component? Render() => P[$"{OpenCount.Data} open"];
    /// }
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask263 = Error(
        "RASK263",
        "An On only reloads a query",
        "'On({0})' only reloads '{1}' — say it on the query: '{1} => Query(…).On<{0}>()'",
        "A handler whose whole body reloads one query is the query naming the event it reads again on. "
        + "'.On<E>()' on the query says it where the query is declared.");

    /// <summary>RASK264: A query or command reads a local.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public string Name { get; private set; } = "";
    ///
    ///     public static Task<Product> Create(string name) => Create<Product>(() => new Product { Name = name });
    /// }
    ///
    /// public sealed partial class NewProduct : Component
    /// {
    ///     private Command MakeNamed(string name) => Command(() => Product.Create(name));   // RASK264
    ///
    ///     protected override Component? Render() => P["Tea"];
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public string Name { get; private set; } = "";
    ///
    ///     public static Task<Product> Create(string name) => Create<Product>(() => new Product { Name = name });
    /// }
    ///
    /// public sealed partial class NewProduct : Component
    /// {
    ///     private Command<string, Product> Make => Command((string name) => Product.Create(name));
    ///
    ///     protected override Component? Render() => P["Tea"];
    /// }
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask264 = Error(
        "RASK264",
        "A query or command reads a local",
        "The lambda reads '{0}', a {1} of '{2}' — the query keeps its first value; declare it as a property over component state",
        "A Query or Command is made once per call site for the component's life, so a local or parameter it captures "
        + "keeps the value of the first call. Component state (a field, a property, a [QueryParam]) is read afresh, and a "
        + "change to it reads the query again.");

    /// <summary>RASK265: A query listens for what is not an event.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public bool Open { get; private set; }
    /// }
    ///
    /// public sealed record OrderFilter(bool Open);
    ///
    /// public sealed partial class OpenOrders : Component
    /// {
    ///     private Query<int> OpenCount => Query(() => Order.Where(o => o.Open).Count()).On<OrderFilter>();   // RASK265
    ///
    ///     protected override Component? Render() => P[$"{OpenCount.Data} open"];
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public bool Open { get; private set; }
    /// }
    ///
    /// public sealed record OrdersChanged : IEvent;
    ///
    /// public sealed partial class OpenOrders : Component
    /// {
    ///     private Query<int> OpenCount => Query(() => Order.Where(o => o.Open).Count()).On<OrdersChanged>();
    ///
    ///     protected override Component? Render() => P[$"{OpenCount.Data} open"];
    /// }
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask265 = Error(
        "RASK265",
        "A query listens for what is not an event",
        "'.On<{0}>()': '{0}' is not an IEvent, so nothing ever publishes it",
        "A query reads again when an event it names is published, and only IEvents are published.");

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Rask260, Rask261, Rask262, Rask263, Rask264, Rask265);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (QueryCalls.IsFramework(start.Compilation))
            {
                return;
            }

            start.RegisterOperationAction(AnalyzeCall, OperationKind.Invocation);
            start.RegisterSymbolAction(AnalyzeComponent, SymbolKind.NamedType);
            start.RegisterSymbolAction(AnalyzeOn, SymbolKind.Method);
        });
    }

    private static DiagnosticDescriptor Error(string id, string title, string message, string description) =>
        new(id, title, message, DiagnosticHelp.Category, DiagnosticSeverity.Error, isEnabledByDefault: true, description: description,
            helpLinkUri: DiagnosticHelp.Link(id));

    // RASK261, RASK262, RASK264, RASK265: per call, in a component.
    private static void AnalyzeCall(OperationAnalysisContext context)
    {
        var call = (IInvocationOperation)context.Operation;
        if (!QueryCalls.IsComponent(context.ContainingSymbol.ContainingType))
        {
            return;
        }

        if (QueryCalls.IsAggregateOperation(call) is { } aggregate && !IsHandedIn(call))
        {
            ReportOperation(context, call, aggregate);
        }

        var method = call.TargetMethod;
        if (QueryCalls.IsOn(method) && !EventHandlerGenerator.IsEvent(method.TypeArguments[0]))
        {
            var at = call.Syntax is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } ? access.Name.GetLocation() : call.Syntax.GetLocation();
            context.ReportDiagnostic(Diagnostic.Create(Rask265, at, method.TypeArguments[0].ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
        }

        var isQuery = QueryCalls.IsQuery(method);
        if ((!isQuery && !QueryCalls.IsCommand(method)) || QueryCalls.LambdaOf(call) is not { } lambda)
        {
            return;
        }

        foreach (var part in lambda.Body.DescendantsAndSelf())
        {
            if (isQuery && part is IInvocationOperation write && QueryCalls.IsDataWrite(write))
            {
                context.ReportDiagnostic(Diagnostic.Create(Rask262, write.Syntax.GetLocation(), Called(write)));
            }

            if (Captured(part, lambda.Syntax) is { } captured)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    Rask264, part.Syntax.GetLocation(), captured.Name, captured is ILocalSymbol ? "local" : "parameter", MemberName(context.ContainingSymbol)));
            }
        }
    }

    // A local or parameter the lambda takes from the member it is written in — not one it declares itself (its own
    // `ct`, `id`, a pattern variable), and not a primary-constructor parameter, which is component state.
    internal static ISymbol? Captured(IOperation part, SyntaxNode lambda)
    {
        ISymbol? symbol = part switch
        {
            ILocalReferenceOperation local => local.Local,
            IParameterReferenceOperation parameter => parameter.Parameter,
            _ => null,
        };

        if (symbol is null || symbol.Locations.FirstOrDefault() is not { IsInSource: true } declared ||
            (declared.SourceTree == lambda.SyntaxTree && lambda.Span.Contains(declared.SourceSpan)))
        {
            return null;
        }

        if (symbol is IParameterSymbol { ContainingSymbol: IMethodSymbol { MethodKind: MethodKind.Constructor } constructor } &&
            constructor.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is TypeDeclarationSyntax)
        {
            return null;
        }

        return symbol;
    }

    // `auth.Register(…, (User user) => user.Rename(name))`: an aggregate handed to the lambda the call is in, to be set
    // up before the code that handed it saves it — the component does not hold it, and there is no entry yet to call.
    private static bool IsHandedIn(IInvocationOperation call)
    {
        if (QueryCalls.Unwrap(call.Instance!) is not IParameterReferenceOperation { Parameter.ContainingSymbol: IMethodSymbol { MethodKind: MethodKind.AnonymousFunction } owner })
        {
            return false;
        }

        for (var parent = call.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is IAnonymousFunctionOperation lambda)
            {
                return SymbolEqualityComparer.Default.Equals(lambda.Symbol, owner);
            }
        }

        return false;
    }

    private static void ReportOperation(OperationAnalysisContext context, IInvocationOperation call, INamedTypeSymbol aggregate)
    {
        var entry = OperationEntries.Named(aggregate, call.TargetMethod.Name).FirstOrDefault();
        var properties = ImmutableDictionary<string, string?>.Empty.Add(AggregateProperty, aggregate.Name);
        if (entry is { Parameters.Length: > 1 } && string.Equals(entry.Parameters[1].Name, "version", StringComparison.Ordinal))
        {
            properties = properties.Add(VersionProperty, "1");
        }

        context.ReportDiagnostic(Diagnostic.Create(Rask261, call.Syntax.GetLocation(), properties, aggregate.Name, call.TargetMethod.Name));
    }

    // RASK260: what Render reads, and what the members it calls read.
    private static void AnalyzeComponent(SymbolAnalysisContext context)
    {
        var component = (INamedTypeSymbol)context.Symbol;
        if (component.TypeKind != TypeKind.Class || !QueryCalls.IsComponent(component))
        {
            return;
        }

        foreach (var render in component.GetMembers("Render").OfType<IMethodSymbol>().Where(static m => m is { IsStatic: false, Parameters.Length: 0 }))
        {
            var walk = new RenderWalk(context, component, render);
            if (Body(render, context.Compilation, context.CancellationToken) is { } body)
            {
                walk.Walk(body, 0);
            }
        }
    }

    // RASK263: an On(E) of a component whose whole body is `X.Reload()`.
    private static void AnalyzeOn(SymbolAnalysisContext context)
    {
        var method = (IMethodSymbol)context.Symbol;
        if (method is not { Name: "On", IsStatic: false, Parameters.Length: 1 } || !QueryCalls.IsComponent(method.ContainingType) ||
            !EventHandlerGenerator.IsEvent(method.Parameters[0].Type) ||
            Body(method, context.Compilation, context.CancellationToken) is not { } body ||
            OnlyReload(body) is not { } query)
        {
            return;
        }

        var e = method.Parameters[0].Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
        var properties = ImmutableDictionary<string, string?>.Empty.Add(QueryProperty, query.Name).Add(EventProperty, e);
        context.ReportDiagnostic(Diagnostic.Create(Rask263, method.Locations[0], properties, e, query.Name));
    }

    // The query property whose Reload() is the whole of the body: `=> X.Reload()`, `{ await X.Reload(); }`, `return X.Reload();`.
    private static IPropertySymbol? OnlyReload(IOperation body)
    {
        var statements = body is IBlockOperation block ? block.Operations.Where(static o => o is not IReturnOperation { ReturnedValue: null }).ToList() : [body];
        if (statements.Count != 1)
        {
            return null;
        }

        var value = statements[0] switch
        {
            IExpressionStatementOperation statement => statement.Operation,
            IReturnOperation { ReturnedValue: { } returned } => returned,
            var other => other,
        };
        value = QueryCalls.Unwrap(value);
        if (value is IAwaitOperation awaited)
        {
            value = QueryCalls.Unwrap(awaited.Operation);
        }

        return value is IInvocationOperation
        {
            TargetMethod.Name: "Reload",
            Arguments.Length: 0,
            Instance: IPropertyReferenceOperation { Instance: IInstanceReferenceOperation, Property: var property },
        } && QueryCalls.IsQueryType(property.Type)
            ? property
            : null;
    }

    private static IOperation? Body(IMethodSymbol method, Compilation compilation, CancellationToken token)
    {
        if (method.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(token) is not { } syntax)
        {
            return null;
        }

        SyntaxNode? body = syntax switch
        {
            BaseMethodDeclarationSyntax declared => (SyntaxNode?)declared.Body ?? declared.ExpressionBody,
            AccessorDeclarationSyntax accessor => (SyntaxNode?)accessor.Body ?? accessor.ExpressionBody,
            ArrowExpressionClauseSyntax arrow => arrow,
            _ => null,
        };

        // A member Render calls may live in another file of a partial component, whose tree no context of this symbol
        // action carries a model for; one is asked for per member followed, never per node.
#pragma warning disable RS1030
        return body is null ? null : compilation.GetSemanticModel(body.SyntaxTree).GetOperation(body, token);
#pragma warning restore RS1030
    }

    private static string Called(IInvocationOperation call) =>
        (QueryCalls.OwnerOf(call.TargetMethod)?.Name is { } owner && call.TargetMethod.IsStatic ? owner + "." : "") + call.TargetMethod.Name + "(…)";

    private static string MemberName(ISymbol symbol) =>
        symbol is IMethodSymbol { AssociatedSymbol: { } associated } ? associated.Name : symbol.Name;

    /// <summary>One <c>Render</c> read through, into the component's own members it calls, but not into lambdas.</summary>
    private sealed class RenderWalk(SymbolAnalysisContext context, INamedTypeSymbol component, IMethodSymbol render)
    {
        private readonly INamedTypeSymbol _component = component;
        private readonly HashSet<ISymbol> _seen = new(SymbolEqualityComparer.Default) { render };
        private readonly HashSet<string> _names = new(component.GetMembers().Select(static m => m.Name), StringComparer.Ordinal);

        public void Walk(IOperation body, int depth)
        {
            foreach (var part in Operations(body))
            {
                switch (part)
                {
                    case IAwaitOperation awaited when QueryCalls.IsDataRead(awaited) || Reads(awaited.Operation, depth):
                        Report(awaited, awaited.Type);
                        break;
                    case IInvocationOperation call when !IsAwaited(call) && Reads(call, depth):
                        Report(call, IsWork(call.Type) ? null : call.Type);
                        break;
                    case IInvocationOperation call when IsOwn(call.Instance, call.TargetMethod) && depth < MaxDepth && _seen.Add(call.TargetMethod.OriginalDefinition):
                        Into(call.TargetMethod, depth);
                        break;
                    case IPropertyReferenceOperation { Property: var property } reference when IsOwn(reference.Instance, property) &&
                                                                                              !QueryCalls.IsQueryType(property.Type) &&
                                                                                              property.GetMethod is { } getter &&
                                                                                              depth < MaxDepth && _seen.Add(property):
                        Into(getter, depth);
                        break;
                }
            }
        }

        // The operations Render runs as it renders: those of a lambda that runs in place (`pistols.Select(p => board.StatusOf(p.Id))`)
        // too, not those of one a handler or a query runs later.
        private static IEnumerable<IOperation> Operations(IOperation root)
        {
            var pending = new Stack<IOperation>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                var operation = pending.Pop();
                yield return operation;
                foreach (var child in operation.ChildOperations)
                {
                    if (child is IDelegateCreationOperation { Target: IAnonymousFunctionOperation lambda } creation && QueryCalls.RunsInPlace(creation))
                    {
                        pending.Push(lambda.Body);
                    }
                    else if (child is not (IAnonymousFunctionOperation or ILocalFunctionOperation or IDelegateCreationOperation))
                    {
                        pending.Push(child);
                    }
                }
            }
        }

        private void Into(IMethodSymbol method, int depth)
        {
            if (Body(method, context.Compilation, context.CancellationToken) is { } body)
            {
                Walk(body, depth + 1);
            }
        }

        private bool IsOwn(IOperation? instance, ISymbol member) =>
            !member.IsStatic && instance is IInstanceReferenceOperation && member.DeclaringSyntaxReferences.Length > 0 && InComponent(member);

        private bool InComponent(ISymbol member)
        {
            for (var type = _component; type is not null; type = type.BaseType)
            {
                if (SymbolEqualityComparer.Default.Equals(type, member.ContainingType))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsAwaited(IInvocationOperation call) => call.Parent is IAwaitOperation;

        // A read: the read face or an aggregate, a call on a service the component was handed, or a method of the app
        // that does one of those.
        private bool Reads(IOperation operation, int depth)
        {
            operation = QueryCalls.Unwrap(operation);
            if (operation is IAwaitOperation awaited)
            {
                return QueryCalls.IsDataRead(awaited);
            }

            if (operation is not IInvocationOperation call || call.TargetMethod.ReturnsVoid)
            {
                return false;
            }

            if (QueryCalls.IsDataRead(call) || IsServiceCall(call))
            {
                return true;
            }

            var method = call.TargetMethod;
            return depth < MaxDepth && !InComponent(method) && method.DeclaringSyntaxReferences.Length > 0 &&
                   method.ContainingType is { } holder && !AggregateShape.IsEntity(holder) &&
                   Body(method, context.Compilation, context.CancellationToken) is { } body &&
                   body.DescendantsAndSelf().Any(o => o is IInvocationOperation inner && !ReferenceEquals(inner, call) &&
                                                      (QueryCalls.IsDataRead(inner) || IsServiceCall(inner)));
        }

        // `store.PageAsync(…)`: a value-returning call on an application service the component was constructed with.
        private bool IsServiceCall(IInvocationOperation call)
        {
            if (call.Instance is null)
            {
                return false;
            }

            var service = QueryCalls.Unwrap(call.Instance) switch
            {
                IParameterReferenceOperation { Parameter: { ContainingSymbol: IMethodSymbol { MethodKind: MethodKind.Constructor } } parameter } => parameter.Type,
                IFieldReferenceOperation { Field: { IsStatic: false } field, Instance: IInstanceReferenceOperation } when InComponent(field) => field.Type,
                _ => null,
            };

            return service is INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Interface } named &&
                   named.DeclaringSyntaxReferences.Length > 0 &&
                   !QueryCalls.IsComponent(named) && !AggregateShape.IsEntity(named) &&
                   named.AllInterfaces.All(static i => !i.Name.StartsWith("IChoice", StringComparison.Ordinal)) &&
                   !call.TargetMethod.ReturnType.Name.StartsWith("IChoice", StringComparison.Ordinal);
        }

        private void Report(IOperation read, ITypeSymbol? type)
        {
            var name = NameFor(read);
            var properties = ImmutableDictionary<string, string?>.Empty.Add(NameProperty, name);
            if (type is not null && Fixable(read))
            {
                properties = properties.Add(TypeProperty, type.ToMinimalDisplayString(read.SemanticModel!, read.Syntax.SpanStart));
            }

            context.ReportDiagnostic(Diagnostic.Create(Rask260, read.Syntax.GetLocation(), properties, Text(read), "Render", IsStateRead(read) ? ".On<E>()" : ""));
        }

        // The read moves into a lambda as written only when it reads no local or parameter of where it is.
        private static bool Fixable(IOperation read) => !read.DescendantsAndSelf().Any(o => Captured(o, read.Syntax) is not null);

        private static string Text(IOperation read)
        {
            var text = read.Syntax.ToString();
            return text.Length > 60 ? text.Substring(0, 57) + "…" : text;
        }

        // `Driver.Page(…)` → DriverPage; `store.PageAsync(…)` → Page.
        private string NameFor(IOperation read)
        {
            var call = QueryCalls.Unwrap(read is IAwaitOperation awaited ? awaited.Operation : read) as IInvocationOperation;
            var method = call?.TargetMethod.Name ?? "Read";
            if (method.EndsWith("Async", StringComparison.Ordinal) && method.Length > 5)
            {
                method = method.Substring(0, method.Length - 5);
            }

            var owner = call is { TargetMethod.IsStatic: true } && QueryCalls.OwnerOf(call.TargetMethod) is { } type && AggregateShape.IsEntity(type) ? type.Name : "";
            var name = owner + method;
            var candidate = name;
            var n = 2;
            while (_names.Contains(candidate))
            {
                candidate = name + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
                n++;
            }

            _names.Add(candidate);
            return candidate;
        }

        // `board.StatusOf(id)`: a service's own state, read as it is — nothing is saved when it changes, so its query names the
        // event the service publishes.
        private bool IsStateRead(IOperation read) =>
            read is IInvocationOperation call && !IsWork(call.Type) && IsServiceCall(call);

        // A task not awaited: Render would show the task, so the fix cannot hand it the rows in its place.
        private static bool IsWork(ITypeSymbol? type) => type is INamedTypeSymbol { Name: "Task" or "ValueTask" };
    }
}
