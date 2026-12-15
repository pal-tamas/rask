using System.Collections.Immutable;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Rask.Cqrs;

namespace Rask.Batteries.Generators.Tests;

// A call to an [OffThread] method is intercepted where it is written: in a browser it goes to the page's Web Worker in
// the method's generated encoding, anywhere else to the thread pool. What the worker cannot run is a build error rather
// than a worker that fails at runtime — RASK123 for the method's shape, RASK053 for what has no wire encoding.
public sealed class OffThreadGeneratorTests
{
    private const string Workbooks = """
        using System.Threading;
        using System.Threading.Tasks;
        using Rask;
        namespace Demo;

        public static class Workbooks
        {
            [OffThread]
            public static Task<int> Read(byte[] workbook, int times, CancellationToken cancellationToken = default) =>
                Task.FromResult(workbook.Length * times);

            [OffThread]
            public static Task<string> Ping() => Task.FromResult("pong");

            [OffThread]
            public static Task Forget(string name) => Task.CompletedTask;
        }

        public sealed class Page
        {
            public async Task<string> Clicked(byte[] bytes, CancellationToken cancellationToken)
            {
                var rows = await Workbooks.Read(bytes, 1000, cancellationToken);
                await Workbooks.Forget("sheet");
                return rows + await Workbooks.Ping();
            }
        }
        """;

    private static readonly ImmutableArray<MetadataReference> References = BuildReferences();

    [Fact]
    public void A_call_goes_to_the_worker_when_there_is_one_and_to_the_pool_when_there_is_not_and_the_result_compiles()
    {
        var source = Workbooks;

        var run = Run(source);

        Assert.Contains("if (global::Rask.Cqrs.RemoteContractRegistry.HasWorker)", run.Generated, StringComparison.Ordinal);
        Assert.Contains(
            "return global::Rask.Cqrs.RemoteContractRegistry.SendToWorker<int>(__RaskOffThreadCalls.C2, new __RaskOffThreadCalls.A2(@workbook, @times), @cancellationToken);",
            run.Generated,
            StringComparison.Ordinal);
        Assert.Contains(
            "return global::Rask.OffThreadPool.Run<int>(__token => global::Demo.Workbooks.Read(@workbook, @times, __token), @cancellationToken);",
            run.Generated,
            StringComparison.Ordinal);
        Assert.Empty(run.Errors);
    }

    [Fact]
    public void A_method_with_no_token_is_sent_with_the_work_in_progresss_cancellation()
    {
        var source = Workbooks;

        var run = Run(source);

        Assert.Contains("return global::Rask.Cqrs.RemoteContractRegistry.SendToWorker<string>(__RaskOffThreadCalls.C1, new __RaskOffThreadCalls.A1(), default);", run.Generated, StringComparison.Ordinal);
        Assert.Contains("global::Rask.OffThreadPool.Run<string>(__token => global::Demo.Workbooks.Ping(), default);", run.Generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_method_that_hands_back_a_plain_task_is_sent_as_a_call_with_no_result()
    {
        var source = Workbooks;

        var run = Run(source);

        Assert.Contains("return global::Rask.Cqrs.RemoteContractRegistry.SendToWorker(__RaskOffThreadCalls.C0, new __RaskOffThreadCalls.A0(@name), default);", run.Generated, StringComparison.Ordinal);
        Assert.Contains("ResultType = typeof(void),", run.Generated, StringComparison.Ordinal);
        Assert.DoesNotContain("Kind =", run.Generated, StringComparison.Ordinal);
    }

    [Fact]
    public void Each_contract_is_named_after_the_calling_assembly_and_the_method()
    {
        var source = Workbooks;

        var run = Run(source);

        Assert.Contains("Name = \"TestAssembly:Demo.Workbooks.Read(byte[], int, System.Threading.CancellationToken)\",", run.Generated, StringComparison.Ordinal);
        Assert.Contains("global::Rask.Cqrs.RemoteContractRegistry.Replace(typeof(__RaskOffThreadCalls)", run.Generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_byte_array_is_written_beside_the_json_when_the_sender_asks_and_read_in_either_form()
    {
        var source = Workbooks;

        var run = Run(source);

        Assert.Contains("files is global::System.Collections.ObjectModel.Collection<global::Rask.Wire.RemoteFile>", run.Generated, StringComparison.Ordinal);
        Assert.Contains("writer.WriteBase64StringValue(value);", run.Generated, StringComparison.Ordinal);
        Assert.Contains("global::Rask.Wire.WireJson.ResolveFile(", run.Generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_service_parameter_is_the_workers_own_and_is_not_carried()
    {
        var source = """
            using System.Net.Http;
            using System.Threading.Tasks;
            using Microsoft.Extensions.Logging;
            using Rask;
            namespace Demo;

            public static class Prices
            {
                [OffThread]
                public static Task<string> Fetch(string sku, HttpClient http, ILogger<Page> log) => http.GetStringAsync(sku);
            }

            public sealed class Page
            {
                public Task<string> Clicked(HttpClient http, ILogger<Page> log) => Prices.Fetch("a-1", http, log);
            }
            """;

        var run = Run(source);

        Assert.Contains("new __RaskOffThreadCalls.A0(@sku)", run.Generated, StringComparison.Ordinal);
        Assert.Contains("(global::System.Net.Http.HttpClient)Service(provider, typeof(global::System.Net.Http.HttpClient))", run.Generated, StringComparison.Ordinal);
        Assert.Contains(
            "(global::Microsoft.Extensions.Logging.ILogger<global::Demo.Page>)Service(provider, typeof(global::Microsoft.Extensions.Logging.ILogger<global::Demo.Page>))",
            run.Generated,
            StringComparison.Ordinal);
        Assert.Contains("global::Demo.Prices.Fetch(@sku, @http, @log)", run.Generated, StringComparison.Ordinal);
        Assert.Empty(run.Errors);
    }

    [Fact]
    public void A_record_argument_is_listed_for_the_pages_validator_and_a_number_is_not()
    {
        var source = """
            using System.Threading.Tasks;
            using Rask;
            namespace Demo;

            public sealed record Applicant(string Name);

            public static class Hiring
            {
                [OffThread]
                public static Task<string> Hire(Applicant applicant, int round) => Task.FromResult(applicant.Name + round);
            }

            public sealed class Page
            {
                public Task<string> Clicked() => Hiring.Hire(new Applicant("Ada"), 2);
            }
            """;

        var run = Run(source);

        Assert.Contains("yield return this.Applicant;", run.Generated, StringComparison.Ordinal);
        Assert.DoesNotContain("yield return this.Round;", run.Generated, StringComparison.Ordinal);
        Assert.Empty(run.Errors);
    }

    [Fact]
    public void A_value_object_argument_is_read_through_its_rules_where_the_worker_reads_it()
    {
        var source = """
            using System.Threading.Tasks;
            using Rask;
            using Rask.Data;
            using Rask.Values;
            namespace Demo;

            public sealed partial record DriverName(string Value) : Text(Value, MaxLength: 1000);

            public static class Drivers
            {
                [OffThread]
                public static Task<string> Greet(DriverName driver) => Task.FromResult("hello " + driver.Value);
            }

            public sealed class Page
            {
                public Task<string> Clicked() => Drivers.Greet(DriverName.Create("Ada"));
            }
            """;

        var run = Run(source);

        Assert.Contains("global::Demo.DriverName.Create(held)", run.Generated, StringComparison.Ordinal);
        Assert.Contains("refusals.Refuse(__refusal.Failures);", run.Generated, StringComparison.Ordinal);
        Assert.Empty(run.Errors);
    }

    [Theory]
    [InlineData("public Task<int> Read(int n) => Task.FromResult(n);", "make it static")]
    [InlineData("public static int Read(int n) => n;", "return Task or Task<T>")]
    [InlineData("public static void Read(int n) { }", "return Task or Task<T>")]
    [InlineData("private static Task<int> Read(int n) => Task.FromResult(n);", "make it internal or public")]
    [InlineData("public static Task<int> Read<T>(T n) => Task.FromResult(0);", "write a method for each type")]
    [InlineData("public static Task<int> Read(ref int n) => Task.FromResult(n);", "pass it by value")]
    [InlineData("public static Task<int> Read(CancellationToken c, int n) => Task.FromResult(n);", "take a single token, last")]
    [InlineData("public static Task<int> Read(int n, IJSRuntime js) => Task.FromResult(n);", "exists only on the page")]
    [InlineData("[Rask.Core.Uninterruptible] public static Task<int> Read(int n) => Task.FromResult(n);", "call an [Uninterruptible] method")]
    public void A_method_the_worker_cannot_run_is_RASK123_where_it_is_written(string declaration, string remedy)
    {
        var source = $$"""
            using System.Threading;
            using System.Threading.Tasks;
            using Microsoft.JSInterop;
            using Rask;
            namespace Demo;

            public sealed class Sheets
            {
                [OffThread]
                {{declaration}}
            }
            """;

        var run = Run(source);

        var reported = Assert.Single(run.Reported, static d => d.Id == "RASK123");
        Assert.Equal(DiagnosticSeverity.Error, reported.Severity);
        Assert.Contains(" — ", reported.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains(remedy, reported.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void A_call_to_a_method_the_worker_cannot_run_is_left_where_it_is()
    {
        var source = """
            using System.Threading.Tasks;
            using Rask;
            namespace Demo;

            public sealed class Sheets
            {
                [OffThread]
                public Task<int> Count(int n) => Task.FromResult(n);

                public Task<int> Clicked() => Count(3);
            }
            """;

        var run = Run(source);

        Assert.Single(run.Reported, static d => d.Id == "RASK123");
        Assert.Equal(string.Empty, run.Generated);
    }

    [Fact]
    public void A_result_with_no_wire_encoding_is_RASK053()
    {
        var source = """
            using System.Threading.Tasks;
            using Rask;
            namespace Demo;

            public interface ISheet { int Rows { get; } }

            public static class Sheets
            {
                [OffThread]
                public static Task<ISheet> Read(byte[] file) => Task.FromResult<ISheet>(null!);
            }
            """;

        var run = Run(source);

        var reported = Assert.Single(run.Reported, static d => d.Id == "RASK053");
        Assert.Equal(DiagnosticSeverity.Error, reported.Severity);
        Assert.Contains("its result type 'Demo.ISheet'", reported.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.DoesNotContain(run.Reported, static d => d.Id == "RASK123");
    }

    [Fact]
    public void An_argument_with_no_wire_encoding_is_RASK053()
    {
        var source = """
            using System.Threading.Tasks;
            using Rask;
            namespace Demo;

            public interface ISheet { int Rows { get; } }

            public static class Sheets
            {
                [OffThread]
                public static Task<int> Count(ISheet sheet) => Task.FromResult(sheet.Rows);
            }
            """;

        var run = Run(source);

        var reported = Assert.Single(run.Reported, static d => d.Id == "RASK053");
        Assert.Contains("its parameter 'sheet'", reported.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void A_server_only_app_sends_every_call_to_the_pool_and_asks_for_no_wire_encoding()
    {
        var source = """
            using System.Threading.Tasks;
            using Rask;
            namespace Demo;

            public interface ISheet { int Rows { get; } }

            public static class Sheets
            {
                [OffThread]
                public static Task<int> Count(ISheet sheet) => Task.FromResult(sheet.Rows);
            }

            public sealed class Page
            {
                public Task<int> Clicked(ISheet sheet) => Sheets.Count(sheet);
            }
            """;

        var run = Run(source, codecs: false);

        Assert.DoesNotContain(run.Reported, static d => d.Id is "RASK053" or "RASK123");
        Assert.Contains("return global::Rask.OffThreadPool.Run<int>(__token => global::Demo.Sheets.Count(@sheet), default);", run.Generated, StringComparison.Ordinal);
        Assert.DoesNotContain("__RaskOffThreadCalls", run.Generated, StringComparison.Ordinal);
        Assert.Empty(run.Errors);
    }

    [Fact]
    public void A_call_inside_an_expression_tree_is_RASK123_where_it_is_written()
    {
        var source = """
            using System;
            using System.Linq.Expressions;
            using System.Threading.Tasks;
            using Rask;
            namespace Demo;

            public static class Sheets
            {
                [OffThread]
                public static Task<int> Count(int n) => Task.FromResult(n);

                public static Expression<Func<Task<int>>> Later() => () => Count(3);
            }
            """;

        var run = Run(source);

        var reported = Assert.Single(run.Reported, static d => d.Id == "RASK123");
        Assert.Contains("expression tree", reported.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    // A moment travels as the UTC instant it holds, not as its wall-clock Value: the hour Europe/Budapest shows twice in
    // autumn (02:30 is 00:30Z, then 01:30Z) comes back as the instant it was, and the wall-clock form an older page still
    // sends is read as a wall time of Clock.Zone. Run for real: the generated codec, compiled and loaded.
    private const string Refuelling = """
        using System.Threading.Tasks;
        using Rask;
        using Rask.Values;
        namespace Fleet;

        public sealed partial record FueledAt(System.DateTime Value) : Moment(Value);

        public static class Pumps
        {
            [OffThread]
            public static Task<FueledAt> Refuel(FueledAt at) => Task.FromResult(at);
        }

        public static class Page
        {
            public static Task<FueledAt> Clicked(FueledAt at) => Pumps.Refuel(at);
        }
        """;

    private static readonly TimeZoneInfo Budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");

    private static readonly Lazy<RemoteContract> Refuel = new(static () => FirstContract(Run(Refuelling)));

    [Theory]
    [InlineData("2026-10-25T00:30:00Z")]
    [InlineData("2026-10-25T01:30:00Z")]
    public void Both_occurrences_of_the_autumn_double_hour_round_trip_through_the_generated_codec(string instant)
    {
        using var zone = AmbientClock.UseZone(Budapest);

        var written = WriteMoment(ReadMoment(Quoted(instant)));

        Assert.Equal(Quoted(instant), written);
    }

    [Theory]
    [InlineData("2026-10-25T02:30:00", "2026-10-25T00:30:00Z")] // the old wall-clock form: its first occurrence
    [InlineData("2026-10-25T02:30:00+01:00", "2026-10-25T01:30:00Z")] // an offset names the instant exactly
    public void A_moment_read_in_another_form_is_written_back_as_the_instant_it_names(string sent, string instant)
    {
        using var zone = AmbientClock.UseZone(Budapest);

        var written = WriteMoment(ReadMoment(Quoted(sent)));

        Assert.Equal(Quoted(instant), written);
    }

    [Fact]
    public void A_moment_is_written_by_its_instant()
    {
        var source = Refuelling;

        var run = Run(source);

        Assert.Contains("writer.WriteStringValue(value.Utc.UtcDateTime);", run.Generated, StringComparison.Ordinal);
        Assert.Contains("global::Rask.Wire.WireJson.ReadMoment(ref reader, property);", run.Generated, StringComparison.Ordinal);
        Assert.Empty(run.Errors);
    }

    private static string Quoted(string text) => "\"" + text + "\"";

    private static object ReadMoment(string json)
    {
        var reader = new System.Text.Json.Utf8JsonReader(System.Text.Encoding.UTF8.GetBytes(json));
        reader.Read();
        return Refuel.Value.ReadResult!(ref reader)!;
    }

    private static string WriteMoment(object moment)
    {
        using var buffer = new MemoryStream();
        using (var writer = new System.Text.Json.Utf8JsonWriter(buffer))
        {
            Refuel.Value.WriteResult!(writer, moment);
        }

        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }

    [Fact]
    public void The_message_form_of_before_no_longer_compiles_and_says_where_the_attribute_goes()
    {
        var source = """
            using Rask;
            namespace Demo;

            [OffThread]
            public sealed record ReadSheet(byte[] File);
            """;

        var run = Run(source);

        Assert.Contains(run.Errors, static d => d.Id == "CS0592");
    }

    // What a domain holds, carried as it is: a one-value value object, a typed id, a record nested in a list and a map.
    private const string Crews = """
        using System.Collections.Generic;
        using System.Threading.Tasks;
        using Rask;
        using Rask.Values;
        namespace Fleet;

        public sealed partial record DriverName(string Value) : Text(Value, MaxLength: 10);
        public readonly partial record struct VehicleId(int Value);
        public sealed record Seat(DriverName Driver);
        public sealed record Crew(VehicleId Vehicle, VehicleId? Spare, List<Seat> Seats, Dictionary<string, DriverName> Reserves);

        public static class Crews
        {
            [OffThread]
            public static Task<int> Assign(Crew crew) => Task.FromResult(crew.Seats.Count);
        }

        public static class Page
        {
            public static Task<int> Clicked(Crew crew) => Crews.Assign(crew);
        }
        """;

    private static readonly Lazy<RemoteContract> Assign = new(static () => FirstContract(Run(Crews)));

    [Fact]
    public void A_value_object_and_a_typed_id_in_a_carried_record_travel_as_their_bare_values()
    {
        const string sent = """{"crew":{"vehicle":7,"spare":null,"seats":[{"driver":"ABC"}],"reserves":{"night":"XYZ"}}}""";

        var written = WriteCall(ReadCall(sent));

        Assert.Contains("\"vehicle\":7", written, StringComparison.Ordinal);
        Assert.Contains("\"spare\":null", written, StringComparison.Ordinal);
        Assert.Contains("\"seats\":[{\"driver\":\"ABC\"}]", written, StringComparison.Ordinal);
        Assert.Contains("\"reserves\":{\"night\":\"XYZ\"}", written, StringComparison.Ordinal);
    }

    [Fact]
    public void A_value_object_is_read_through_its_rules_as_create_makes_it()
    {
        const string sent = """{"crew":{"vehicle":7,"seats":[{"driver":"  ABC  "}],"reserves":{}}}""";

        var written = WriteCall(ReadCall(sent));

        Assert.Contains("\"driver\":\"ABC\"", written, StringComparison.Ordinal);
    }

    [Fact]
    public void A_refusal_inside_a_list_or_a_map_is_named_by_where_it_sits()
    {
        const string sent = """{"crew":{"vehicle":7,"seats":[{"driver":"ABC"},{"driver":"far too long a name"}],"reserves":{"night":"also far too long"}}}""";

        var refused = Assert.ThrowsAny<UnprocessableContent>(() => ReadCall(sent));

        Assert.Equal(2, refused.Failures.Count);
        Assert.Contains(refused.Errors.Keys, static key => key.EndsWith("Seats[1].Driver", StringComparison.Ordinal));
        Assert.Contains(refused.Errors.Keys, static key => key.EndsWith("Reserves[night]", StringComparison.Ordinal));
    }

    [Fact]
    public void A_member_declared_without_a_question_mark_and_left_out_is_refused_as_required()
    {
        const string sent = """{"crew":{"vehicle":7,"reserves":{}}}""";

        var refused = Assert.ThrowsAny<UnprocessableContent>(() => ReadCall(sent));

        Assert.Contains(refused.Errors.Keys, static key => key.EndsWith("Seats", StringComparison.Ordinal));
    }

    [Fact]
    public void An_id_nobody_declared_is_refused_as_a_type_another_generator_makes()
    {
        var source = """
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using Rask;
            using Rask.Data;
            namespace Fleet;

            public sealed class Vehicle : Aggregate<VehicleId>
            {
                private Vehicle() { }
            }

            public static class Vehicles
            {
                [OffThread]
                public static Task<VehicleId> Pick(VehicleId vehicle, VehicleId? spare, List<VehicleId> fleet) => Task.FromResult(vehicle);
            }

            public static class Page
            {
                public static Task<VehicleId> Clicked(VehicleId vehicle) => Vehicles.Pick(vehicle, null, [vehicle]);
            }
            """;

        var run = Run(source, extra: new Rask.Generators.TypedIdGenerator());

        var refused = Assert.Single(run.Reported, static d => d.Id == "RASK123");
        Assert.Contains("made by another generator", refused.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.DoesNotContain(run.Reported, static d => d.Id == "RASK053");
    }

    private static object ReadCall(string json)
    {
        var reader = new System.Text.Json.Utf8JsonReader(System.Text.Encoding.UTF8.GetBytes(json));
        reader.Read();
        return Assign.Value.ReadMessage(ref reader, []);
    }

    private static string WriteCall(object call)
    {
        using var buffer = new MemoryStream();
        using (var writer = new System.Text.Json.Utf8JsonWriter(buffer))
        {
            Assign.Value.WriteMessage(writer, call, new List<Rask.Wire.RemoteFile>());
        }

        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static OffThreadRun Run(string source, bool codecs = true, IIncrementalGenerator? extra = null)
    {
        var options = new CSharpParseOptions(LanguageVersion.Latest)
            .WithFeatures([new KeyValuePair<string, string>("InterceptorsNamespaces", OffThreadEmitter.Namespace)]);
        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            [CSharpSyntaxTree.ParseText(source, options, "Source.cs")],
            References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        var properties = new Dictionary<string, string> { ["build_property.RaskCqrsCodec"] = codecs ? "true" : "false" };

        IIncrementalGenerator[] generators = extra is null
            ? [new ValueObjectFactoryGenerator(), new OffThreadGenerator()]
            : [extra, new ValueObjectFactoryGenerator(), new OffThreadGenerator()];
        var driver = CSharpGeneratorDriver.Create(
                generators.Select(GeneratorExtensions.AsSourceGenerator),
                parseOptions: options,
                optionsProvider: new GeneratorHarness.FixedAnalyzerConfigOptionsProvider(properties))
            .RunGeneratorsAndUpdateCompilation(compilation, out var output, out _, TestContext.Current.CancellationToken);

        var generated = output.SyntaxTrees
            .FirstOrDefault(static tree => tree.FilePath.EndsWith("__RaskOffThreadCalls.g.cs", StringComparison.Ordinal))
            ?.ToString() ?? string.Empty;
        var errors = output.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static d => d.Severity == DiagnosticSeverity.Error)
            .ToList();
        return new OffThreadRun(generated, errors, driver.GetRunResult().Diagnostics, output);
    }

    // The run's output compiled and loaded, and the contract of its first [OffThread] call read off the generated class.
    private static RemoteContract FirstContract(OffThreadRun run)
    {
        using var image = new MemoryStream();
        var emitted = run.Output.Emit(image, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));

        image.Position = 0;
        var assembly = new System.Runtime.Loader.AssemblyLoadContext("off-thread-codec", isCollectible: true).LoadFromStream(image);
        var calls = assembly.GetType(OffThreadEmitter.Namespace + ".__RaskOffThreadCalls", throwOnError: true)!;
        return (RemoteContract)calls.GetField("C0", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
    }

    // The test host's assemblies — Rask.Core, Rask.Cqrs, Rask.Wire, Rask.Data among them — and the JavaScript bridge a
    // page-service case names.
    private static ImmutableArray<MetadataReference> BuildReferences()
    {
        var paths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .ToList();
        var bridge = Assembly.Load("Microsoft.JSInterop").Location;
        if (!paths.Contains(bridge, StringComparer.Ordinal))
        {
            paths.Add(bridge);
        }

        return [.. paths.Select(static path => (MetadataReference)MetadataReference.CreateFromFile(path))];
    }

    private sealed record OffThreadRun(string Generated, IReadOnlyList<Diagnostic> Errors, ImmutableArray<Diagnostic> Reported, Compilation Output);
}
