namespace Rask.Batteries.Generators.Tests;

/// <summary>The design-time factory <c>dotnet ef</c> builds an app's own context through, from its configuration.</summary>
/// <remarks>
/// The server host's two seams — <c>UseRaskDatabase</c> and <c>WebApplication</c> — are stubbed by name rather than
/// referenced: the generator gates on their names, and pulling Rask.Server and ASP.NET Core into this harness would hand
/// every other generator in the suite a different compilation. The real ones are compiled against by every app, and by
/// Rask.Server.Tests, which runs this generator as an analyzer.
/// </remarks>
public class DesignTimeFactoryGeneratorTests
{
    private const string ServerHost = """
        namespace Microsoft.AspNetCore.Builder
        {
            public sealed class WebApplicationOptions
            {
                public string[]? Args { get; init; }
                public string? ApplicationName { get; init; }
            }

            public sealed class WebApplicationBuilder
            {
                public Microsoft.Extensions.Configuration.IConfiguration Configuration => null!;
            }

            public sealed class WebApplication
            {
                public static WebApplicationBuilder CreateBuilder(WebApplicationOptions options) => null!;
            }
        }

        namespace Rask
        {
            public static class RaskDatabaseDbContextOptionsExtensions
            {
                public static Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<TContext> UseRaskDatabase<TContext>(
                    this Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<TContext> optionsBuilder, System.IServiceProvider services)
                    where TContext : Microsoft.EntityFrameworkCore.DbContext => optionsBuilder;

                public static Microsoft.EntityFrameworkCore.DbContextOptionsBuilder UseRaskDatabase(
                    this Microsoft.EntityFrameworkCore.DbContextOptionsBuilder optionsBuilder, System.IServiceProvider services) =>
                    optionsBuilder;
            }

            public sealed class RaskAppOptions
            {
                public string? TimeZone { get; set; }

                public StoredTimes? StoredTimes { get; set; }

                public System.Collections.Generic.IList<Rask.Values.Culture> Cultures { get; } = new System.Collections.Generic.List<Rask.Values.Culture>();
            }

            public enum StoredTimes
            {
                Utc,
                Local,
            }

            public class RaskAppDbContext(Microsoft.EntityFrameworkCore.DbContextOptions<RaskAppDbContext> options)
                : Microsoft.EntityFrameworkCore.DbContext(options);
        }

        namespace Rask.Values
        {
            public sealed class Culture
            {
                public static Culture Hu { get; } = new();

                public static Culture En { get; } = new();

                public static Culture De { get; } = new();

                public static Culture EnGB { get; } = new();

                public static Culture ZhHantTW { get; } = new();

                public static Culture Es419 { get; } = new();

                public static Culture CaESValencia { get; } = new();

                public static Culture SrLatn { get; } = new();

                public static Culture BADLY { get; } = new();

                public static Culture Of(string tag) => new();
            }
        }

        namespace Rask.Server
        {
            public static class RaskDataHostExtensions
            {
                public static Microsoft.Extensions.DependencyInjection.IServiceCollection AddRaskData<TContext>(
                    this Microsoft.Extensions.DependencyInjection.IServiceCollection services,
                    System.Action<Microsoft.EntityFrameworkCore.DbContextOptionsBuilder> configure)
                    where TContext : Microsoft.EntityFrameworkCore.DbContext => services;
            }

            public static class RaskEndpointExtensions
            {
                public static Microsoft.Extensions.DependencyInjection.IServiceCollection AddRask(
                    this Microsoft.Extensions.DependencyInjection.IServiceCollection services,
                    Rask.Values.Culture? culture = null,
                    string? timeZone = null,
                    Rask.StoredTimes? storedTimes = null) => services;
            }

            public static class RaskHostBuilderExtensions
            {
                public static TBuilder AddRask<TBuilder>(
                    this TBuilder builder,
                    Rask.Values.Culture? culture = null,
                    string? timeZone = null,
                    Rask.StoredTimes? storedTimes = null)
                    where TBuilder : class => builder;
            }
        }

        """;

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(ServerHost + source, new DesignTimeFactoryGenerator(), "Rask.Data", "Microsoft.EntityFrameworkCore");

    [Fact]
    public void A_context_the_app_declares_is_built_from_the_configured_database()
    {
        var source = """
            namespace Shop
            {
                public sealed class ShopDb(Microsoft.EntityFrameworkCore.DbContextOptions<ShopDb> options)
                    : Microsoft.EntityFrameworkCore.DbContext(options);
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratedCompileErrors());
        var factory = run.GeneratedSource("__RaskDesignTimeFactory.Shop.ShopDb");
        Assert.Contains(
            "internal sealed class __RaskShopDbDesignTimeFactory : "
            + "global::Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<global::Shop.ShopDb>",
            factory,
            StringComparison.Ordinal);
        Assert.Contains("global::Rask.RaskDatabaseDbContextOptionsExtensions.UseRaskDatabase(", factory, StringComparison.Ordinal);
        Assert.Contains("ApplicationName = typeof(global::Shop.ShopDb).Assembly.GetName().Name,", factory, StringComparison.Ordinal);
        Assert.DoesNotContain("is not set", factory, StringComparison.Ordinal);
    }

    [Fact]
    public void A_context_taking_untyped_options_is_built_too()
    {
        var source = """
            namespace Shop
            {
                public class Outer
                {
                    internal sealed class ShopDb(Microsoft.EntityFrameworkCore.DbContextOptions options)
                        : Microsoft.EntityFrameworkCore.DbContext(options);
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(
            "internal sealed class __RaskOuter_ShopDbDesignTimeFactory",
            run.GeneratedSource("__RaskDesignTimeFactory.Shop.Outer.ShopDb"),
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_context_the_app_wrote_a_factory_for_gets_none()
    {
        var source = """
            namespace Shop
            {
                public sealed class ShopDb(Microsoft.EntityFrameworkCore.DbContextOptions<ShopDb> options)
                    : Microsoft.EntityFrameworkCore.DbContext(options);

                public sealed class ShopDbAtDesignTime : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<ShopDb>
                {
                    public ShopDb CreateDbContext(string[] args) => null!;
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(
            run.RunResult.Results.SelectMany(static r => r.GeneratedSources),
            static s => s.HintName.Contains("__RaskDesignTimeFactory", StringComparison.Ordinal));
    }

    [Fact]
    public void The_context_a_RaskApp_builds_from_its_battery_switches_gets_none()
    {
        var source = """
            namespace Shop
            {
                public sealed class ShopDb(Microsoft.EntityFrameworkCore.DbContextOptions<Rask.RaskAppDbContext> options)
                    : Rask.RaskAppDbContext(options);

                public sealed class Seeded : Microsoft.EntityFrameworkCore.DbContext
                {
                    public Seeded(int seed) { }
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(
            run.RunResult.Results.SelectMany(static r => r.GeneratedSources),
            static s => s.HintName.Contains("__RaskDesignTimeFactory", StringComparison.Ordinal));
    }

    [Fact]
    public void A_context_wired_by_hand_with_its_own_provider_needs_the_setting_named()
    {
        var source = """
            namespace Shop
            {
                using Rask;
                using Rask.Server;

                public sealed class ShopDb(Microsoft.EntityFrameworkCore.DbContextOptions<ShopDb> options)
                    : Microsoft.EntityFrameworkCore.DbContext(options);

                public sealed class LogDb(Microsoft.EntityFrameworkCore.DbContextOptions<LogDb> options)
                    : Microsoft.EntityFrameworkCore.DbContext(options);

                public static class Wiring
                {
                    public static void Wire(Microsoft.Extensions.DependencyInjection.IServiceCollection services, System.IServiceProvider sp)
                    {
                        services.AddRaskData<ShopDb>(o => o.EnableDetailedErrors());
                        services.AddRaskData<LogDb>(o => o.UseRaskDatabase(sp));
                    }
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(
            "Rask:Database:Provider is not set, so dotnet ef cannot tell which database ShopDb's migrations are for",
            run.GeneratedSource("__RaskDesignTimeFactory.Shop.ShopDb"),
            StringComparison.Ordinal);
        Assert.DoesNotContain("is not set", run.GeneratedSource("__RaskDesignTimeFactory.Shop.LogDb"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_context_its_options_constructor_cannot_finish_gets_none()
    {
        var source = """
            namespace Shop
            {
                public sealed class TenantDb(Microsoft.EntityFrameworkCore.DbContextOptions<TenantDb> options)
                    : Microsoft.EntityFrameworkCore.DbContext(options)
                {
                    public required string Tenant { get; init; }
                }

                public sealed class OldDb : Microsoft.EntityFrameworkCore.DbContext
                {
                    [System.Obsolete("Pass a tenant.")]
                    public OldDb(Microsoft.EntityFrameworkCore.DbContextOptions<OldDb> options) : base(options) { }
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(
            run.RunResult.Results.SelectMany(static r => r.GeneratedSources),
            static s => s.HintName.Contains("__RaskDesignTimeFactory.Shop.", StringComparison.Ordinal));
    }

    [Fact]
    public void A_compilation_without_the_server_host_gets_none()
    {
        var source = """
            namespace Shop
            {
                public sealed class ShopDb(Microsoft.EntityFrameworkCore.DbContextOptions<ShopDb> options)
                    : Microsoft.EntityFrameworkCore.DbContext(options);
            }
            """;

        var run = GeneratorHarness.Run(source, new DesignTimeFactoryGenerator(), "Rask.Data", "Microsoft.EntityFrameworkCore");

        Assert.Empty(run.RunResult.Results.SelectMany(static r => r.GeneratedSources));
    }

    private const string ShopDb = """
        namespace Shop
        {
            public sealed class ShopDb(Microsoft.EntityFrameworkCore.DbContextOptions<ShopDb> options)
                : Microsoft.EntityFrameworkCore.DbContext(options);
        }

        """;

    private const string AddsRask = "global::Rask.Server.RaskEndpointExtensions.AddRask(services, culture: ";

    [Fact]
    public void A_hand_wired_app_s_zone_reaches_dotnet_ef_from_its_AddRask_call_not_from_the_machine()
    {
        var source = ShopDb + """
            namespace Shop
            {
                using Rask.Server;

                public static class Wiring
                {
                    public static void Wire(Microsoft.Extensions.DependencyInjection.IServiceCollection services) =>
                        services.AddRask(culture: Rask.Values.Culture.Hu, timeZone: "Europe/Budapest");
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(AddsRask + "global::Rask.Values.Culture.Of(\"hu\"), timeZone: \"Europe/Budapest\", storedTimes: null);", run.GeneratedSource("__RaskDesignTimeFactory.Shop.ShopDb"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("EnGB", "en-GB")]
    [InlineData("ZhHantTW", "zh-Hant-TW")]
    [InlineData("Es419", "es-419")]
    [InlineData("CaESValencia", "ca-ES-valencia")]
    [InlineData("SrLatn", "sr-Latn")]
    public void A_culture_member_reaches_dotnet_ef_as_the_tag_it_names(string member, string tag)
    {
        var source = ShopDb + $$"""
            namespace Shop
            {
                using Rask.Server;

                public static class Wiring
                {
                    public static void Wire(Microsoft.Extensions.DependencyInjection.IServiceCollection services) =>
                        services.AddRask(culture: Rask.Values.Culture.{{member}});
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(AddsRask + "global::Rask.Values.Culture.Of(\"" + tag + "\"),", run.GeneratedSource("__RaskDesignTimeFactory.Shop.ShopDb"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_culture_member_whose_name_is_no_tag_leaves_the_language_to_the_configuration()
    {
        var source = ShopDb + """
            namespace Shop
            {
                using Rask.Server;

                public static class Wiring
                {
                    public static void Wire(Microsoft.Extensions.DependencyInjection.IServiceCollection services) =>
                        services.AddRask(culture: Rask.Values.Culture.BADLY);
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(AddsRask + "null,", run.GeneratedSource("__RaskDesignTimeFactory.Shop.ShopDb"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_hand_wired_app_s_zone_reaches_dotnet_ef_from_the_builder_s_AddRask_call()
    {
        var source = ShopDb + """
            namespace Shop
            {
                using Rask.Server;

                public static class Wiring
                {
                    public static void Wire(Microsoft.AspNetCore.Builder.WebApplicationBuilder builder) =>
                        builder.AddRask(culture: Rask.Values.Culture.Hu, timeZone: "Europe/Budapest");
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(AddsRask + "global::Rask.Values.Culture.Of(\"hu\"), timeZone: \"Europe/Budapest\", storedTimes: null);", run.GeneratedSource("__RaskDesignTimeFactory.Shop.ShopDb"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_RaskApp_s_zone_reaches_dotnet_ef_from_its_TimeZone_setting()
    {
        var source = ShopDb + """
            namespace Shop
            {
                public static class Wiring
                {
                    public static System.Action<Rask.RaskAppOptions> Configure => c => c.TimeZone = "Europe/Budapest";
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(AddsRask + "null, timeZone: \"Europe/Budapest\", storedTimes: null);", run.GeneratedSource("__RaskDesignTimeFactory.Shop.ShopDb"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("services.AddRask(culture: Rask.Values.Culture.Hu)")]
    [InlineData("services.AddRask(timeZone: System.Environment.GetEnvironmentVariable(\"ZONE\"))")]
    [InlineData("services.AddRask(timeZone: \"Europe/Budapest\").AddRask(timeZone: \"Europe/London\")")]
    public void An_app_naming_no_one_zone_the_code_says_has_AddRask_read_it_from_its_configuration_not_guessed(string call)
    {
        var source = ShopDb + """
            namespace Shop
            {
                using Rask.Server;

                public static class Wiring
                {
                    public static void Wire(Microsoft.Extensions.DependencyInjection.IServiceCollection services) =>
                        CALL;
                }
            }
            """.Replace("CALL", call, StringComparison.Ordinal);

        var run = Run(source);

        Assert.Empty(run.GeneratedCompileErrors());
        var factory = run.GeneratedSource("__RaskDesignTimeFactory.Shop.ShopDb");
        Assert.Contains("timeZone: null, storedTimes: null);", factory, StringComparison.Ordinal);
    }

    [Fact]
    public void A_hand_wired_app_keeping_the_wall_clock_tells_dotnet_ef_so_beside_its_zone()
    {
        var source = ShopDb + """
            namespace Shop
            {
                using Rask.Server;

                public static class Wiring
                {
                    public static void Wire(Microsoft.Extensions.DependencyInjection.IServiceCollection services) =>
                        services.AddRask(timeZone: "Europe/Budapest", storedTimes: Rask.StoredTimes.Local);
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(
            "timeZone: \"Europe/Budapest\", storedTimes: global::Rask.StoredTimes.Local);",
            run.GeneratedSource("__RaskDesignTimeFactory.Shop.ShopDb"),
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_RaskApp_keeping_the_wall_clock_tells_dotnet_ef_so_from_its_StoredTimes_setting()
    {
        var source = ShopDb + """
            namespace Shop
            {
                public static class Wiring
                {
                    public static System.Action<Rask.RaskAppOptions> Configure => c =>
                    {
                        c.TimeZone = "Europe/Budapest";
                        c.StoredTimes = Rask.StoredTimes.Local;
                    };
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(
            "timeZone: \"Europe/Budapest\", storedTimes: global::Rask.StoredTimes.Local);",
            run.GeneratedSource("__RaskDesignTimeFactory.Shop.ShopDb"),
            StringComparison.Ordinal);
    }

    [Fact]
    public void An_app_storing_UTC_tells_dotnet_ef_so()
    {
        var source = ShopDb + """
            namespace Shop
            {
                using Rask.Server;

                public static class Wiring
                {
                    public static void Wire(Microsoft.Extensions.DependencyInjection.IServiceCollection services) =>
                        services.AddRask(timeZone: "Europe/Budapest", storedTimes: Rask.StoredTimes.Utc);
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(
            "timeZone: \"Europe/Budapest\", storedTimes: global::Rask.StoredTimes.Utc);",
            run.GeneratedSource("__RaskDesignTimeFactory.Shop.ShopDb"),
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_StoredTimes_only_the_running_app_can_evaluate_stops_dotnet_ef_rather_than_guessing()
    {
        var source = ShopDb + """
            namespace Shop
            {
                using Rask.Server;

                public static class Wiring
                {
                    public static void Wire(Microsoft.Extensions.DependencyInjection.IServiceCollection services, Rask.StoredTimes stored) =>
                        services.AddRask(timeZone: "Europe/Budapest", storedTimes: stored);
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratedCompileErrors());
        var factory = run.GeneratedSource("__RaskDesignTimeFactory.Shop.ShopDb");
        Assert.Contains("throw new global::System.InvalidOperationException(", factory, StringComparison.Ordinal);
        Assert.DoesNotContain("UseRaskDatabase(", factory, StringComparison.Ordinal);
    }

    [Fact]
    public void An_app_keeping_the_wall_clock_writes_it_into_its_assembly_for_its_tests()
    {
        var source = """
            namespace Shop
            {
                public static class Wiring
                {
                    public static System.Action<Rask.RaskAppOptions> Configure => c =>
                    {
                        c.TimeZone = "Europe/Budapest";
                        c.StoredTimes = Rask.StoredTimes.Local;
                    };
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratedCompileErrors());
        var clock = run.GeneratedSource("__RaskAppSettings");
        Assert.Contains("AssemblyMetadata(\"Rask:TimeZone\", \"Europe/Budapest\")", clock, StringComparison.Ordinal);
        Assert.Contains("AssemblyMetadata(\"Rask:StoredTimes\", \"Local\")", clock, StringComparison.Ordinal);
    }

    [Fact]
    public void An_app_choosing_its_clock_by_expression_writes_only_what_its_code_names_as_constants()
    {
        var source = """
            namespace Shop
            {
                using Rask.Server;

                public static class Wiring
                {
                    public static void Wire(Microsoft.Extensions.DependencyInjection.IServiceCollection services, Rask.StoredTimes stored) =>
                        services.AddRask(timeZone: "Europe/Budapest", storedTimes: stored);
                }
            }
            """;

        var run = Run(source);

        var clock = run.GeneratedSource("__RaskAppSettings");
        Assert.Contains("AssemblyMetadata(\"Rask:TimeZone\", \"Europe/Budapest\")", clock, StringComparison.Ordinal);
        Assert.DoesNotContain("Rask:StoredTimes", clock, StringComparison.Ordinal);
    }

    [Fact]
    public void An_app_whose_code_names_no_clock_writes_none_into_its_assembly()
    {
        var run = Run(ShopDb);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(
            run.RunResult.Results.SelectMany(static r => r.GeneratedSources),
            static s => s.HintName.Contains("__RaskAppSettings", StringComparison.Ordinal));
    }

    [Fact]
    public void A_hand_wired_app_s_language_reaches_dotnet_ef_from_its_AddRask_call()
    {
        var source = ShopDb + """
            namespace Shop
            {
                using Rask.Server;

                public static class Wiring
                {
                    public static void Wire(Microsoft.Extensions.DependencyInjection.IServiceCollection services) =>
                        services.AddRask(culture: Rask.Values.Culture.Hu);
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(AddsRask + "global::Rask.Values.Culture.Of(\"hu\"), timeZone: null, storedTimes: null);", run.GeneratedSource("__RaskDesignTimeFactory.Shop.ShopDb"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_RaskApp_s_language_reaching_dotnet_ef_is_the_first_it_lists()
    {
        var source = ShopDb + """
            namespace Shop
            {
                public static class Wiring
                {
                    public static System.Action<Rask.RaskAppOptions> Configure => c =>
                    {
                        c.Cultures.Add(Rask.Values.Culture.Hu);
                        c.Cultures.Add(Rask.Values.Culture.En);
                    };
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(AddsRask + "global::Rask.Values.Culture.Of(\"hu\"), timeZone: null", run.GeneratedSource("__RaskDesignTimeFactory.Shop.ShopDb"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("services.AddRask()")]
    [InlineData("services.AddRask(culture: Rask.Values.Culture.Of(System.Environment.GetEnvironmentVariable(\"LANGUAGE\")!))")]
    [InlineData("services.AddRask(culture: Rask.Values.Culture.Hu).AddRask(culture: Rask.Values.Culture.De)")]
    public void An_app_naming_no_one_language_the_code_says_has_AddRask_read_it_from_its_configuration(string call)
    {
        var source = ShopDb + """
            namespace Shop
            {
                using Rask.Server;

                public static class Wiring
                {
                    public static void Wire(Microsoft.Extensions.DependencyInjection.IServiceCollection services) =>
                        CALL;
                }
            }
            """.Replace("CALL", call, StringComparison.Ordinal);

        var run = Run(source);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(AddsRask + "null, timeZone: null, storedTimes: null);", run.GeneratedSource("__RaskDesignTimeFactory.Shop.ShopDb"), StringComparison.Ordinal);
    }

    [Fact]
    public void An_app_naming_its_language_in_code_writes_it_into_its_assembly_for_its_tests()
    {
        var source = """
            namespace Shop
            {
                using Rask.Server;

                public static class Wiring
                {
                    public static void Wire(Microsoft.Extensions.DependencyInjection.IServiceCollection services) =>
                        services.AddRask(culture: Rask.Values.Culture.Hu);
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratedCompileErrors());
        var settings = run.GeneratedSource("__RaskAppSettings");
        Assert.Contains("AssemblyMetadata(\"Rask:Culture\", \"hu\")", settings, StringComparison.Ordinal);
        Assert.DoesNotContain("Rask:TimeZone", settings, StringComparison.Ordinal);
    }
}
