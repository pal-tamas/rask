using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Analyzers;
using Rask.Generators.Shutdown;

namespace Rask.Generators.Tests;

// A call to an [Uninterruptible] method is intercepted where it is written, so a stopping host waits for it — in a
// lambda too; a call no interceptor reaches says so (RASK215).
public class UninterruptibleCallGeneratorTests
{
    private const string Printers = """
        using System;
        using System.Threading.Tasks;
        using Rask.Core;

        namespace App;

        public sealed class PrinterWork
        {
            private int _restarts;

            [Uninterruptible]
            public async Task<string> Reset(string printerId) { await Task.Yield(); _restarts++; return printerId; }

            [Uninterruptible]
            private void Close() => _restarts = 0;

            public Task Peek(string printerId) => Task.FromResult(printerId + _restarts);

            public Func<Task<string>> Clicked(string id) => () => Reset(id);

            public void Closing() => Close();

            public Task Peeking() => Peek("p");
        }
        """;

    [Fact]
    public void A_call_to_an_uninterruptible_method_is_held_and_the_result_compiles()
    {
        var source = Printers;

        var (generated, output) = Run(source);

        Assert.Contains("UninterruptibleCalls.Begin(\"PrinterWork.Reset\")", generated, StringComparison.Ordinal);
        Assert.Contains("return await @this.Reset(@printerId).ConfigureAwait(false);", generated, StringComparison.Ordinal);
        Assert.Contains("UnsafeAccessorKind.Method, Name = \"Close\"", generated, StringComparison.Ordinal);
        Assert.Empty(Errors(output));
    }

    [Fact]
    public void The_call_inside_a_lambda_is_sent_to_the_interceptor()
    {
        var source = Printers;

        var (_, output) = Run(source);

        Assert.NotNull(InterceptorOf(output, "Reset"));
        Assert.NotNull(InterceptorOf(output, "Close"));
    }

    [Fact]
    public void A_method_without_the_mark_is_not_intercepted()
    {
        var source = Printers;

        var (generated, output) = Run(source);

        Assert.DoesNotContain("Peek", generated, StringComparison.Ordinal);
        Assert.Null(InterceptorOf(output, "Peek"));
    }

    [Fact]
    public void A_call_to_a_generic_uninterruptible_method_is_reported_and_left_alone()
    {
        var source = """
            using Rask.Core;

            namespace App;

            public sealed class PrinterWork
            {
                public int Value;

                [Uninterruptible]
                public void Send<T>(T row) => Value++;

                public void Sending() => Send(3);
            }
            """;

        var run = Run(source);

        Assert.DoesNotContain("\"PrinterWork.Send\"", run.Generated, StringComparison.Ordinal);
        Assert.Empty(Errors(run.Output));
        var reported = Assert.Single(run.Reported);
        Assert.Equal("RASK215", reported.Id);
        Assert.Contains("it is generic", reported.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_method_taken_as_a_delegate_is_reported_and_a_lambda_or_nameof_is_not()
    {
        var source = """
            using System;
            using System.Threading.Tasks;
            using Rask.Core;

            namespace App;

            public sealed class PrinterWork
            {
                public int Value;

                [Uninterruptible]
                public Task Reset() { Value++; return Task.CompletedTask; }

                public Func<Task> Handed() => Reset;

                public Func<Task> Wrapped() => () => Reset();

                public string Named() => nameof(Reset);
            }
            """;

        var reported = await AnalyzeAsync(source);

        var only = Assert.Single(reported);
        Assert.Contains("taken as a delegate", only.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_marked_method_reached_through_an_unmarked_interface_member_is_reported()
    {
        var source = """
            using Rask.Core;

            namespace App;

            public interface IPrinters
            {
                void Reset();

                void Close();
            }

            public sealed class Printers : IPrinters
            {
                public int Value;

                [Uninterruptible]
                public void Reset() => Value++;

                public void Close() => Value--;
            }

            public interface IHeldPrinters
            {
                [Uninterruptible]
                void Reset();
            }

            public sealed class HeldPrinters : IHeldPrinters
            {
                public int Value;

                [Uninterruptible]
                public void Reset() => Value++;
            }
            """;

        var reported = await AnalyzeAsync(source);

        var only = Assert.Single(reported);
        Assert.Contains("'IPrinters.Reset'", only.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    // The generated file, and the compilation it joins with interceptors switched on as Rask.Core.targets does.
    private static HeldRun Run(string source)
    {
        var options = new CSharpParseOptions(LanguageVersion.Latest)
            .WithFeatures([new KeyValuePair<string, string>("InterceptorsNamespaces", HeldCallEmitter.Namespace)]);
        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            [CSharpSyntaxTree.ParseText(source, options, "Printers.cs")],
            GeneratorDriverFixture.BuildReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        IIncrementalGenerator[] generators = [new UninterruptibleCallGenerator()];
        var driver = CSharpGeneratorDriver.Create(generators.Select(GeneratorExtensions.AsSourceGenerator), parseOptions: options)
            .RunGeneratorsAndUpdateCompilation(compilation, out var output, out _, TestContext.Current.CancellationToken);

        var generated = output.SyntaxTrees
            .FirstOrDefault(tree => tree.FilePath.EndsWith("__RaskUninterruptibleCalls.g.cs", StringComparison.Ordinal))
            ?.ToString() ?? string.Empty;
        return new HeldRun(generated, output, driver.GetRunResult().Diagnostics);
    }

    private static async Task<ImmutableArray<Diagnostic>> AnalyzeAsync(string source)
    {
        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            GeneratorDriverFixture.BuildReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var all = await compilation
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new UninterruptibleDelegateAnalyzer()))
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        return [.. all.Where(d => d.Id == "RASK215")];
    }

    private static IEnumerable<Diagnostic> Errors(Compilation output) =>
        output.GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity == DiagnosticSeverity.Error);

    // The method the compiler sends the first call `name(…)` in Printers.cs to instead, or null when nothing intercepts it.
    private static string? InterceptorOf(Compilation output, string name)
    {
        var tree = output.SyntaxTrees.First(each => each.FilePath == "Printers.cs");
        var call = tree.GetRoot().DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax>()
            .First(i => i.Expression.ToString() == name);
#pragma warning disable RSEXPERIMENTAL002 // the documented way to ask which interceptor a call binds to
        return output.GetSemanticModel(tree).GetInterceptorMethod(call, TestContext.Current.CancellationToken)?.Name;
#pragma warning restore RSEXPERIMENTAL002
    }

    private sealed record HeldRun(string Generated, Compilation Output, ImmutableArray<Diagnostic> Reported)
    {
        public void Deconstruct(out string generated, out Compilation output)
        {
            generated = Generated;
            output = Output;
        }
    }
}
