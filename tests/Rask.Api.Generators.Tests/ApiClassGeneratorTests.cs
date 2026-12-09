using Microsoft.CodeAnalysis;
using Rask.Generators.TestSupport;

namespace Rask.Api.Generators.Tests;

/// <summary>What the generator makes of an <c>Api</c> class, and what it reports instead.</summary>
/// <remarks>
///     The generated handler, client and registry are compiled here against the real Rask.Api and ASP.NET, so a test that
///     passes means the emitted code builds. Whether it answers the right request is <c>Rask.Api.Tests</c>' question,
///     over real HTTP.
/// </remarks>
public sealed class ApiClassGeneratorTests
{
    /// <summary>The page attributes an Api class uses, stubbed in Rask.Core's namespace rather than referencing it.</summary>
    private const string Routing = """
        namespace Rask.Core.Routing
        {
            [System.AttributeUsage(System.AttributeTargets.Class)]
            public sealed class RouteAttribute(string template) : System.Attribute { public string Template { get; } = template; }
            [System.AttributeUsage(System.AttributeTargets.Property)]
            public sealed class QueryParamAttribute(string? name = null) : System.Attribute { public string? Name { get; } = name; }
        }
        """;

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            "global using Api = Rask.Api.Api;\nusing Rask.Api;\nusing Rask.Core.Routing;\nusing Microsoft.AspNetCore.Http;\nusing Microsoft.AspNetCore.Authorization;\n"
            + source + Routing,
            new ApiClientGenerator(),
            "Rask.Api",
            "Rask.Api.Client",
            "Rask.Wire");

    private static bool Reported(GeneratorRun run, string id) => run.Diagnostics.Any(d => d.Id == id);

    [Fact]
    public void A_query_api_gets_a_handler_a_client_method_named_after_it_and_an_OpenAPI_entry()
    {
        var run = Run("""
            public sealed record Fate(int Id, string Name);
            [Route("/external/api/fuelings/fates")]
            [Authorize]
            public sealed partial class FuelingFates : Api
            {
                [QueryParam] public System.Collections.Generic.IReadOnlyList<int> Ids { get; set; } = [];
                public System.Threading.Tasks.Task<System.Collections.Generic.List<Fate>> Query() => null!;
            }
            """);

        var errors = run.GeneratedCompileErrors();
        var client = run.GeneratedSource("__RaskApiClients");
        var server = run.GeneratedSource("__RaskApis");

        Assert.Empty(errors);
        Assert.Contains("FuelingFates(", client, StringComparison.Ordinal);
        Assert.Contains("ApiCall.Query", client, StringComparison.Ordinal);
        Assert.Contains("\"QUERY\"", server, StringComparison.Ordinal);
        Assert.Contains("\\\"operationId\\\":\\\"FuelingFates\\\"", server, StringComparison.Ordinal);
    }

    [Fact]
    public void A_create_api_reads_its_route_token_and_its_body_and_compiles()
    {
        var run = Run("""
            public sealed record Line(string Text);
            [Route("/api/orders/{Id:int}/lines")]
            public sealed class AddLine : Api
            {
                public int Id { get; set; }
                public string Text { get; set; } = "";
                public System.DateOnly? On { get; set; }
                public System.Threading.Tasks.Task<Line> Create() => null!;
            }
            """);

        var errors = run.GeneratedCompileErrors();
        var server = run.GeneratedSource("__RaskApis");

        Assert.Empty(errors);
        Assert.Contains("\"POST\"", server, StringComparison.Ordinal);
        Assert.Contains("case \"text\":", server, StringComparison.Ordinal);
        Assert.DoesNotContain("openapi", server, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public void Query() { } public void Delete() { }")]
    [InlineData("")]
    [InlineData("public void Query(int id) { }")]
    [InlineData("public void Create() { } public void Post() { }")]
    public void RASK280_reports_an_api_without_exactly_one_operation(string members)
    {
        var run = Run($$"""
            [Route("/api/things")]
            public sealed class Things : Api { {{members}} }
            """);

        Assert.True(Reported(run, "RASK280"));
        Assert.False(run.HasGeneratedSource("__RaskApis"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("[Route(\"/things\")]")]
    public void RASK281_reports_an_api_without_a_route_with_an_api_segment(string route)
    {
        var run = Run($$"""
            {{route}}
            public sealed class Things : Api { public void Query() { } }
            """);

        Assert.True(Reported(run, "RASK281"));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("[Authorize]", false)]
    [InlineData("[AllowAnonymous]", false)]
    public void RASK282_reports_an_outside_api_that_says_nothing_about_who_may_call_it(string attribute, bool reported)
    {
        var run = Run($$"""
            [Route("/external/api/things")]
            {{attribute}}
            public sealed class Things : Api { public void Query() { } }
            """);

        Assert.Equal(reported, Reported(run, "RASK282"));
    }

    [Theory]
    [InlineData("[External]", true)]
    [InlineData("[External, Authorize]", false)]
    [InlineData("[External, AllowAnonymous]", false)]
    public void RASK282_reports_an_External_api_under_an_inside_address_alike(string attributes, bool reported)
    {
        var run = Run($$"""
            [Route("/api/auth")]
            {{attributes}}
            public sealed class HansaSignIn : Api { public string Name { get; set; } = ""; public string Create() => Name; }
            """);

        Assert.Equal(reported, Reported(run, "RASK282"));
    }

    [Fact]
    public void An_External_api_is_mapped_as_external_and_described_in_the_OpenAPI_document()
    {
        var run = Run("""
            [Route("/api/auth"), External, AllowAnonymous]
            public sealed class HansaSignIn : Api { public string Name { get; set; } = ""; public string Create() => Name; }
            """);

        var server = run.GeneratedSource("__RaskApis");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("external: true", server, StringComparison.Ordinal);
        Assert.Contains("\\\"operationId\\\":\\\"HansaSignIn\\\"", server, StringComparison.Ordinal);
    }

    [Fact]
    public void RASK282_says_nothing_about_an_inside_api()
    {
        var run = Run("""
            [Route("/api/things")]
            public sealed class Things : Api { public void Query() { } }
            """);

        Assert.False(Reported(run, "RASK282"));
    }

    [Fact]
    public void RASK283_reports_two_apis_answering_one_address()
    {
        var run = Run("""
            [Route("/api/things/{id}")]
            public sealed class One : Api { public int Id { get; set; } public void Query() { } }
            [Route("/api/Things/{key}")]
            public sealed class Two : Api { public int Key { get; set; } public void Query() { } }
            """);

        Assert.True(Reported(run, "RASK283"));
    }

    [Theory]
    [InlineData("public string Name { get; set; } = \"\";")]
    [InlineData("[QueryParam] public object Anything { get; set; } = new();")]
    public void RASK284_reports_an_input_a_query_cannot_bind(string property)
    {
        var run = Run($$"""
            [Route("/api/things")]
            public sealed class Things : Api { {{property}} public void Query() { } }
            """);

        Assert.True(Reported(run, "RASK284") || Reported(run, "RASK067"));
        Assert.False(run.HasGeneratedSource("__RaskApis"));
    }

    [Fact]
    public void RASK284_reports_a_route_token_no_property_is_named_after()
    {
        var run = Run("""
            [Route("/api/things/{id}")]
            public sealed class Things : Api { public void Query() { } }
            """);

        Assert.True(Reported(run, "RASK284"));
    }

    [Fact]
    public void A_post_api_answers_POST_with_200_and_OpenAPI_says_so()
    {
        var run = Run("""
            [Route("/api/auth"), External, AllowAnonymous]
            public sealed class SignIn : Api
            {
                public string Name { get; set; } = "";
                public System.Threading.Tasks.Task<string> Post() => null!;
            }
            """);

        var server = run.GeneratedSource("__RaskApis");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("new string[] { \"POST\" }", server, StringComparison.Ordinal);
        Assert.Contains("Answer(context, 200, answer", server, StringComparison.Ordinal);
        Assert.Contains("case \"name\":", server, StringComparison.Ordinal);
        Assert.Contains("\\\"post\\\":{\\\"operationId\\\":\\\"SignIn\\\"", server, StringComparison.Ordinal);
        Assert.Contains("\\\"responses\\\":{\\\"200\\\"", server, StringComparison.Ordinal);
    }

    [Fact]
    public void A_post_that_returns_nothing_answers_204()
    {
        var run = Run("""
            [Route("/api/ping")]
            public sealed class Ping : Api { public System.Threading.Tasks.Task Post() => null!; }
            """);

        var server = run.GeneratedSource("__RaskApis");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("Empty(context, 204)", server, StringComparison.Ordinal);
    }

    [Fact]
    public void Produces_on_a_string_answer_is_handed_to_the_handler_and_described_in_OpenAPI()
    {
        var run = Run("""
            [Route("/external/api/auth"), AllowAnonymous]
            public sealed class SignIn : Api
            {
                public string Name { get; set; } = "";
                [Microsoft.AspNetCore.Mvc.Produces("text/plain", "application/json")]
                public string Post() => Name;
            }
            """);

        var server = run.GeneratedSource("__RaskApis");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.False(Reported(run, "RASK286"));
        Assert.Contains("new string[] { \"text/plain\", \"application/json\" }", server, StringComparison.Ordinal);
        Assert.Contains("\\\"text/plain\\\":{\\\"schema\\\"", server, StringComparison.Ordinal);
    }

    [Fact]
    public void A_text_only_answer_is_read_by_the_client_as_its_text()
    {
        var run = Run("""
            [Route("/external/api/greeting"), AllowAnonymous]
            public sealed class Greeting : Api
            {
                [Microsoft.AspNetCore.Mvc.Produces("text/plain")]
                public string Post() => "hi";
            }
            """);

        var client = run.GeneratedSource("__RaskApiClients");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("Encoding.UTF8.GetString(__bytes)", client, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[Microsoft.AspNetCore.Mvc.Produces(\"application/xml\")] public string Post() => \"\";")]
    [InlineData("[Microsoft.AspNetCore.Mvc.Produces(\"text/plain\")] public int Post() => 1;")]
    [InlineData("[Microsoft.AspNetCore.Mvc.Produces(\"text/plain\")] public void Post() { }")]
    public void RASK286_reports_a_Produces_Rask_cannot_write(string operation)
    {
        var run = Run($$"""
            [Route("/api/things")]
            public sealed class Things : Api { {{operation}} }
            """);

        Assert.True(Reported(run, "RASK286"));
        Assert.False(run.HasGeneratedSource("__RaskApis"));
    }

    [Fact]
    public void RASK286_says_nothing_about_a_json_Produces_on_any_answer()
    {
        var run = Run("""
            public sealed record Line(string Text);
            [Route("/api/lines")]
            public sealed class Lines : Api { [Microsoft.AspNetCore.Mvc.Produces("application/json")] public Line Query() => null!; }
            """);

        Assert.False(Reported(run, "RASK286"));
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void An_api_class_compiles_where_ASP_NET_s_namespaces_are_imported_too()
    {
        // Endpoint would have collided with Microsoft.AspNetCore.Http.Endpoint (CS0104); the alias keeps `Api` one name
        // whatever else is imported.
        var run = Run("""
            using Microsoft.AspNetCore.Builder;
            using Microsoft.AspNetCore.Routing;
            [Route("/api/ping")]
            public sealed class Ping : Api { public string Query() => "pong"; }
            """);

        Assert.Empty(run.GeneratedCompileErrors());
    }
}
