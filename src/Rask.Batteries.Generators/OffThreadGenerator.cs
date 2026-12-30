using System;
using System.Collections.Generic;
using System.Collections.Immutable;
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
///     Sends every call to an <c>[OffThread]</c> method off the page's thread: it intercepts the call where it is written
///     and, where the call can reach a Web Worker, emits the arguments' wire codec and the contract the worker runs it by.
/// </summary>
/// <remarks>
///     <para>
///         The call site stays plain — <c>var rows = await Workbooks.Read(bytes, 1000, cancellationToken);</c>. In a
///         browser the interceptor hands the call to the page's worker; on a server it runs the method on the thread pool.
///     </para>
///     <para>
///         What the worker cannot run is reported where the method is written: a method that is not static or does not
///         return a task, a page service among its parameters, a private method (RASK123); a parameter or a result with
///         no wire encoding (RASK053). A server-only app (<c>RaskOffThreadCodec=false</c>) sends nothing to a worker, so it
///         gets no codec and meets no RASK053.
///     </para>
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class OffThreadGenerator : IIncrementalGenerator
{
    /// <summary>RASK123: [OffThread] method cannot run in a Web Worker.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed class Sheets
    /// {
    ///     [OffThread]
    ///     public Task<int> Count(byte[] file) => Task.FromResult(file.Length);   // RASK123: not static
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed class Sheets
    /// {
    ///     [OffThread]
    ///     public static Task<int> Count(byte[] file) => Task.FromResult(file.Length);
    /// }
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask123 = new(
        "RASK123",
        "[OffThread] method cannot run in a Web Worker",
        "'{0}' is [OffThread], so it runs in a Web Worker beside the page, but {1}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "In a browser app a call to an [OffThread] method crosses to a Web Worker that runs a second .NET "
                     + "runtime with nothing of the page: no DOM, no IJSRuntime, no ElementRef, no Rask.Old service, no "
                     + "signed-in user. So the method is static and returns Task or Task<T>, the generated call can reach it, "
                     + "and it may ask only for what the worker has — an HttpClient on the page's origin, console logging — "
                     + "beside the arguments it is given. Pass the method what it needs, and do the page's part with its result.",
        helpLinkUri: DiagnosticHelp.Link("RASK123"));

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // Codecs only where a call can reach a worker: not in a server-only app (Rask.Server sets RaskOffThreadCodec=false
        // for one), and not without Rask.Core's RemoteContractRegistry, whose contract the worker runs a call by.
        var codecs = context.AnalyzerConfigOptionsProvider
            .Select(static (options, _) =>
                !(options.GlobalOptions.TryGetValue("build_property.RaskOffThreadCodec", out var value)
                  && value.Equals("false", StringComparison.OrdinalIgnoreCase)))
            .Combine(context.CompilationProvider.Select(static (compilation, _) =>
                compilation.GetTypeByMetadataName("Rask.RemoteContractRegistry") is not null))
            .Select(static (pair, _) => pair.Left && pair.Right);

        var declarations = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                "Rask.OffThreadAttribute",
                static (node, _) => node is MethodDeclarationSyntax or LocalFunctionStatementSyntax,
                static (attributed, _) => Declared(attributed))
            .Where(static declaration => declaration is not null)
            .Collect();
        context.RegisterSourceOutput(declarations.Combine(codecs), static (spc, pair) => Report(spc, pair.Left!, pair.Right));

        var calls = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is InvocationExpressionSyntax,
                static (syntax, cancellation) => CallOf(syntax, cancellation))
            .Where(static call => call is not null)
            .Collect();
        var naming = context.CompilationProvider.Select(static (compilation, _) =>
            (Assembly: compilation.AssemblyName ?? "App", Required: OffThreadWire.RequiredSentence(compilation)));
        context.RegisterSourceOutput(
            calls.Combine(codecs).Combine(naming),
            static (spc, input) => Emit(spc, input.Left.Left!, input.Left.Right, input.Right.Assembly, input.Right.Required));
    }

    private static OffThreadDeclaration? Declared(GeneratorAttributeSyntaxContext attributed)
    {
        if (attributed.TargetSymbol is not IMethodSymbol method)
        {
            return null;
        }

        var described = OffThreadShape.Describe(method, attributed.SemanticModel.Compilation);
        if (described.Problem is null && described.WireProblem is null)
        {
            return null;
        }

        var name = attributed.TargetNode switch
        {
            MethodDeclarationSyntax declared => declared.Identifier,
            LocalFunctionStatementSyntax local => local.Identifier,
            _ => attributed.TargetNode.GetFirstToken(),
        };
        var line = name.GetLocation().GetLineSpan();
        return new OffThreadDeclaration(described.Key, described.Problem, described.WireProblem, line.Path, name.Span, line.Span);
    }

    private static void Report(SourceProductionContext spc, ImmutableArray<OffThreadDeclaration> declarations, bool codecs)
    {
        foreach (var declaration in declarations)
        {
            if (declaration.Problem is { } problem)
            {
                spc.ReportDiagnostic(Diagnostic.Create(Rask123, declaration.Location, declaration.Key, problem));
            }
            else if (codecs && declaration.WireProblem is { } wire)
            {
                spc.ReportDiagnostic(Diagnostic.Create(OffThreadWire.Rask053, declaration.Location, declaration.Key, wire));
            }
        }
    }

    private static OffThreadCall? CallOf(GeneratorSyntaxContext context, CancellationToken cancellation)
    {
        var call = (InvocationExpressionSyntax)context.Node;
        if (Reached(context.SemanticModel.GetSymbolInfo(call, cancellation)) is not { } reached)
        {
            return null;
        }

        var method = reached.ReducedFrom ?? reached;
        if (!OffThreadShape.Marked(method))
        {
            return null;
        }

        var compilation = context.SemanticModel.Compilation;
        var described = OffThreadShape.Describe(method, compilation);
        var unsupported = InExpressionTree(call, context.SemanticModel, cancellation)
            ? "it is called inside an expression tree, which no interceptor reaches — call it outside the expression"
            : null;
        string? intercepts = null;
        if (unsupported is null && described.Problem is null)
        {
#pragma warning disable RSEXPERIMENTAL002 // the interceptable-location API is the documented way to name a call to intercept
            intercepts = context.SemanticModel.GetInterceptableLocation(call, cancellation)?.GetInterceptsLocationAttributeSyntax();
#pragma warning restore RSEXPERIMENTAL002
            unsupported = intercepts is null ? "the compiler gives this call no location to intercept — call the method directly" : null;
        }

        // A call that does not bind yet is reported once it does, by the compiler itself; it says nothing of its own here.
        if (intercepts is null && unsupported is not null && context.SemanticModel.GetSymbolInfo(call, cancellation).Symbol is null)
        {
            return null;
        }

        var declared = method.Locations.Any(l => l.SourceTree is { } tree && compilation.ContainsSyntaxTree(tree));
        var line = call.GetLocation().GetLineSpan();
        return new OffThreadCall(described, intercepts, unsupported, declared, line.Path, call.Span, line.Span);
    }

    // The method a call reaches. An argument another generator makes — a value object's Create, a generated model — does
    // not bind here, where no generator sees another's output, and leaves the call with one candidate instead of a symbol:
    // that one is the method the finished build calls.
    private static IMethodSymbol? Reached(SymbolInfo info) =>
        info.Symbol as IMethodSymbol
        ?? (info.CandidateSymbols.Length == 1 ? info.CandidateSymbols[0] as IMethodSymbol : null);

    private static void Emit(
        SourceProductionContext spc, ImmutableArray<OffThreadCall> calls, bool codecs, string assembly, string required)
    {
        var intercepted = new List<OffThreadCall>();
        foreach (var call in calls)
        {
            if (Refusal(call, codecs) is { } refusal)
            {
                spc.ReportDiagnostic(refusal);
            }
            else if (call.Intercepts is not null && Runs(call.Method, codecs))
            {
                intercepted.Add(call);
            }
        }

        var methods = intercepted
            .GroupBy(static call => call.Method.Key, StringComparer.Ordinal)
            .OrderBy(static method => method.Key, StringComparer.Ordinal)
            .Select(static method => (
                Method: method.First().Method,
                Intercepts: (IReadOnlyList<string>)method.Select(static call => call.Intercepts!).ToList()))
            .ToList();
        if (methods.Count == 0)
        {
            return;
        }

        spc.AddSource("__RaskOffThreadCalls.g.cs", SourceText.From(OffThreadEmitter.Emit(methods, codecs, assembly, required), Encoding.UTF8));
    }

    // Whether the method can be sent where the call goes: anything wrong with it keeps the call where it is.
    private static bool Runs(OffThreadMethod method, bool codecs) =>
        method.Problem is null && (!codecs || method.WireProblem is null);

    // What is said at the call itself: why it cannot be intercepted, or — for a method written in another assembly,
    // where this build reports nothing — why the method cannot run in the worker.
    private static Diagnostic? Refusal(OffThreadCall call, bool codecs)
    {
        if (call.Unsupported is { } unsupported)
        {
            return Diagnostic.Create(Rask123, call.Location, call.Method.Key, unsupported);
        }

        if (call.Declared)
        {
            return null;
        }

        if (call.Method.Problem is { } problem)
        {
            return Diagnostic.Create(Rask123, call.Location, call.Method.Key, problem);
        }

        return codecs && call.Method.WireProblem is { } wire
            ? Diagnostic.Create(OffThreadWire.Rask053, call.Location, call.Method.Key, wire)
            : null;
    }

    private static bool InExpressionTree(SyntaxNode call, SemanticModel model, CancellationToken cancellation) =>
        call.Ancestors().OfType<LambdaExpressionSyntax>()
            .Any(lambda => model.GetTypeInfo(lambda, cancellation).ConvertedType is INamedTypeSymbol
            {
                Name: "Expression", ContainingNamespace: { } ns,
            } && string.Equals(ns.ToDisplayString(), "System.Linq.Expressions", StringComparison.Ordinal));
}
