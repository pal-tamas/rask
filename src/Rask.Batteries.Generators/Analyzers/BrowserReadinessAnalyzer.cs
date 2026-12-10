using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     The browser-readiness rules: what in a component cannot move to the browser as written (<c>docs/render-modes.md</c>).
///     The project's <c>&lt;RaskRender&gt;</c> sets how loud they are — an Info while it is <c>server</c> (or absent), an
///     Error under <c>wasm</c> and <c>auto</c> — except RASK331, which is an Error on every host.
/// </summary>
/// <remarks>
///     <para>RASK331 — a component is handed a <c>DbContext</c> or an <c>IDbContextFactory&lt;T&gt;</c>.</para>
///     <para>RASK332 — <c>Current.Service&lt;T&gt;()</c> of a server-only service in component code.</para>
///     <para>RASK333 — the service container (<c>IServiceProvider</c>, <c>IServiceScopeFactory</c>) held or passed in component code.</para>
///     <para>RASK334 — a frozen lambda captures a value that cannot travel to the server.</para>
///     <para>RASK335 — a frozen lambda captures a delegate.</para>
///     <para>RASK336 — under <c>auto</c>, a component field the in-place switch cannot carry.</para>
///     <para>RASK337 — outside <c>server</c>, a <c>Form.For(…)</c> or an aggregate's <c>Editor(…)</c>.</para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed partial class BrowserReadinessAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The service RASK332's <c>Current.Service&lt;T&gt;()</c> resolves, as C# names it at the call.</summary>
    public const string ServiceProperty = "Service";

    /// <summary>Set on a RASK336 whose field would be carried as <c>readonly</c>: built only from constructor parameters, assigned nowhere else.</summary>
    public const string ReadonlyProperty = "Readonly";

    internal static readonly DiagnosticDescriptor Rask331 = Descriptor(
        "RASK331",
        "A component is handed a DbContext",
        "'{0}' hands this component a {1} — read through the read face (a Query) or write through an entry or a service's method",
        "A component runs where its page runs, and on a page that moves to the browser a DbContext cannot follow. A Query over the "
        + "read face reads, an entry or a service's method writes, and both run on the server whatever the render mode. An Error on "
        + "every host.",
        DiagnosticSeverity.Error);

    internal static readonly DiagnosticDescriptor Rask332 = Descriptor(
        "RASK332",
        "A component resolves a server-only service",
        "'Current.Service<{0}>()' resolves a server-only service where the component runs — take '{0}' as a constructor parameter",
        "A service a component is handed in its constructor is a stub in the browser, and a call on it runs on the server. "
        + "Current.Service<T>() resolves the service where the call is, and the browser has no server-only service to give.");

    internal static readonly DiagnosticDescriptor Rask333 = Descriptor(
        "RASK333",
        "A component holds the service container",
        "'{0}' {1} the service container in a component — take the services it resolves as constructor parameters",
        "The browser has its own container, which holds none of the server's services, so code that resolves from a container "
        + "it was handed cannot move there. A component names what it needs in its constructor.");

    internal static readonly DiagnosticDescriptor Rask334 = Descriptor(
        "RASK334",
        "A frozen call takes a value that cannot travel",
        "The lambda runs on the server and takes '{0}' ({1}) along, which has no wire shape — pass what it needs: an id, a value, a record",
        "A lambda that reaches the server (a read, an entry, a service's method) runs there, and the values it takes from where it is "
        + "written travel with the call. A value with no wire shape — a server-only type, an interface, a stream — cannot.");

    internal static readonly DiagnosticDescriptor Rask335 = Descriptor(
        "RASK335",
        "A frozen call takes a delegate",
        "The lambda runs on the server and takes '{0}' ({1}) along — a delegate is code, not a value; pass the value it would decide on",
        "A lambda that reaches the server runs there, and the values it takes from where it is written travel with the call. A "
        + "delegate is code the browser holds: hand the server the value instead (a record of the choice, an enum). A local the "
        + "lambda changes is copied back after the call.");

    internal static readonly DiagnosticDescriptor Rask336 = Descriptor(
        "RASK336",
        "A component field cannot move with the page",
        "'{0}' ({1}) cannot be carried into the browser when the page switches in place — hold a value with a wire shape, or read it in a Query",
        "Under auto a live page moves into the browser when it is idle, and its fields go with it. A field with no wire shape — a "
        + "service, a task, a delegate, a dictionary keyed by anything but a string — cannot.");

    internal static readonly DiagnosticDescriptor Rask337 = Descriptor(
        "RASK337",
        "A form runs its aggregate's method where the page runs",
        "'{0}' loads and saves the aggregate where the page runs — write the form over the entry's request: 'Ui.Form.Model(request).OnSubmit(r => X.Entry(r))'",
        "Form.For and an aggregate's Editor run its method on the aggregate they load, which only the server can do. A form over the "
        + "entry's request submits a call, and the call runs on the server.");

    private static readonly DiagnosticDescriptor[] All = [Rask331, Rask332, Rask333, Rask334, Rask335, Rask336, Rask337];

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(All);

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

            var run = new Run(RenderModes.Of(start.Options), new ServerOnlySymbols(start.Compilation), start.Compilation);
            start.RegisterSymbolAction(run.AnalyzeComponent, SymbolKind.NamedType);
            start.RegisterOperationAction(run.AnalyzeCall, OperationKind.Invocation);
            start.RegisterOperationAction(run.AnalyzeLocal, OperationKind.VariableDeclarator);
            start.RegisterOperationAction(run.AnalyzeLambda, OperationKind.AnonymousFunction);
        });
    }

    private static DiagnosticDescriptor Descriptor(
        string id, string title, string message, string description, DiagnosticSeverity severity = DiagnosticSeverity.Info) =>
        new(id, title, message, DiagnosticHelp.Category, severity, isEnabledByDefault: true, description: description,
            helpLinkUri: DiagnosticHelp.Link(id));
}
