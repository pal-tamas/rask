using Microsoft.CodeAnalysis;
using Rask.Generators.TestSupport;

namespace Rask.Api.Generators.Tests;

/// <summary>
///     What the generator reports, and what it refuses to emit.
/// </summary>
/// <remarks>
///     <para>
///         The MVC types are declared as stubs in <see cref="Mvc" /> rather than referenced. That is not
///         a shortcut: the generator matches them by name and namespace precisely so it needs no ASP.NET
///         reference of its own, and a suite that could only run with the real assemblies present would
///         stop pinning that property.
///     </para>
///     <para>
///         Whether a generated client actually reaches the right URL is not asked here — no test over
///         emitted text can answer it. That is what <c>Rask.Api.Client.Tests</c> is for, where real
///         controllers are hosted and called.
///     </para>
/// </remarks>
public sealed class ApiClientGeneratorTests
{
    /// <summary>Stub MVC surface, in the namespaces the generator matches on.</summary>
    private const string Mvc = """
        namespace Microsoft.AspNetCore.Mvc
        {
            public class ControllerBase { }
            [System.AttributeUsage(System.AttributeTargets.Class | System.AttributeTargets.Assembly)]
            public sealed class ApiControllerAttribute : System.Attribute { }
            [System.AttributeUsage(System.AttributeTargets.Class | System.AttributeTargets.Method, AllowMultiple = true)]
            public sealed class RouteAttribute : System.Attribute
            {
                public RouteAttribute(string template) { }
            }
            public class HttpGetAttribute : System.Attribute
            {
                public HttpGetAttribute() { }
                public HttpGetAttribute(string template) { }
            }
            public class HttpPostAttribute : System.Attribute
            {
                public HttpPostAttribute() { }
                public HttpPostAttribute(string template) { }
            }
            public sealed class ActionResult<T> { }
            public interface IActionResult { }
            [System.AttributeUsage(System.AttributeTargets.Method, AllowMultiple = true)]
            public sealed class ProducesResponseTypeAttribute : System.Attribute
            {
                public ProducesResponseTypeAttribute(System.Type type, int statusCode) { }
            }
            [System.AttributeUsage(System.AttributeTargets.Parameter)]
            public sealed class FromBodyAttribute : System.Attribute { }
            [System.AttributeUsage(System.AttributeTargets.Parameter)]
            public sealed class FromHeaderAttribute : System.Attribute { }
            [System.AttributeUsage(System.AttributeTargets.Parameter)]
            public sealed class FromQueryAttribute : System.Attribute { }
        }
        """;

    /// <summary>
    ///     The minimal-API surface, stubbed to the shape the generator matches on: the extension class
    ///     by name, its first parameter by type, and <c>RouteGroupBuilder</c> as a receiver.
    /// </summary>
    private const string Routing = """
        namespace Microsoft.AspNetCore.Routing
        {
            public interface IEndpointRouteBuilder { }
            public sealed class RouteGroupBuilder : IEndpointRouteBuilder { }
        }
        namespace Microsoft.AspNetCore.Builder
        {
            using Microsoft.AspNetCore.Routing;
            public static class EndpointRouteBuilderExtensions
            {
                public static RouteGroupBuilder MapGroup(this IEndpointRouteBuilder builder, string prefix) => null!;
                public static object MapGet(this IEndpointRouteBuilder builder, string pattern, System.Delegate handler) => null!;
            }
        }
        """;

    private static GeneratorRun Run(string source, IReadOnlyDictionary<string, string>? options = null) =>
        GeneratorHarness.Run(source + Mvc, new ApiClientGenerator(), options, "Rask.Api.Client", "Rask.Wire");

    private static bool Reported(GeneratorRun run, string id) =>
        run.Diagnostics.Any(d => d.Id == id);

    [Fact]
    public void A_controller_gets_a_client_named_after_it()
    {
        var run = Run("""
            using Microsoft.AspNetCore.Mvc;
            public sealed record Post(int Id, string Title);
            [ApiController]
            [Route("api/posts")]
            public sealed class PostsController : ControllerBase
            {
                [HttpGet("{id}")]
                public ActionResult<Post> Get(int id) => null!;
            }
            """);

        var source = run.GeneratedSource("__RaskApiClients");

        Assert.Contains("class PostsClient", source, StringComparison.Ordinal);
        Assert.Contains("Get(int id", source, StringComparison.Ordinal);
        Assert.Contains("\"api/posts/\"", source, StringComparison.Ordinal);
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void RASK068_reports_a_catch_all_route_rather_than_guessing()
    {
        var run = Run("""
            using Microsoft.AspNetCore.Mvc;
            [ApiController]
            [Route("api/files")]
            public sealed class FilesController : ControllerBase
            {
                [HttpGet("{*path}")]
                public ActionResult<string> Read(string path) => null!;
            }
            """);

        Assert.True(Reported(run, "RASK068"));
        Assert.False(run.HasGeneratedSource("__RaskApiClients"));
    }

    [Fact]
    public void RASK068_reports_a_route_token_no_parameter_supplies()
    {
        // The URL would otherwise be built with a hole in it and address the wrong resource.
        var run = Run("""
            using Microsoft.AspNetCore.Mvc;
            [ApiController]
            [Route("api/posts")]
            public sealed class PostsController : ControllerBase
            {
                [HttpGet("{id}")]
                public ActionResult<string> Get() => null!;
            }
            """);

        Assert.True(Reported(run, "RASK068"));
    }

    [Fact]
    public void RASK069_reports_two_actions_claiming_one_client_method()
    {
        var run = Run("""
            using Microsoft.AspNetCore.Mvc;
            [ApiController]
            [Route("api/posts")]
            public sealed class PostsController : ControllerBase
            {
                [HttpGet("{id}")]
                public ActionResult<string> Get(int id) => null!;
                [HttpGet("by-slug/{slug}")]
                public ActionResult<string> Get(string slug) => null!;
            }
            """);

        Assert.True(Reported(run, "RASK069"));
    }

    [Fact]
    public void RASK070_reports_an_IActionResult_with_nothing_to_infer_from()
    {
        var run = Run("""
            using Microsoft.AspNetCore.Mvc;
            [ApiController]
            [Route("api/posts")]
            public sealed class PostsController : ControllerBase
            {
                [HttpGet("{id}")]
                public IActionResult Get(int id) => null!;
            }
            """);

        Assert.True(Reported(run, "RASK070"));
    }

    [Fact]
    public void ProducesResponseType_answers_RASK070_and_the_method_is_generated()
    {
        // The fix the diagnostic names has to actually work, or the message is a dead end.
        var run = Run("""
            using Microsoft.AspNetCore.Mvc;
            public sealed record Post(int Id);
            [ApiController]
            [Route("api/posts")]
            public sealed class PostsController : ControllerBase
            {
                [HttpGet("{id}")]
                [ProducesResponseType(typeof(Post), 200)]
                public IActionResult Get(int id) => null!;
            }
            """);

        Assert.False(Reported(run, "RASK070"));
        Assert.Contains("Post> Get(int id", run.GeneratedSource("__RaskApiClients"), StringComparison.Ordinal);
    }

    [Fact]
    public void RASK067_reports_a_body_shape_with_no_wire_encoding()
    {
        var run = Run("""
            using Microsoft.AspNetCore.Mvc;
            [ApiController]
            [Route("api/posts")]
            public sealed class PostsController : ControllerBase
            {
                [HttpPost("")]
                public ActionResult<string> Create([FromBody] System.IDisposable body) => null!;
            }
            """);

        Assert.True(Reported(run, "RASK067"));
    }

    [Fact]
    public void An_action_answering_nothing_gets_a_Task_returning_method()
    {
        var run = Run("""
            using Microsoft.AspNetCore.Mvc;
            [ApiController]
            [Route("api/posts")]
            public sealed class PostsController : ControllerBase
            {
                [HttpPost("touch/{id}")]
                public System.Threading.Tasks.Task Touch(int id) => null!;
            }
            """);

        var source = run.GeneratedSource("__RaskApiClients");

        Assert.Contains("Tasks.Task Touch(int id", source, StringComparison.Ordinal);
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void The_baked_flag_suppresses_emission_entirely()
    {
        // The browser companion compiles the client baked out of the server assembly. If the generator
        // also emitted one there, every client type would be declared twice (CS0101). This is the guard,
        // and it is asserted by turning the flag on for a compilation that otherwise generates a client.
        const string source = """
            using Microsoft.AspNetCore.Mvc;
            [ApiController]
            [Route("api/posts")]
            public sealed class PostsController : ControllerBase
            {
                [HttpGet("{id}")]
                public ActionResult<string> Get(int id) => null!;
            }
            """;

        Assert.True(Run(source).HasGeneratedSource("__RaskApiClients"));

        var baked = Run(source, new Dictionary<string, string>
        {
            [ApiClientGenerator.BakedProperty] = "true",
        });

        Assert.False(baked.HasGeneratedSource("__RaskApiClients"));
    }

    [Fact]
    public void A_FromHeader_parameter_costs_ONE_endpoint_and_not_the_whole_compilation()
    {
        // It used to cost all of them. The emitter threw on a header-bound parameter, believing the
        // generator refused them earlier — it did not — and an exception from a generator is CS8785,
        // which takes down every client in the compilation rather than the one it cannot express.
        var run = Run("""
            using Microsoft.AspNetCore.Mvc;
            [ApiController]
            [Route("api/tenants")]
            public sealed class TenantsController : ControllerBase
            {
                [HttpGet("by-header")]
                public ActionResult<string> ByHeader([FromHeader] string tenant) => null!;
            }

            [ApiController]
            [Route("api/posts")]
            public sealed class PostsController : ControllerBase
            {
                [HttpGet("{id}")]
                public ActionResult<string> Get(int id) => null!;
            }
            """);

        Assert.True(Reported(run, "RASK068"));

        // The other controller still got its client — the assertion that would have failed before.
        var source = run.GeneratedSource("__RaskApiClients");
        Assert.Contains("class PostsClient", source, StringComparison.Ordinal);
        Assert.DoesNotContain("ByHeader", source, StringComparison.Ordinal);
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void The_generated_path_is_relative_so_a_sub_path_deployment_survives()
    {
        // A root-absolute path replaces the whole path of HttpClient.BaseAddress, so an app under
        // /myapp/ would send its calls to the site root and 404 — issue #893, which Rask.Cqrs.Client
        // already carries a fix for. Asserted on the emitted text because the failure only shows up in
        // a deployment under a prefix, which no unit test hosts.
        var run = Run("""
            using Microsoft.AspNetCore.Mvc;
            [ApiController]
            [Route("api/posts")]
            public sealed class PostsController : ControllerBase
            {
                [HttpGet("{id}")]
                public ActionResult<string> Get(int id) => null!;
            }
            """);

        var source = run.GeneratedSource("__RaskApiClients");

        Assert.Contains("\"api/posts/\"", source, StringComparison.Ordinal);
        Assert.DoesNotContain("\"/api/posts/\"", source, StringComparison.Ordinal);
    }

    [Fact]
    public void An_endpoint_mapped_on_a_MapGroup_is_refused_rather_than_given_a_wrong_url()
    {
        // The group's prefix lives on the RouteGroupBuilder, not at this call site, so the client would
        // call "/{id}" where the server answers "/api/widgets/{id}". Emitting that is worse than
        // emitting nothing: it type-checks on both sides and 404s in production.
        var run = Run("""
            using Microsoft.AspNetCore.Builder;
            using Microsoft.AspNetCore.Routing;

            public static class Endpoints
            {
                public static void Map(IEndpointRouteBuilder app)
                {
                    // Held in a local, which is how groups are normally written — and what a syntax-only
                    // check for the name "MapGroup" would miss.
                    var widgets = app.MapGroup("/api/widgets");
                    widgets.MapGet("/{id}", (int id) => id);
                }
            }
            """ + Routing);

        Assert.True(Reported(run, "RASK068"));
        Assert.False(run.HasGeneratedSource("__RaskApiClients"));
    }

    [Fact]
    public void An_endpoint_excluded_from_the_description_gets_no_client_method_and_no_RASK070()
    {
        // An app's own plumbing — the scaffold's /_push endpoints answer with IResult and are called by its
        // pages, never by a typed client. What .ExcludeFromDescription() hides from OpenAPI the client leaves
        // out too, without a warning about a method it was never meant to have.
        var run = Run("""
            using Microsoft.AspNetCore.Builder;
            using Microsoft.AspNetCore.Routing;

            namespace Microsoft.AspNetCore.Http { public interface IResult { } }

            public static class Conventions
            {
                public static object ExcludeFromDescription(this object builder) => builder;
            }

            public static class Endpoints
            {
                public static void Map(IEndpointRouteBuilder app)
                {
                    app.MapGet("/_push/key", (int id) => (Microsoft.AspNetCore.Http.IResult)null!)
                        .ExcludeFromDescription();
                }
            }
            """ + Routing);

        Assert.False(Reported(run, "RASK070"));
        Assert.False(run.HasGeneratedSource("__RaskApiClients"));
    }

    /// <summary>ASP.NET's exclusion conventions, stubbed generic so a group stays a group.</summary>
    private const string Exclusion = """
        namespace Microsoft.AspNetCore.Http
        {
            public interface IResult { }
            public sealed class ExcludeFromDescriptionAttribute : System.Attribute { }
            public static class OpenApiRouteHandlerBuilderExtensions
            {
                public static TBuilder ExcludeFromDescription<TBuilder>(this TBuilder builder) => builder;
                public static TBuilder WithMetadata<TBuilder>(this TBuilder builder, params object[] items) => builder;
            }
        }
        """;

    private static GeneratorRun RunEndpoints(string body) =>
        Run($$"""
            using Microsoft.AspNetCore.Builder;
            using Microsoft.AspNetCore.Http;
            using Microsoft.AspNetCore.Routing;

            public static class Endpoints
            {
                private static readonly RouteGroupBuilder Hidden = Make().ExcludeFromDescription();

                private static RouteGroupBuilder Make() => null!;

                public static void Map(IEndpointRouteBuilder app, RouteGroupBuilder given)
                {
            {{body}}
                }
            }
            """ + Routing + Exclusion);

    [Theory]
    [InlineData("""
        var site = app.MapGroup("").ExcludeFromDescription();
        site.MapGet("/version", (int id) => (IResult)null!);
        """)]
    [InlineData("""
        app.MapGroup("").ExcludeFromDescription().MapGet("/version", (int id) => (IResult)null!);
        """)]
    [InlineData("""
        var site = app.MapGroup("");
        site.ExcludeFromDescription();
        site.MapGet("/version", (int id) => (IResult)null!);
        """)]
    [InlineData("""
        var site = app.MapGroup("").WithMetadata(new ExcludeFromDescriptionAttribute());
        site.MapGet("/version", (int id) => (IResult)null!);
        """)]
    [InlineData("""
        var site = app.MapGroup("").ExcludeFromDescription();
        var admin = site.MapGroup("/admin");
        admin.MapGet("/version", (int id) => (IResult)null!);
        """)]
    [InlineData("""
        Hidden.MapGet("/version", (int id) => (IResult)null!);
        """)]
    [InlineData("""
        app.MapGroup("/api").MapGet("/version", (int id) => (IResult)null!).ExcludeFromDescription();
        """)]
    public void An_endpoint_on_a_group_excluded_from_the_description_is_left_out_without_a_warning(string body)
    {
        // ASP.NET flows a group's conventions to its endpoints, so the group's exclusion already keeps
        // them out of OpenAPI — the client follows it rather than warning once per endpoint.

        var run = RunEndpoints(body);

        Assert.False(Reported(run, "RASK068"));
        Assert.False(Reported(run, "RASK070"));
        Assert.False(run.HasGeneratedSource("__RaskApiClients"));
    }

    [Fact]
    public void An_endpoint_on_a_group_passed_in_as_a_parameter_is_still_refused()
    {
        // Where the group came from is not visible here, so whether it was excluded is not either.

        var run = RunEndpoints("""
            given.MapGet("/version", (int id) => id);
            """);

        Assert.True(Reported(run, "RASK068"));
    }

    [Fact]
    public void An_exclusion_on_a_sibling_group_does_not_hide_this_one()
    {
        var run = RunEndpoints("""
            var site = app.MapGroup("").ExcludeFromDescription();
            var api = app.MapGroup("/api");
            api.MapGet("/version", (int id) => id);
            """);

        Assert.True(Reported(run, "RASK068"));
    }

    [Fact]
    public void A_route_token_this_generator_does_not_substitute_is_refused()
    {
        // [area] used to survive into the emitted URL as literal text — matched by nothing, 404 at run
        // time, no diagnostic. Same class as the MapGroup bug: an almost-right URL is worse than none.
        var run = Run("""
            using Microsoft.AspNetCore.Mvc;
            [ApiController]
            [Route("[area]/api/posts")]
            public sealed class PostsController : ControllerBase
            {
                [HttpGet("{id}")]
                public ActionResult<string> Get(int id) => null!;
            }
            """);

        Assert.True(Reported(run, "RASK068"));
        Assert.False(run.HasGeneratedSource("__RaskApiClients"));
    }

    [Fact]
    public void A_controller_token_is_substituted_whatever_its_case()
    {
        // ASP.NET's own replacement is case-insensitive, so [Controller] is as legal as [controller].
        var run = Run("""
            using Microsoft.AspNetCore.Mvc;
            [ApiController]
            [Route("api/[Controller]")]
            public sealed class PostsController : ControllerBase
            {
                [HttpGet("{id}")]
                public ActionResult<string> Get(int id) => null!;
            }
            """);

        var source = run.GeneratedSource("__RaskApiClients");

        Assert.Contains("\"api/Posts/\"", source, StringComparison.Ordinal);
        Assert.DoesNotContain("[Controller]", source, StringComparison.Ordinal);
    }

    [Fact]
    public void An_action_s_own_Route_is_the_template_its_verb_answers()
    {
        // [HttpGet, Route("{id}")] is GET api/posts/{id} in ASP.NET; the client called the bare prefix.
        var run = Run("""
            using Microsoft.AspNetCore.Mvc;
            [ApiController]
            [Route("api/posts")]
            public sealed class PostsController : ControllerBase
            {
                [HttpGet, Route("{id}")]
                public ActionResult<string> Get(int id) => null!;
            }
            """);

        var source = run.GeneratedSource("__RaskApiClients");

        Assert.False(Reported(run, "RASK068"));
        Assert.Contains("\"api/posts/\" + global::Rask.Api.Client.ApiUri.Segment(id)", source, StringComparison.Ordinal);
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void RASK125_says_which_of_an_action_s_routes_its_client_calls()
    {
        var run = Run("""
            using Microsoft.AspNetCore.Mvc;
            [ApiController]
            [Route("api/posts")]
            public sealed class PostsController : ControllerBase
            {
                [HttpGet]
                [Route("{id}")]
                [Route("by-id/{id}")]
                public ActionResult<string> Get(int id) => null!;

                [HttpGet("one/{id}")]
                [Route("other/{id}")]
                [Route("third/{id}")]
                public ActionResult<string> Own(int id) => null!;
            }
            """);

        var warning = Assert.Single(run.Diagnostics, d => d.Id == "RASK125");
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
        var message = warning.GetMessage(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains("'PostsController.Get'", message, StringComparison.Ordinal);
        Assert.Contains("the first, '{id}', and not 'by-id/{id}'", message, StringComparison.Ordinal);
        Assert.Contains("\"api/posts/\" + global::Rask.Api.Client.ApiUri.Segment(id)", run.GeneratedSource("__RaskApiClients"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_controller_that_inherits_ApiController_and_its_actions_gets_a_client_and_an_abstract_base_none()
    {
        var run = Run("""
            using Microsoft.AspNetCore.Mvc;
            [ApiController]
            public abstract class ApiBase : ControllerBase
            {
                [HttpGet("ping")]
                public ActionResult<string> Ping() => null!;
            }

            [Route("api/posts")]
            public sealed class PostsController : ApiBase
            {
                [HttpGet("{id}")]
                public ActionResult<string> Get(int id) => null!;
            }
            """);

        var source = run.GeneratedSource("__RaskApiClients");

        Assert.Contains("class PostsClient", source, StringComparison.Ordinal);
        Assert.Contains("Get(int id", source, StringComparison.Ordinal);
        Assert.Contains("Ping(", source, StringComparison.Ordinal);
        Assert.Contains("\"api/posts/ping\"", source, StringComparison.Ordinal);
        Assert.DoesNotContain("class ApiBaseClient", source, StringComparison.Ordinal);
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void A_controller_in_an_assembly_marked_ApiController_gets_a_client()
    {
        var run = Run("""
            using Microsoft.AspNetCore.Mvc;
            [assembly: ApiController]
            [Route("api/posts")]
            public sealed class PostsController : ControllerBase
            {
                [HttpGet("{id}")]
                public ActionResult<string> Get(int id) => null!;
            }
            """);

        Assert.Contains("class PostsClient", run.GeneratedSource("__RaskApiClients"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_parameter_named_like_a_keyword_and_an_optional_route_token_compile()
    {
        // `@class` reached the client as `int class`; `{page?}` left out was Segment(null), which throws.
        var run = Run("""
            using Microsoft.AspNetCore.Mvc;
            [ApiController]
            [Route("api/posts")]
            public sealed class PostsController : ControllerBase
            {
                [HttpGet("{page?}")]
                public ActionResult<string> List(int? page, string? @class) => null!;
            }
            """);

        var source = run.GeneratedSource("__RaskApiClients");

        Assert.Contains("int? page, string? @class", source.Replace("global::System.", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains("\"api/posts\" + ((object)page == null ? \"\" : \"/\" + global::Rask.Api.Client.ApiUri.Segment(page))", source, StringComparison.Ordinal);
        Assert.Contains("(object)@class", source, StringComparison.Ordinal);
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void RASK068_reports_a_complex_type_bound_from_the_query()
    {
        var run = Run("""
            using Microsoft.AspNetCore.Mvc;
            public sealed record Filter(string Name, int Page);
            [ApiController]
            [Route("api/posts")]
            public sealed class PostsController : ControllerBase
            {
                [HttpGet]
                public ActionResult<string> Find([FromQuery] Filter filter) => null!;

                [HttpGet("{id}")]
                public ActionResult<string> Get(int id) => null!;
            }
            """);

        Assert.Contains(run.Diagnostics, d => d.Id == "RASK068" && d.GetMessage(System.Globalization.CultureInfo.InvariantCulture).Contains("complex type from the query", StringComparison.Ordinal));
        var source = run.GeneratedSource("__RaskApiClients");
        Assert.DoesNotContain("Find(", source, StringComparison.Ordinal);
        Assert.Contains("Get(int id", source, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, "TestAssembly")]
    [InlineData("Shop.Web", "Shop.Web")]
    public void A_minimal_api_s_client_lands_in_the_root_namespace(string? rootNamespace, string expected)
    {
        var options = rootNamespace is null
            ? null
            : new Dictionary<string, string>(StringComparer.Ordinal) { ["build_property.RootNamespace"] = rootNamespace };

        var run = Run("""
            using Microsoft.AspNetCore.Builder;
            using Microsoft.AspNetCore.Routing;

            public static class Endpoints
            {
                public static void Map(IEndpointRouteBuilder app) => app.MapGet("/api/ping", (int id) => "pong");
            }
            """ + Routing, options);

        Assert.Contains($"namespace {expected}\n", run.GeneratedSource("__RaskApiClients").ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void An_edit_outside_the_controllers_re_describes_nothing_and_re_emits_nothing()
    {
        // The controllers were symbols in the pipeline, so every keystroke anywhere re-ran the whole generator.
        const string controllers = """
            using Microsoft.AspNetCore.Mvc;
            [ApiController]
            [Route("api/posts")]
            public sealed class PostsController : ControllerBase
            {
                [HttpGet("{id}")]
                public ActionResult<string> Get(int id) => null!;
            }
            """;

        var run = GeneratorHarness.RunAfterUnrelatedEdit(
            new ApiClientGenerator(),
            controllers + Mvc,
            "public static class Elsewhere { public static int Answer() => 41; }",
            "public static class Elsewhere { public static int Answer() => 42; }");

        var result = Assert.Single(run.Results);
        Assert.All(
            result.TrackedSteps[ApiClientGenerator.ControllersStep].SelectMany(static step => step.Outputs),
            static output => Assert.True(output.Reason is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged, output.Reason.ToString()));
        Assert.All(
            result.TrackedOutputSteps.SelectMany(static step => step.Value).SelectMany(static step => step.Outputs),
            static output => Assert.Equal(IncrementalStepRunReason.Cached, output.Reason));
        Assert.Contains(result.GeneratedSources, static s => s.HintName.Contains("__RaskApiClients", StringComparison.Ordinal));
    }

    [Fact]
    public void A_class_that_only_looks_like_a_controller_is_ignored()
    {
        // [ApiController] without ControllerBase is not an MVC controller, and treating it as one would
        // generate a client for something that answers no route at all.
        var run = Run("""
            using Microsoft.AspNetCore.Mvc;
            [ApiController]
            [Route("api/posts")]
            public sealed class NotAController
            {
                [HttpGet("{id}")]
                public ActionResult<string> Get(int id) => null!;
            }
            """);

        Assert.False(run.HasGeneratedSource("__RaskApiClients"));
    }

    [Fact]
    public void An_unresolved_Model_beside_a_Rask_Data_aggregate_is_RASK067_since_no_model_is_generated()
    {
        // ProductModel used to be generated beside Product; nothing makes one any more, so the name is an
        // unresolved type like any other, with no members to encode.
        var run = Run("""
            using Microsoft.AspNetCore.Mvc;
            namespace Rask.Data
            {
                public abstract class Entity<TId> { public TId Id { get; protected set; } = default!; }
                public abstract class Aggregate<TId> : Entity<TId> { public int Version { get; private set; } }
                public abstract class Aggregate<TId, T1, T2, T3, T4> : Aggregate<TId> { }
                public abstract class Timestamps;
                public abstract class Versioned;
                public abstract class Model;
                public abstract class Deletable;
            }
            namespace Shop
            {
                public sealed class Product : Rask.Data.Aggregate<System.Guid>, Rask.Data.IHasTimestamps, Rask.Data.IVersioned, Rask.Data.IDeletable
                {
                    private Product() { }
                    public string Name { get; private set; } = "";
                }
            }
            namespace Shop.Api
            {
                [ApiController]
                [Route("api/products")]
                public sealed class ProductsController : ControllerBase
                {
                    [HttpPost]
                    public ActionResult<ProductModel> Save([FromBody] ProductModel model) => null!;
                }
            }
            """);

        var reported = Reported(run, "RASK067");

        Assert.True(reported);
    }

    [Fact]
    public void An_id_nobody_declared_travels_as_the_generated_id_over_a_Guid_and_is_named_in_full()
    {
        // Vehicle names VehicleId as its key and nothing declares it: the Rask package's TypedIdGenerator writes it in
        // Vehicle's namespace, where this generator, which cannot see that output, has to find it.
        var run = Run("""
            using Microsoft.AspNetCore.Mvc;
            namespace Rask.Data
            {
                public abstract class Entity<TId> { public TId Id { get; protected set; } = default!; }
                public abstract class Aggregate<TId> : Entity<TId> { }
            }
            namespace Fleet.Garage
            {
                public sealed class Vehicle : Rask.Data.Aggregate<VehicleId> { }
            }
            namespace Fleet.Api
            {
                using Fleet.Garage;
                public sealed record Assign(VehicleId Vehicle, VehicleId? Spare, System.Collections.Generic.List<VehicleId> Fleet);
                [ApiController]
                [Route("api/vehicles")]
                public sealed class VehiclesController : ControllerBase
                {
                    [HttpPost]
                    public ActionResult<VehicleId> Assign([FromBody] Assign assign) => null!;
                }
            }
            """);

        var source = run.GeneratedSource("__RaskApiClients");

        Assert.False(Reported(run, "RASK067"));
        Assert.Contains("global::Fleet.Garage.VehicleId", source, StringComparison.Ordinal);
    }
}
