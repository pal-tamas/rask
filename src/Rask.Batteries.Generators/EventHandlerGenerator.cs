using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>
///     Registers every <c>On(E e, …)</c> — the one way to hear an event. A <c>static Task On(E e, …services)</c> on an
///     aggregate or a static class is a durable handler (the outbox stores a row for it in the transaction that raised
///     <c>E</c> and runs it from there, retried), <c>[Immediate]</c> runs it in memory after the commit, <c>[Job(…)]</c>
///     as a job; the parameters after the event are services, resolved per call. An instance <c>On(E e)</c> on a
///     component is heard by every open page that has it mounted, in that page's session.
/// </summary>
/// <remarks>
///     <para>
///         A durable one is stored as <c>{Type}:{Event}</c> (full names), so its rows stay its own across a rebuild.
///     </para>
///     <para>
///         The registration is a module initializer in a <c>file</c> class beside the type, reaching a private <c>On</c>
///         through an <c>[UnsafeAccessor]</c>, so nothing needs <c>partial</c>. RASK179 refuses an <c>On</c> of the wrong
///         shape; RASK191 a type the registration cannot reach.
///     </para>
/// </remarks>
[Generator]
public sealed class EventHandlerGenerator : IIncrementalGenerator
{
    internal const string MethodName = "On";

    /// <summary>RASK179: An On is not an event handler.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed record PriceChanged(Guid Product) : IEvent;
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public Task On(PriceChanged e) => Task.CompletedTask;   // RASK179
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed record PriceChanged(Guid Product) : IEvent;
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public static Task On(PriceChanged e) => Task.CompletedTask;
    /// }
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask179 = new(
        "RASK179",
        "An On is not an event handler",
        "'{0}.On' {1} — an event handler is 'static Task On(E e, …services)' with E an IEvent, or on a component 'void On(E e)'",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "A method named On on an aggregate is a handler of the event it takes: a static method (no aggregate "
                     + "is loaded when it runs — it loads what it changes) returning Task, whose first parameter's type "
                     + "implements Rask.IEvent; any parameters after it are services, resolved per call, and a "
                     + "CancellationToken. On a static class the same shape is a handler of side effects; on a component an "
                     + "instance On(E e) returning void or Task.",
        helpLinkUri: DiagnosticHelp.Link("RASK179"));

    /// <summary>RASK191: An event handler cannot be registered.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed record PriceChanged(int Product) : IEvent;
    ///
    /// public sealed class Catalog
    /// {
    ///     public sealed class Product : Aggregate<int>   // RASK191
    ///     {
    ///         static Task On(PriceChanged e) => Task.CompletedTask;
    ///     }
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed record PriceChanged(int Product) : IEvent;
    ///
    /// public sealed class Product : Aggregate<int>
    /// {
    ///     static Task On(PriceChanged e) => Task.CompletedTask;
    /// }
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask188 = new(
        "RASK191",
        "An event handler cannot be registered",
        "'{0}' handles '{1}' in On, but {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "Rask registers an On(E) from a file class beside its type, reaching the method through an "
                     + "[UnsafeAccessor], so it can stay private. That needs a non-generic type declared directly in a "
                     + "namespace.",
        helpLinkUri: DiagnosticHelp.Link("RASK191"));

    private static readonly string[] LifecycleSuffixes = ["Created", "Updated", "Deleted"];

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var handlers = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is MethodDeclarationSyntax { Identifier.ValueText: MethodName },
                static (ctx, token) => Describe(ctx, token))
            .Where(static handler => handler is not null)
            .Select(static (handler, _) => handler!);

        context.RegisterSourceOutput(handlers.Collect(), static (spc, all) => Emit(spc, all));
    }

    /// <summary>What declares an <c>On</c>: an aggregate, a static class, or a component.</summary>
    internal enum Declarer
    {
        Aggregate,
        StaticClass,
        Component,
    }

    /// <summary>The kind of type <paramref name="type" /> is, as a declarer of handlers, or null when an <c>On</c> on it is nothing.</summary>
    internal static Declarer? DeclarerOf(INamedTypeSymbol type)
    {
        if (type.TypeKind != TypeKind.Class)
        {
            return null;
        }

        if (AggregateShape.IsAggregate(type))
        {
            return Declarer.Aggregate;
        }

        if (type.IsStatic)
        {
            return Declarer.StaticClass;
        }

        return CqrsDispatchGenerator.IsComponent(type) ? Declarer.Component : null;
    }

    private static Handler? Describe(GeneratorSyntaxContext ctx, CancellationToken token)
    {
        if (ctx.SemanticModel.GetDeclaredSymbol((MethodDeclarationSyntax)ctx.Node, token) is not IMethodSymbol method ||
            method.ContainingType is not { } type ||
            DeclarerOf(type) is not { } declarer)
        {
            return null;
        }

        var compilation = ctx.SemanticModel.Compilation;
        var eventType = method.Parameters.Length >= 1 ? EventName(method.Parameters[0].Type, compilation) : null;

        // Meant as a handler only when it takes an event — or, on an aggregate, answers a Task: an On(…) that builds the
        // aggregate is a factory, and an On of anything else on a component or a static class is none of ours.
        if (eventType is null && (declarer != Declarer.Aggregate || !ReturnsTask(method)))
        {
            return null;
        }

        return new Handler(
            declarer,
            type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            type.Name,
            type.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() : "",
            AccessorTypeName(type, compilation),
            eventType ?? "",
            new EquatableArray<string>(ServicesOf(method, compilation)),
            method.ReturnsVoid,
            Has(method, "ImmediateAttribute"),
            JobOf(method),
            ShapeProblem(method, declarer, eventType),
            AggregatePart.Problem(type),
            SymbolLocation.From(method));
    }

    // "Ns.Mail, App": what [UnsafeAccessorType] names a static class by, which no parameter of its own can be.
    private static string AccessorTypeName(INamedTypeSymbol type, Compilation compilation)
    {
        var name = type.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() + "." + type.MetadataName : type.MetadataName;
        return name + ", " + compilation.AssemblyName;
    }

    // The event's full name — or the name of a lifecycle event this very compilation generates beside an aggregate, which
    // no generator sees: XCreated, XUpdated, XDeleted of an aggregate X of the compilation.
    private static string? EventName(ITypeSymbol type, Compilation compilation)
    {
        if (IsEvent(type))
        {
            return type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        }

        if (type is not IErrorTypeSymbol { Name: var name })
        {
            return null;
        }

        foreach (var suffix in LifecycleSuffixes.Where(s => name.Length > s.Length && name.EndsWith(s, System.StringComparison.Ordinal)))
        {
            var aggregates = compilation.GetSymbolsWithName(name.Substring(0, name.Length - suffix.Length), SymbolFilter.Type)
                .OfType<INamedTypeSymbol>()
                .Where(static t => t.ContainingType is null && AggregateShape.IsWritableAggregate(t) && !AggregateShape.IsInfrastructure(t))
                .ToList();
            if (aggregates.Count == 1)
            {
                var ns = aggregates[0].ContainingNamespace;
                return "global::" + (ns.IsGlobalNamespace ? "" : ns.ToDisplayString() + ".") + name;
            }
        }

        return null;
    }

    // Every parameter after the event: a service, or the CancellationToken ("ct") or the provider ("sp").
    private static List<string> ServicesOf(IMethodSymbol method, Compilation compilation) =>
        [.. method.Parameters.Skip(1).Select(p => p.Type.ToDisplayString() switch
        {
            "System.Threading.CancellationToken" => "ct",
            "System.IServiceProvider" => "sp",
            _ => GeneratedModelShape.DisplayName(p.Type, SymbolDisplayFormat.FullyQualifiedFormat, compilation),
        })];

    // [Immediate] is Rask's; [Job] is Rask.Jobs'.
    private static bool Has(IMethodSymbol method, string attribute, string ns = "Rask") =>
        method.GetAttributes().Any(a => a.AttributeClass is { } c && string.Equals(c.Name, attribute, System.StringComparison.Ordinal) &&
                                        string.Equals(c.ContainingNamespace.ToDisplayString(), ns, System.StringComparison.Ordinal));

    // What [Job(…)] declared, or null.
    private static JobModel? JobOf(IMethodSymbol method)
    {
        var attribute = method.GetAttributes().FirstOrDefault(a =>
            a.AttributeClass is { Name: "JobAttribute" } c && string.Equals(c.ContainingNamespace.ToDisplayString(), "Rask.Jobs", System.StringComparison.Ordinal));
        if (attribute is null)
        {
            return null;
        }

        string? Named(string name) => attribute.NamedArguments.FirstOrDefault(a => string.Equals(a.Key, name, System.StringComparison.Ordinal)).Value.Value as string;
        bool Flag(string name) => attribute.NamedArguments.FirstOrDefault(a => string.Equals(a.Key, name, System.StringComparison.Ordinal)).Value.Value is true;
        return new JobModel(Named("Lane"), Flag("TenantLane"), Named("LaneOf"), Named("UnlessWaiting"), Flag("Uninterruptible"));
    }

    // Why the method is not a handler of its declarer's shape, or null when it is.
    private static string? ShapeProblem(IMethodSymbol method, Declarer declarer, string? eventType)
    {
        if (method.IsGenericMethod)
        {
            return "is generic";
        }

        if (declarer == Declarer.Component)
        {
            if (method.IsStatic)
            {
                return "is static (a component hears an event on the page that has it mounted: make it an instance method)";
            }

            if (method.Parameters.Length != 1)
            {
                return $"takes {method.Parameters.Length} parameters, not one event (a component has its services already)";
            }

            return method.ReturnsVoid || ReturnsTask(method) ? RefProblem(method) : $"returns '{method.ReturnType.ToDisplayString()}', not void or Task";
        }

        if (!method.IsStatic)
        {
            return "is not static (no aggregate is loaded when it runs: it loads the one it changes)";
        }

        if (!ReturnsTask(method))
        {
            return $"returns '{method.ReturnType.ToDisplayString()}', not Task";
        }

        if (eventType is null)
        {
            return method.Parameters.Length >= 1
                ? $"takes '{method.Parameters[0].Type.ToDisplayString()}', which is not an IEvent"
                : "takes no event";
        }

        if (method.Parameters.Skip(1).FirstOrDefault(static p => p.Type.IsValueType &&
                !string.Equals(p.Type.ToDisplayString(), "System.Threading.CancellationToken", System.StringComparison.Ordinal)) is { } value)
        {
            return $"takes '{value.Type.ToDisplayString()}' after the event, which no service is (what follows the event is resolved per call)";
        }

        if (Has(method, "ImmediateAttribute") && Has(method, "JobAttribute", "Rask.Jobs"))
        {
            return "is both [Immediate] and [Job] (a job is enqueued through the outbox; [Immediate] runs in memory)";
        }

        return RefProblem(method);
    }

    private static string? RefProblem(IMethodSymbol method) =>
        method.Parameters.Any(static p => p.RefKind != RefKind.None) ? "takes a parameter by reference" : null;

    /// <summary>Whether <paramref name="method" /> is an event handler of exactly the shape RASK179 asks for.</summary>
    internal static bool IsHandler(IMethodSymbol method) =>
        string.Equals(method.Name, MethodName, System.StringComparison.Ordinal) &&
        method.ContainingType is { } type &&
        DeclarerOf(type) is { } declarer &&
        method.Parameters.Length >= 1 &&
        IsEvent(method.Parameters[0].Type) &&
        ShapeProblem(method, declarer, method.Parameters[0].Type.ToDisplayString()) is null;

    private static bool ReturnsTask(IMethodSymbol method) =>
        method.ReturnType is INamedTypeSymbol { Name: "Task", Arity: 0 } returned &&
        string.Equals(returned.ContainingNamespace.ToDisplayString(), "System.Threading.Tasks", System.StringComparison.Ordinal);

    internal static bool IsEvent(ITypeSymbol type) =>
        type.AllInterfaces.Any(static i => i is { Name: "IEvent", Arity: 0 } && string.Equals(i.ContainingNamespace.ToDisplayString(), "Rask", System.StringComparison.Ordinal));

    private static void Emit(SourceProductionContext context, ImmutableArray<Handler> all)
    {
        foreach (var declaring in all.Distinct().GroupBy(static h => h.TypeFqn, System.StringComparer.Ordinal).OrderBy(static g => g.Key, System.StringComparer.Ordinal))
        {
            var valid = new List<Handler>();
            foreach (var handler in declaring)
            {
                if (handler.Shape is { } shape)
                {
                    context.ReportDiagnostic(Diagnostic.Create(Rask179, handler.Location?.ToLocation(), handler.TypeName, shape));
                }
                else if (handler.Unregistrable is { } registration)
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        Rask188, handler.Location?.ToLocation(), handler.TypeName, handler.EventFqn.Replace("global::", ""), registration));
                }
                else
                {
                    valid.Add(handler);
                }
            }

            if (valid.Count > 0)
            {
                context.AddSource(
                    declaring.Key.Replace("global::", "") + ".On.g.cs",
                    SourceText.From(Render(valid.OrderBy(static h => h.EventFqn, System.StringComparer.Ordinal).ToList()), Encoding.UTF8));
            }
        }
    }

    private static string Render(List<Handler> handlers)
    {
        var first = handlers[0];
        var s = new StringBuilder();
        s.AppendLine("// <auto-generated/>");
        s.AppendLine("#nullable enable");
        s.AppendLine();

        if (first.Namespace.Length > 0)
        {
            s.Append("namespace ").Append(first.Namespace).AppendLine(";");
            s.AppendLine();
        }

        s.Append("file static class __").Append(first.TypeName).AppendLine("OnRegistration");
        s.AppendLine("{");
        s.AppendLine("    /// <summary>Registers the type's <c>On</c> handlers.</summary>");
        s.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        s.AppendLine("    internal static void Register()");
        s.AppendLine("    {");

        var indexed = handlers.Select(static (h, i) => (Handler: h, Index: i)).ToList();
        if (first.Kind == Declarer.Component)
        {
            Listeners(s, first, indexed);
        }
        else
        {
            Table(s, first, "ReplaceDurableHandlers", indexed.Where(static h => !h.Handler.Immediate).ToList());
            Table(s, first, "ReplaceImmediateHandlers", indexed.Where(static h => h.Handler.Immediate).ToList());
            foreach (var (handler, _) in indexed.Where(static h => h.Handler.Work is not null))
            {
                Job(s, handler);
            }
        }

        s.AppendLine("    }");
        foreach (var (handler, index) in indexed)
        {
            Accessor(s, handler, index);
        }

        s.AppendLine("}");
        return s.ToString();
    }

    private static void Table(StringBuilder s, Handler first, string install, List<(Handler Handler, int Index)> handlers)
    {
        if (handlers.Count == 0)
        {
            return;
        }

        s.Append("        global::Rask.EventRegistry.").Append(install).Append("(typeof(").Append(first.TypeFqn).AppendLine("),");
        s.AppendLine("            new (global::System.Type, global::System.Type, global::Rask.EventRegistry.EventInvoker)[]");
        s.AppendLine("            {");
        foreach (var (handler, index) in handlers)
        {
            s.Append("                (typeof(").Append(handler.EventFqn).Append("), typeof(").Append(handler.TypeFqn).AppendLine("),");
            s.Append("                    static (provider, e, ct) => global::Rask.AggregateEvents.Handle(provider, typeof(")
                .Append(handler.TypeFqn).Append("), (").Append(handler.EventFqn).Append(")e, ev => __On").Append(index)
                .Append("(null, ev").Append(Arguments(handler)).AppendLine("), ct)),");
        }

        s.AppendLine("            });");
    }

    private static string Arguments(Handler handler) =>
        string.Concat(handler.Services.Select(static service => service switch
        {
            "ct" => ", ct",
            "sp" => ", provider",
            _ => ", global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<" + service + ">(provider)",
        }));

    private static void Job(StringBuilder s, Handler handler)
    {
        var job = handler.Work!;
        string Member(string member) => "static e => global::System.Convert.ToString(((" + handler.EventFqn + ")e)." + member
                                        + ", global::System.Globalization.CultureInfo.InvariantCulture) ?? \"\"";
        var lane = LaneExpression(job, Member);
        var key = job.UnlessWaiting is { } unless ? Member(unless) : "null";
        s.Append("        global::Rask.Jobs.JobRegistry.DeclareJob(typeof(").Append(handler.TypeFqn).Append("), typeof(").Append(handler.EventFqn)
            .Append("), new global::Rask.Jobs.JobRoute(").Append(lane).Append(", ").Append(job.TenantLane ? "true" : "false").Append(", ")
            .Append(key).Append(", ").Append(job.Uninterruptible ? "true" : "false").AppendLine("));");
    }

    // The lane: an event's member, a lane named, the tenant's one lane, or none.
    private static string LaneExpression(JobModel job, System.Func<string, string> member)
    {
        if (job.LaneOf is { } laneOf)
        {
            return member(laneOf);
        }

        if (job.Lane is { } lane)
        {
            return "static _ => " + CodeText.Literal(lane);
        }

        return job.TenantLane ? "static _ => \"\"" : "null";
    }

    private static void Listeners(StringBuilder s, Handler first, List<(Handler Handler, int Index)> handlers)
    {
        s.Append("        global::Rask.EventRegistry.ReplaceListeners(typeof(").Append(first.TypeFqn).AppendLine("),");
        s.AppendLine("            new (global::System.Type, global::System.Type, global::System.Func<object, global::Rask.IEvent, global::System.Threading.Tasks.Task>)[]");
        s.AppendLine("            {");
        foreach (var (handler, index) in handlers)
        {
            s.Append("                (typeof(").Append(handler.TypeFqn).Append("), typeof(").Append(handler.EventFqn).Append("), static (component, e) => ");
            s.AppendLine(handler.ReturnsVoid
                ? "{ __On" + index + "((" + handler.TypeFqn + ")component, (" + handler.EventFqn + ")e); return global::System.Threading.Tasks.Task.CompletedTask; }),"
                : "__On" + index + "((" + handler.TypeFqn + ")component, (" + handler.EventFqn + ")e)),");
        }

        s.AppendLine("            });");
    }

    private static void Accessor(StringBuilder s, Handler handler, int index)
    {
        s.AppendLine();
        var returns = handler.ReturnsVoid ? "void" : "global::System.Threading.Tasks.Task";
        if (handler.Kind == Declarer.Component)
        {
            s.AppendLine("    [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.Method, Name = \"On\")]");
            s.Append("    private static extern ").Append(returns).Append(" __On").Append(index).Append('(').Append(handler.TypeFqn)
                .Append(" component, ").Append(handler.EventFqn).AppendLine(" e);");
            return;
        }

        s.AppendLine("    [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.StaticMethod, Name = \"On\")]");
        s.Append("    private static extern ").Append(returns).Append(" __On").Append(index).Append('(');

        // A static class cannot be a parameter's type: it is named for the accessor instead.
        s.Append(handler.Kind == Declarer.StaticClass
            ? "[global::System.Runtime.CompilerServices.UnsafeAccessorType(" + CodeText.Literal(handler.MetadataName) + ")] object? type"
            : handler.TypeFqn + "? aggregate");
        s.Append(", ").Append(handler.EventFqn).Append(" e");
        var n = 0;
        foreach (var service in handler.Services)
        {
            s.Append(", ").Append(service switch
            {
                "ct" => "global::System.Threading.CancellationToken",
                "sp" => "global::System.IServiceProvider",
                _ => service,
            }).Append(" s").Append(n++);
        }

        s.AppendLine(");");
    }

    private sealed record JobModel(string? Lane, bool TenantLane, string? LaneOf, string? UnlessWaiting, bool Uninterruptible);

    private sealed record Handler(
        Declarer Kind,
        string TypeFqn,
        string TypeName,
        string Namespace,
        string MetadataName,
        string EventFqn,
        EquatableArray<string> Services,
        bool ReturnsVoid,
        bool Immediate,
        JobModel? Work,
        string? Shape,
        string? Unregistrable,
        SymbolLocation? Location);
}
