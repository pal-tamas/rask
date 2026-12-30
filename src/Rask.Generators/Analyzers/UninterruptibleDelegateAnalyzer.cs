using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shutdown;

namespace Rask.Generators.Analyzers;

// RASK215 — where an [Uninterruptible] method is reached by something no interceptor sees.
//
// The hold is an interceptor written around each CALL (UninterruptibleCallGenerator). Two ways in bypass every call
// site the build can see: the method taken as a delegate (`.OnClick(printers.Restart)`, `Func<…> f = Restart`), which is
// invoked later through the delegate; and a call through an interface member or a base method the marked method
// implements or overrides, whose target symbol carries no attribute. Both still compile and run the method — unheld,
// which a shutdown then cuts in the middle. Reflection is the third way, and cannot be seen at all.
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UninterruptibleDelegateAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(UninterruptibleDiagnostics.Rask215);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterOperationAction(AnalyzeReference, OperationKind.MethodReference);
        context.RegisterSymbolAction(AnalyzeMethod, SymbolKind.Method);
    }

    private static void AnalyzeReference(OperationAnalysisContext context)
    {
        var reference = (IMethodReferenceOperation)context.Operation;
        if (!UninterruptibleDiagnostics.Marked(reference.Method.OriginalDefinition) || InNameOf(reference))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            UninterruptibleDiagnostics.Rask215,
            reference.Syntax.GetLocation(),
            UninterruptibleDiagnostics.ShortName(reference.Method),
            "it is taken as a delegate, which no interceptor reaches — call it inside a lambda: () => "
            + reference.Method.Name + "(…)"));
    }

    private static void AnalyzeMethod(SymbolAnalysisContext context)
    {
        var method = (IMethodSymbol)context.Symbol;
        if (!UninterruptibleDiagnostics.Marked(method) || method.Locations.FirstOrDefault() is not { } location)
        {
            return;
        }

        foreach (var reached in Unmarked(method))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                UninterruptibleDiagnostics.Rask215,
                location,
                UninterruptibleDiagnostics.ShortName(method),
                "a call through '" + UninterruptibleDiagnostics.ShortName(reached) + "', which it "
                + (reached.ContainingType.TypeKind == TypeKind.Interface ? "implements" : "overrides")
                + ", is not held — mark that one [Uninterruptible] too"));
        }
    }

    // `nameof(Restart)` names the method and runs nothing.
    private static bool InNameOf(IOperation operation)
    {
        for (var at = operation.Parent; at is not null; at = at.Parent)
        {
            if (at is INameOfOperation)
            {
                return true;
            }
        }

        return false;
    }

    // The members a call may name and still land here: the method it overrides, and the interface members it implements.
    private static IMethodSymbol[] Unmarked(IMethodSymbol method)
    {
        var implemented = method.ContainingType.AllInterfaces
            .SelectMany(i => i.GetMembers().OfType<IMethodSymbol>())
            .Where(member => SymbolEqualityComparer.Default.Equals(method.ContainingType.FindImplementationForInterfaceMember(member), method));
        var overridden = method.OverriddenMethod is { } baseMethod ? new[] { baseMethod } : [];
        return [.. implemented.Concat(overridden).Where(member => !UninterruptibleDiagnostics.Marked(member))];
    }
}
