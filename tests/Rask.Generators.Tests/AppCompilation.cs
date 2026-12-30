using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Batteries.Generators;

namespace Rask.Generators.Tests;

/// <summary>
///     An app compiled in memory as its own build would: the usings it is handed, the packages it references and every generator
///     they bring. What <c>rask new</c> writes and the examples of the documentation are both held to it.
/// </summary>
internal static class AppCompilation
{
    // What a real app is handed without writing it: the SDK's ImplicitUsings, and the usings each
    // package's build/*.props adds. A scaffold's own GlobalUsings.cs carries the rest.
    internal const string SharedUsings = """
        global using System;
        global using System.Collections.Generic;
        global using System.IO;
        global using System.Linq;
        global using System.Net.Http;
        global using System.Threading;
        global using System.Threading.Tasks;
        global using Rask.Core;
        global using Virtualize = Rask.Core.Components.Virtualize;
        global using Rask.Web;
        global using Types = Rask.Web.Types;
        global using EditContext = Rask.Core.Forms.EditContext;
        global using FormData = Rask.Core.Live.FormData;
        global using DataTransfer = Rask.Core.DataTransfer;
        global using EventTarget = Rask.Core.EventTarget;
        global using Touch = Rask.Core.Touch;
        global using Rask.Wire;
        global using Rask;

        """;

    internal const string ServerUsings = SharedUsings + """
        global using System.Net.Http.Json;
        global using Microsoft.AspNetCore.Builder;
        global using Microsoft.AspNetCore.Hosting;
        global using Microsoft.AspNetCore.Http;
        global using Microsoft.AspNetCore.Routing;
        global using Microsoft.Extensions.Configuration;
        global using Microsoft.Extensions.DependencyInjection;
        global using Microsoft.Extensions.Hosting;
        global using Microsoft.Extensions.Logging;
        global using Rask.Auth;
        global using Rask.Data;
        global using Rask.Values;
        global using Range = Rask.Values.Range;
        global using Rask.Logging;
        global using Rask.Mailing;
        global using Rask.Caching;
        global using Rask.Outbox;
        global using Rask.Jobs;
        global using Rask.Storage;
        global using Rask.Server;
        """;

    internal static List<Diagnostic> Errors(IEnumerable<(string Path, string Text)> files, string usings, OutputKind output, params MetadataReference[] more)
    {
        var (compilation, said) = Build(files, usings, output, more);

        return [.. compilation.GetDiagnostics().Concat(said).Where(d => d.Severity == DiagnosticSeverity.Error)];
    }

    /// <summary>Everything the build of an app says: the compiler, the generators and the analyzers, whatever its severity.</summary>
    internal static async Task<List<Diagnostic>> Reports(IEnumerable<(string Path, string Text)> files, string usings, OutputKind output)
    {
        var (compilation, said) = Build(files, usings, output);
        var analyzers = InAnApp<DiagnosticAnalyzer>(typeof(DiagnosticAnalyzerAttribute)).ToImmutableArray();
        var reports = await compilation
            .WithAnalyzers(analyzers, new CompilationWithAnalyzersOptions(new AnalyzerOptions([], new AppOptions()), onAnalyzerException: null, concurrentAnalysis: true, logAnalyzerExecutionTime: false))
            .GetAllDiagnosticsAsync();

        return [.. reports.Concat(said)];
    }

    private static (Compilation Compilation, ImmutableArray<Diagnostic> Said) Build(IEnumerable<(string Path, string Text)> files, string usings, OutputKind output, params MetadataReference[] more)
    {
        // An app's own build lets Rask answer the calls it intercepts (src/Rask.Core/build/Rask.Core.targets).
        var parse = new CSharpParseOptions(LanguageVersion.Latest)
            .WithFeatures([new KeyValuePair<string, string>("InterceptorsNamespaces", "Rask.Generated.Authorization;Rask.Generated.Uninterruptible;Rask.Generated.OffThread")]);
        var trees = files.Select(f => CSharpSyntaxTree.ParseText(f.Text, parse, f.Path))
            .Append(CSharpSyntaxTree.ParseText(usings, parse, "ImplicitUsings.g.cs"))
            .ToArray();

        var compilation = CSharpCompilation.Create(
            "Shop",
            trees,
            GeneratorDriverFixture.BuildReferences().Concat(more),
            new CSharpCompilationOptions(output, nullableContextOptions: NullableContextOptions.Enable));

        CSharpGeneratorDriver.Create([.. Generators()])
            .WithUpdatedParseOptions(parse)
            .WithUpdatedAnalyzerConfigOptions(new AppOptions())
            .RunGeneratorsAndUpdateCompilation(compilation, out var generated, out var said);

        return (generated, said);
    }

    private static IEnumerable<ISourceGenerator> Generators() =>
        InAnApp<IIncrementalGenerator>(typeof(GeneratorAttribute)).Select(static generator => generator.AsSourceGenerator());

    // Every generator or analyzer of the two assemblies an app gets as analyzers.
    private static IEnumerable<T> InAnApp<T>(Type attribute) =>
        new[] { typeof(ComponentFactoryGenerator).Assembly, typeof(ModelRegistryGenerator).Assembly }
            .SelectMany(static assembly => assembly.GetTypes())
            .Where(type => !type.IsAbstract && type.IsDefined(attribute, inherit: false) && type.IsAssignableTo(typeof(T)))
            .Select(static type => (T)Activator.CreateInstance(type)!);

    private sealed class AppOptions : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Properties();

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => GlobalOptions;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => GlobalOptions;

        private sealed class Properties : AnalyzerConfigOptions
        {
            public override bool TryGetValue(string key, [NotNullWhen(true)] out string? value)
            {
                value = key == "build_property.RootNamespace" ? "Shop" : null;
                return value is not null;
            }
        }
    }
}
