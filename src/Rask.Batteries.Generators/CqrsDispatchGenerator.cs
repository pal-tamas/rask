using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>
/// Emits a reflection-free event table for Rask's events. For every event handler (<c>IEventHandler</c>,
/// <c>IDurableHandler</c>, and a component that hears an event) it registers a closed-generic invoker and the
/// handler's DI descriptor into <c>EventRegistry</c> from a per-assembly <c>[ModuleInitializer]</c>. No runtime
/// reflection or assembly scanning — the trimmer keeps handler constructors alive via <c>[DynamicDependency]</c>.
/// </summary>
/// <remarks>
/// RASK028 and RASK029 are declared here and reported for job handlers by <see cref="JobRegistryGenerator" />; this
/// generator reports RASK029 for an event handler it cannot register.
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class CqrsDispatchGenerator : IIncrementalGenerator
{
    private const string Namespace = "Rask";

    /// <summary>RASK028: Ambiguous job handler.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed record SendReceipt(int Order) : IJob;
    ///
    /// public sealed class MailReceipt : IJobHandler<SendReceipt>   // RASK028
    /// {
    ///     public Task Handle(SendReceipt job) => Task.CompletedTask;
    /// }
    ///
    /// public sealed class PrintReceipt : IJobHandler<SendReceipt>   // RASK028
    /// {
    ///     public Task Handle(SendReceipt job) => Task.CompletedTask;
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed record SendReceipt(int Order) : IJob;
    ///
    /// public sealed class MailReceipt : IJobHandler<SendReceipt>
    /// {
    ///     public Task Handle(SendReceipt job) => Task.CompletedTask;
    /// }
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask028 = new(
        "RASK028",
        "Ambiguous job handler",
        "Job type '{0}' is handled by more than one handler, and a job must have exactly one — keep one and delete the others, or give each its own job type",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "The job processor maps each job type to exactly one handler, so two handlers for the same job would make "
                     + "it non-deterministic. Reported on each competing handler. "
                     + "Events are exempt: an IEvent may have any number of handlers.",
        helpLinkUri: DiagnosticHelp.Link("RASK028"));

    /// <summary>RASK029: Action cannot be registered.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed record SendReceipt(int Order) : IJob;
    ///
    /// public sealed class MailReceipt : IJobHandler<SendReceipt>   // RASK029
    /// {
    ///     private MailReceipt() { }
    ///
    ///     public Task Handle(SendReceipt job) => Task.CompletedTask;
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed record SendReceipt(int Order) : IJob;
    ///
    /// public sealed class MailReceipt : IJobHandler<SendReceipt>
    /// {
    ///     public Task Handle(SendReceipt job) => Task.CompletedTask;
    /// }
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask029 = new(
        "RASK029",
        "Action cannot be registered",
        "Handler '{0}' {1}; it is skipped, so what it handles never reaches it at runtime — {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        true,
        description: "A Warning rather than an Error because the rest of the assembly still builds — but the handler "
                     + "is left out of the generated table, so a job of its type finds no handler and an event of its type "
                     + "never reaches it. It is worth not ignoring.",
        helpLinkUri: DiagnosticHelp.Link("RASK029"));

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // Match any type declaration with a base list (class OR record class — a record handler is a
        // RecordDeclarationSyntax, not a ClassDeclarationSyntax); the semantic pass filters to
        // non-abstract classes, so interfaces/structs/record structs fall out there.
        var candidates = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is TypeDeclarationSyntax c && c.BaseList is { Types.Count: > 0 } &&
                                    !c.Modifiers.Any(m => m.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.AbstractKeyword)),
                static (ctx, ct) => GetCandidate(ctx, ct))
            .Where(static c => c is not null)
            .Select(static (c, _) => c!);

        context.RegisterSourceOutput(candidates.Collect(), static (spc, all) => Emit(spc, all));
    }

    private static Candidate? GetCandidate(GeneratorSyntaxContext ctx, System.Threading.CancellationToken ct)
    {
        if (ctx.Node is not TypeDeclarationSyntax typeDecl)
        {
            return null;
        }

        if (ctx.SemanticModel.GetDeclaredSymbol(typeDecl, ct) is not INamedTypeSymbol symbol)
        {
            return null;
        }

        var compilation = ctx.SemanticModel.Compilation;

        // Handlers must be concrete classes (record classes included). Interfaces, structs and
        // record structs can't be DI-constructed handlers, and a component never is one (ComponentCandidate).
        if (symbol.IsAbstract || symbol.TypeKind != TypeKind.Class || IsComponent(symbol))
        {
            return ComponentCandidate(symbol, compilation);
        }

        var handlers = new List<HandlerModel>();
        foreach (var iface in symbol.AllInterfaces.Where(static iface =>
                     iface.ContainingNamespace?.ToDisplayString() is Namespace && iface.IsGenericType))
        {
            if (Handler(symbol, iface, compilation) is { } handler)
            {
                handlers.Add(handler);
            }
        }

        if (handlers.Count == 0)
        {
            return null;
        }

        return new Candidate(
            new EquatableArray<HandlerModel>(handlers),
            LocationInfo.From(symbol),
            NoListeners);
    }

    // A component that implements IEventHandler<T> handles it once per open page that has it mounted, in that page's
    // session — never as a DI service, and never as one of the handlers a publish runs.
    private static Candidate? ComponentCandidate(INamedTypeSymbol symbol, Compilation compilation)
    {
        var listeners = !symbol.IsAbstract && symbol.TypeKind == TypeKind.Class && IsComponent(symbol)
            ? Listeners(symbol, compilation)
            : [];
        return listeners.Count == 0
            ? null
            : new Candidate(NoHandlers, null, new EquatableArray<ListenerModel>(listeners));
    }

    internal static bool IsComponent(INamedTypeSymbol symbol)
    {
        for (var current = symbol.BaseType; current is not null; current = current.BaseType)
        {
            if (current.ToDisplayString() is "Rask.Core.Component")
            {
                return true;
            }
        }

        return false;
    }

    // The events a component handles. One the generated file cannot name — a generic or an inaccessible component —
    // is left out: there is no instance type to register it by.
    private static List<ListenerModel> Listeners(INamedTypeSymbol component, Compilation compilation)
    {
        var listeners = new List<ListenerModel>();
        if (component.IsGenericType)
        {
            return listeners;
        }

        foreach (var iface in component.AllInterfaces.Where(iface =>
                     iface.MetadataName is "IEventHandler`1"
                     && iface.ContainingNamespace?.ToDisplayString() is Namespace
                     && DescribeRegisterability(component, iface.TypeArguments) is null))
        {
            listeners.Add(new ListenerModel(Fqn(component, compilation), Fqn(iface.TypeArguments[0], compilation)));
        }

        return listeners;
    }

    private static HandlerModel? Handler(INamedTypeSymbol symbol, INamedTypeSymbol iface, Compilation compilation)
    {
        var kind = iface.MetadataName switch
        {
            "IEventHandler`1" => (HandlerKind?)HandlerKind.Event,
            "IDurableHandler`1" => HandlerKind.Durable,
            _ => null,
        };

        if (kind is null)
        {
            return null;
        }

        var args = iface.TypeArguments;
        var registerability = DescribeRegisterability(symbol, args);
        return new HandlerModel(
            kind.Value,
            Fqn(symbol, compilation),
            Fqn(args[0], compilation),
            // A durable handler is resolved by its own type: the outbox runs ONE handler per row, not the set.
            kind == HandlerKind.Durable ? Fqn(symbol, compilation) : Fqn(iface, compilation),
            registerability?.Problem,
            registerability?.Remedy);
    }

    /// <summary>Whether <paramref name="type" /> is a <c>Rask.Jobs.IJob</c>.</summary>
    internal static bool IsJob(ITypeSymbol type) =>
        type.AllInterfaces.Any(static i => i is { Name: "IJob", Arity: 0 } &&
                                           string.Equals(i.ContainingNamespace?.ToDisplayString(), "Rask.Jobs", StringComparison.Ordinal));

    private static readonly EquatableArray<HandlerModel> NoHandlers = new(Array.Empty<HandlerModel>());


    private static readonly EquatableArray<ListenerModel> NoListeners = new(Array.Empty<ListenerModel>());

    // Returns the reason a handler cannot be registered, or null when it is fine. Open generic
    // handlers can't be closed at registration time; a handler with no public constructor can't be
    // built by the DI container; and a handler the generated file can't *name* — file-local, or
    // private/protected at any level of its containing chain — would emit code that doesn't compile
    // (CS0234 / CS0122) instead of being skipped.
    //
    // The handled types are checked too because they are emitted alongside the handler, as
    // typeof(...) operands and generic arguments. That check is defensive rather than a known break:
    // C# already rejects a handler that exposes a less-accessible type through its public
    // Handle (CS0051), so in practice an unnameable type comes with an unnameable handler.
    //
    // Each reason comes back with what to do about it. RASK029 is a *Warning* announcing a guaranteed
    // production failure — the handler is skipped, so what it handles never reaches it — and a warning you
    // can miss, telling you a crash is coming and not how to avoid it, is the worst shape a diagnostic
    // has (#608).
    internal static (string Problem, string Remedy)? DescribeRegisterability(
        INamedTypeSymbol symbol,
        ImmutableArray<ITypeSymbol> typeArguments)
    {
        if (symbol.IsGenericType)
        {
            return ("is an open generic type",
                "close its type parameters, or register the handler by hand");
        }

        if (!symbol.InstanceConstructors.Any(c => c.DeclaredAccessibility == Accessibility.Public))
        {
            return ("has no public constructor",
                "give it a public constructor — the DI container has to be able to build it");
        }

        if (SymbolRegistration.DescribeUnnameableWithRemedy(symbol) is { } handlerProblem)
        {
            return handlerProblem;
        }

        foreach (var argument in typeArguments)
        {
            if (SymbolRegistration.DescribeUnnameableWithRemedy(argument) is { } argumentProblem)
            {
                return ($"handles '{argument.ToDisplayString()}', which {argumentProblem.Problem}",
                    $"for '{argument.ToDisplayString()}', {argumentProblem.Remedy}");
            }
        }

        return null;
    }

    private static void Emit(SourceProductionContext spc, IEnumerable<Candidate> candidates)
    {
        // Dedup by (handler type, service interface): a handler split across partial declarations that
        // each carry a base list is visited once per partial and would otherwise emit duplicate
        // registrations. A genuine second handler has a different type FQN.
        var models = new List<(HandlerModel Model, LocationInfo? Location)>();
        var seen = new HashSet<(string, string)>();
        var listeners = new SortedSet<(string ComponentFqn, string EventFqn)>();
        foreach (var candidate in candidates)
        {
            foreach (var listener in candidate.PageListeners)
            {
                listeners.Add((listener.ComponentFqn, listener.EventFqn));
            }

            models.AddRange(candidate.Handlers
                .Where(handler => seen.Add((handler.HandlerTypeFqn, handler.ServiceInterfaceFqn)))
                .Select(handler => (handler, candidate.Location)));
        }

        if (models.Count == 0 && listeners.Count == 0)
        {
            return;
        }

        var registerable = Registerable(spc, models);

        spc.AddSource("__RaskCqrsRegistry.g.cs", SourceText.From(
            Build(
                EventTypes(registerable),
                DurableHandlers(registerable),
                HandlerImplementations(registerable),
                ImplementationTypes(registerable),
                listeners.ToList()),
            Encoding.UTF8));
    }

    private static List<string> EventTypes(List<(HandlerModel Model, LocationInfo? Location)> registerable) =>
        registerable
            .Where(e => e.Model.Kind == HandlerKind.Event)
            .Select(e => e.Model.EventTypeFqn)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(t => t, StringComparer.Ordinal)
            .ToList();

    // One (event, handler) pair per durable handler: the outbox stores and runs each on its own.
    private static List<(string EventFqn, string HandlerFqn)> DurableHandlers(
        List<(HandlerModel Model, LocationInfo? Location)> registerable) =>
        registerable
            .Where(e => e.Model.Kind == HandlerKind.Durable)
            .Select(e => (EventFqn: e.Model.EventTypeFqn, HandlerFqn: e.Model.HandlerTypeFqn))
            .Distinct()
            .OrderBy(t => t.EventFqn, StringComparer.Ordinal)
            .ThenBy(t => t.HandlerFqn, StringComparer.Ordinal)
            .ToList();

    private static List<(string ServiceInterfaceFqn, string HandlerTypeFqn, bool IsEvent)> HandlerImplementations(
        List<(HandlerModel Model, LocationInfo? Location)> registerable) =>
        registerable
            .Select(e => (e.Model.ServiceInterfaceFqn, e.Model.HandlerTypeFqn, IsEvent: e.Model.Kind == HandlerKind.Event))
            .Distinct()
            .OrderBy(t => t.ServiceInterfaceFqn, StringComparer.Ordinal)
            .ThenBy(t => t.HandlerTypeFqn, StringComparer.Ordinal)
            .ToList();

    private static List<string> ImplementationTypes(
        List<(HandlerModel Model, LocationInfo? Location)> registerable) =>
        registerable
            .Select(e => e.Model.HandlerTypeFqn)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(t => t, StringComparer.Ordinal)
            .ToList();

    // RASK029: skip unregisterable handlers with a warning.
    private static List<(HandlerModel Model, LocationInfo? Location)> Registerable(
        SourceProductionContext spc, List<(HandlerModel Model, LocationInfo? Location)> models)
    {
        var registerable = new List<(HandlerModel Model, LocationInfo? Location)>();
        foreach (var entry in models)
        {
            if (entry.Model.RegisterabilityProblem is { } problem)
            {
                spc.ReportDiagnostic(Diagnostic.Create(
                    Rask029,
                    entry.Location?.ToLocation(),
                    entry.Model.HandlerTypeFqn,
                    problem,
                    entry.Model.RegisterabilityRemedy));
                continue;
            }

            registerable.Add(entry);
        }

        return registerable;
    }

    private static string Build(
        List<string> eventTypes,
        List<(string EventFqn, string HandlerFqn)> durables,
        List<(string ServiceInterfaceFqn, string HandlerTypeFqn, bool IsEvent)> handlerImpls,
        List<string> distinctImplTypes,
        List<(string ComponentFqn, string EventFqn)> listeners)
    {
        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated />");
        sb.AppendLine("#nullable enable");
        sb.AppendLine("#pragma warning disable CS0618");
        sb.AppendLine();
        sb.AppendLine("internal static class __RaskCqrsRegistry");
        sb.AppendLine("{");

        // Keep handler constructors under the trimmer (resolved via DI GetRequiredService/GetServices).
        foreach (var impl in distinctImplTypes)
        {
            sb.Append("    [global::System.Diagnostics.CodeAnalysis.DynamicDependency(")
                .Append("global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors")
                .Append(", typeof(").Append(impl).AppendLine("))]");
        }

        AppendInit(sb, handlerImpls);
        AppendRefreshAll(sb, eventTypes, durables, listeners);

        sb.AppendLine("}");
        return sb.ToString();
    }

    // Init() runs once, at module load. RefreshAll() is the re-invocable half the hot-reload
    // coordinator calls after a metadata update (see RaskHotReload.RefreshTargetTypeNames) —
    // so it must hold ONLY idempotent work. The event tables qualify: ReplaceEvents /
    // ReplaceDurableHandlers install this assembly's whole contribution, so re-running them swaps in
    // the invokers built from the new IL and drops handlers that no longer exist. The DI
    // registrations below deliberately do NOT belong there: RegisterServices
    // enqueues onto a queue that is never drained, so refreshing it on every save would grow
    // that queue without bound for the life of the watch session.
    private static void AppendInit(
        StringBuilder sb,
        List<(string ServiceInterfaceFqn, string HandlerTypeFqn, bool IsEvent)> handlerImpls)
    {
        sb.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        sb.AppendLine("    internal static void Init()");
        sb.AppendLine("    {");
        sb.AppendLine("        RefreshAll();");
        sb.AppendLine();

        foreach (var impl in handlerImpls)
        {
            var method = impl.IsEvent ? "TryAddEnumerable" : "TryAdd";
            sb.Append("        global::Rask.EventRegistry.RegisterServices(static (services, lifetime) => ")
                .Append("global::Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.")
                .Append(method).AppendLine("(services,")
                .Append("            new global::Microsoft.Extensions.DependencyInjection.ServiceDescriptor(typeof(")
                .Append(impl.ServiceInterfaceFqn).Append("), typeof(").Append(impl.HandlerTypeFqn)
                .AppendLine("), lifetime)));");
        }

        sb.AppendLine("    }");
        sb.AppendLine();
    }

    private static void AppendRefreshAll(
        StringBuilder sb, List<string> eventTypes, List<(string EventFqn, string HandlerFqn)> durables, List<(string ComponentFqn, string EventFqn)> listeners)
    {
        sb.AppendLine("    internal static void RefreshAll()");
        sb.AppendLine("    {");

        AppendListeners(sb, listeners);

        sb.AppendLine(
            "        global::Rask.EventRegistry.ReplaceEvents(typeof(__RaskCqrsRegistry), " +
            "new (global::System.Type, global::Rask.EventRegistry.EventInvoker)[]");
        sb.AppendLine("        {");
        for (var i = 0; i < eventTypes.Count; i++)
        {
            sb.Append("            (typeof(")
                .Append(eventTypes[i]).Append("), ").Append(Dispatch).Append("Publish<").Append(eventTypes[i]).AppendLine(">),");
        }

        sb.AppendLine("        });");

        // Only when there is something to install.
        if (durables.Count > 0)
        {
            AppendDurableHandlers(sb, durables);
        }

        sb.AppendLine("    }");
        sb.AppendLine();
    }

    // The components that handle an event: called through the interface, so an explicit Handle is reached too.
    private static void AppendListeners(StringBuilder sb, List<(string ComponentFqn, string EventFqn)> listeners)
    {
        if (listeners.Count == 0)
        {
            return;
        }

        sb.AppendLine("        global::Rask.EventRegistry.ReplaceListeners(typeof(__RaskCqrsRegistry), new (global::System.Type, global::System.Type, global::System.Func<object, global::Rask.IEvent, global::System.Threading.Tasks.Task>)[]");
        sb.AppendLine("        {");
        foreach (var (component, e) in listeners)
        {
            sb.Append("            (typeof(").Append(component).Append("), typeof(").Append(e)
                .Append("), static (component, e) => ((global::Rask.IEventHandler<").Append(e)
                .Append(">)component).Handle((").Append(e).AppendLine(")e)),");
        }

        sb.AppendLine("        });");
        sb.AppendLine();
    }

    // One Replace per table, keyed on this class, rather than a run of upserts: an upsert only ever adds or overwrites,
    // so deleting the last handler of an event would leave its invoker in the table. The invokers are the library's
    // (Rask.GeneratedDispatch), closed over the event's types: the table names a
    // method group, so nothing per handler is written here but the one line that registers it.
    private const string Dispatch = "global::Rask.GeneratedDispatch.";

    private static void AppendDurableHandlers(StringBuilder sb, List<(string EventFqn, string HandlerFqn)> durables)
    {
        sb.AppendLine();
        sb.AppendLine(
            "        global::Rask.EventRegistry.ReplaceDurableHandlers(typeof(__RaskCqrsRegistry), " +
            "new (global::System.Type, global::System.Type, global::Rask.EventRegistry.EventInvoker)[]");
        sb.AppendLine("        {");
        for (var i = 0; i < durables.Count; i++)
        {
            sb.Append("            (typeof(").Append(durables[i].EventFqn)
                .Append("), typeof(").Append(durables[i].HandlerFqn)
                .Append("), ").Append(Dispatch).Append("Durable<").Append(durables[i].EventFqn)
                .Append(", ").Append(durables[i].HandlerFqn).AppendLine(">),");
        }

        sb.AppendLine("        });");
    }

    // FullyQualifiedFormat drops nullable reference annotations; keep the `?` so an emitted service type matches the
    // declared handler exactly, as the job registry's do (JobRegistryGenerator names its types through Fqn too).
    private static readonly SymbolDisplayFormat FqnFormat =
        SymbolDisplayFormat.FullyQualifiedFormat.WithMiscellaneousOptions(
            SymbolDisplayFormat.FullyQualifiedFormat.MiscellaneousOptions
            | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    // Through GeneratedModelShape so a handler answering with a Rask.Data entity's generated model names it
    // in full. This generator cannot see that model — it is generated in the same compilation — so it is an
    // error type here, whose display string is the bare name that does not bind from the generated file.
    internal static string Fqn(ITypeSymbol symbol, Compilation compilation) =>
        GeneratedModelShape.DisplayName(symbol, FqnFormat, compilation);

    private enum HandlerKind
    {
        Event,
        Durable,
    }

    private sealed record HandlerModel(
        HandlerKind Kind,
        string HandlerTypeFqn,
        string EventTypeFqn,
        string ServiceInterfaceFqn,
        string? RegisterabilityProblem,
        string? RegisterabilityRemedy) : IEquatable<HandlerModel>;

    private sealed record Candidate(
        EquatableArray<HandlerModel> Handlers,
        LocationInfo? Location,
        EquatableArray<ListenerModel> PageListeners);

    private sealed record ListenerModel(string ComponentFqn, string EventFqn);

    private sealed record LocationInfo(
        string FilePath, int Start, int Length, int StartLine, int StartChar, int EndLine, int EndChar)
    {
        public Location ToLocation() => Location.Create(
            FilePath,
            new TextSpan(Start, Length),
            new Microsoft.CodeAnalysis.Text.LinePositionSpan(
                new Microsoft.CodeAnalysis.Text.LinePosition(StartLine, StartChar),
                new Microsoft.CodeAnalysis.Text.LinePosition(EndLine, EndChar)));

        public static LocationInfo? From(ISymbol symbol) => From(symbol.Locations.FirstOrDefault(l => l.IsInSource));

        public static LocationInfo? From(Location? loc)
        {
            if (loc?.SourceTree is null)
            {
                return null;
            }

            var span = loc.GetLineSpan();
            return new LocationInfo(
                loc.SourceTree.FilePath,
                loc.SourceSpan.Start,
                loc.SourceSpan.Length,
                span.StartLinePosition.Line,
                span.StartLinePosition.Character,
                span.EndLinePosition.Line,
                span.EndLinePosition.Character);
        }
    }
}
