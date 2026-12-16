using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK349 — Rask.Cqrs is retired: a shape written against it, which nothing runs any more, with the sentence that
///     names what replaces it. One diagnostic id for the whole retirement; each <see cref="IRetiredCqrsShape" /> is one way
///     the old API is written.
/// </summary>
/// <remarks>
///     <para>
///         Syntax first, because the retired types are on their way out: once one is deleted, code that still names it no
///         longer binds, and a shape reports when its name resolves to nothing (an error type) — the build then says what
///         to write instead of only CS0246. While a type still exists, its shape checks the binding itself.
///     </para>
///     <para>
///         The shapes, in the order they are tried — the first that matches a node reports it: a job handled as an
///         <c>ICommandHandler</c>, a query, command or handler base, a <c>.Query(</c> or <c>.Send(</c> on the dispatcher,
///         an <c>IPipelineBehavior</c> base and an <c>AddBehavior</c> call, an <c>IRequestValidator</c> base,
///         <c>[RaskCqrsTransport]</c>, <c>[LocalOnly]</c> and <c>[OffThread]</c> on a type; a name the events took into
///         Rask under a new one (<c>Dispatcher</c>, <c>IDispatcher</c>, <c>AddRaskCqrs</c>, …), the <c>Rask.Cqrs</c>
///         namespace and the browser host's <c>c.Cqrs</c> switch.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CqrsRetiredAnalyzer : DiagnosticAnalyzer
{
    internal const string Id = "RASK349";

    /// <summary>The diagnostic property naming the shape that fired, for the quick-fix to pick its rewrite by.</summary>
    internal const string ShapeProperty = "Shape";

    private static readonly DiagnosticDescriptor Rask349 = new(
        Id,
        "Rask.Cqrs is retired",
        "{0}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Rask.Cqrs is retired: jobs stand alone (IJob, IJobHandler<TJob>), queries, commands, pipeline "
                     + "behaviors, request validators and the transport are gone, and the events are Rask's own (namespace "
                     + "Rask: Events, IEvents, EventRegistry, EventOptions, AddRaskEvents). Code written against a retired "
                     + "shape no longer compiles; the message names what replaces it.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    /// <summary>Every retired shape this analyzer knows. A later step of the retirement adds one here.</summary>
    internal static readonly ImmutableArray<IRetiredCqrsShape> Shapes = ImmutableArray.Create<IRetiredCqrsShape>(
        new JobCommandHandlerShape(),
        new RequestBaseShape(),
        new DispatchCallShape(),
        new PipelineBehaviorShape(),
        new AddBehaviorCallShape(),
        new RequestValidatorShape(),
        new CqrsTransportShape(),
        new LocalOnlyShape(),
        new OffThreadTypeShape(),
        new RenamedEventNameShape(),
        new CqrsNamespaceShape(),
        new CqrsBatteryShape());

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask349);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        foreach (var kinds in Shapes.GroupBy(static s => s.Kind))
        {
            var shapes = kinds.ToImmutableArray();
            context.RegisterSyntaxNodeAction(c => Analyze(c, shapes), kinds.Key);
        }
    }

    private static void Analyze(SyntaxNodeAnalysisContext context, ImmutableArray<IRetiredCqrsShape> shapes)
    {
        foreach (var shape in shapes)
        {
            if (shape.Match(context) is { } found)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    Rask349,
                    found.Location,
                    ImmutableDictionary<string, string?>.Empty.Add(ShapeProperty, shape.Name),
                    found.Message));
                return;
            }
        }
    }
}
