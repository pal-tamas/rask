using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Generators.Tests;

// What the factory generator registers for the app: its own concrete classes a page or a component asks for in its
// constructor, and what those ask for in turn — and what it leaves alone, so nothing changes meaning. The emitted list
// is read here as text; AppServicesRuntimeTests loads it and resolves through it.
public sealed class AppServicesGeneratorTests
{
    private const string Hint = "__RaskAppServices.g.cs";

    [Fact]
    public void A_page_s_own_class_is_registered_scoped()
    {
        var source = Page("OpsStats stats") + "public sealed class OpsStats { }";

        var run = BuilderGeneratorHarness.Run(source);

        Assert.Contains(Registered("Shop.OpsStats"), run.Source(Hint), StringComparison.Ordinal);
        Assert.Contains("[global::System.Runtime.CompilerServices.ModuleInitializer]", run.Source(Hint), StringComparison.Ordinal);
        Assert.Contains("global::Rask.Core.AppServiceRegistry.Replace(typeof(__RaskAppServices)", run.Source(Hint), StringComparison.Ordinal);
    }

    [Fact]
    public void A_component_s_own_class_is_registered_as_a_page_s_is()
    {
        var source = """
                     using Rask.Core;
                     namespace Shop;
                     public sealed class StockLevels { }
                     public sealed partial class StockBadge(StockLevels levels) : Component
                     {
                         protected override Component? Render() => null;
                     }
                     """;

        var run = BuilderGeneratorHarness.Run(source);

        Assert.Contains(Registered("Shop.StockLevels"), run.Source(Hint), StringComparison.Ordinal);
    }

    [Fact]
    public void What_a_registered_class_asks_for_is_registered_too()
    {
        var source = Page("OpsStats stats") + """
                                              public sealed class OpsStats(OpsClock clock, OpsLog log) { }
                                              public sealed class OpsClock(OpsLog log) { }
                                              internal sealed class OpsLog { }
                                              """;

        var run = BuilderGeneratorHarness.Run(source);

        var emitted = run.Source(Hint);
        Assert.Contains(Registered("Shop.OpsStats"), emitted, StringComparison.Ordinal);
        Assert.Contains(Registered("Shop.OpsClock"), emitted, StringComparison.Ordinal);
        Assert.Single(emitted.Split('\n'), static l => l.Contains(Registered("Shop.OpsLog"), StringComparison.Ordinal));
    }

    [Fact]
    public void Two_classes_that_ask_for_each_other_are_RASK371_naming_both()
    {
        var source = Page("Hen hen") + """
                                       public sealed class Hen(Egg egg) { }
                                       public sealed class Egg(Hen hen) { }
                                       """;

        var run = BuilderGeneratorHarness.Run(source);

        var diagnostic = Assert.Single(run.WithId("RASK371"));
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal(
            "'Shop.Egg' cannot be built: its constructor's classes ask for each other (Shop.Egg -> Shop.Hen -> Shop.Egg) — "
            + "take one of them as a method argument instead, or ask for an interface registered in Program.cs",
            diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Contains(Registered("Shop.Hen"), run.Source(Hint), StringComparison.Ordinal);
    }

    [Fact]
    public void A_cycle_of_three_names_all_three_in_the_order_they_ask()
    {
        var source = Page("Alpha alpha") + """
                                           public sealed class Alpha(Beta beta) { }
                                           public sealed class Beta(Gamma gamma) { }
                                           public sealed class Gamma(Alpha alpha) { }
                                           """;

        var run = BuilderGeneratorHarness.Run(source);

        var diagnostic = Assert.Single(run.WithId("RASK371"));
        Assert.Contains("(Shop.Alpha -> Shop.Beta -> Shop.Gamma -> Shop.Alpha)",
            diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void A_class_that_asks_for_itself_is_RASK371()
    {
        var source = Page("Node node") + "public sealed class Node(Node next) { }";

        var run = BuilderGeneratorHarness.Run(source);

        var diagnostic = Assert.Single(run.WithId("RASK371"));
        Assert.Contains("(Shop.Node -> Shop.Node)", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public sealed class Hen(IEgg egg) { } public interface IEgg { } public sealed class Egg(Hen hen) : IEgg { }"
                + " public static class Coop { public static void Add(Microsoft.Extensions.DependencyInjection.IServiceCollection s) =>"
                + " Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddScoped<IEgg, Egg>(s); }")]
    [InlineData("public sealed class Hen(Egg egg) { } public sealed class Egg(Hen hen) { }"
                + " public static class Coop { public static void Add(Microsoft.Extensions.DependencyInjection.IServiceCollection s) =>"
                + " Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddScoped<Egg>(s, _ => new Egg(null!)); }")]
    [InlineData("public sealed class Hen(Egg egg) { } public sealed class Egg { public Egg() { } public Egg(Hen hen) { } }")]
    [InlineData("public sealed class Hen(Egg egg) { } public sealed class Egg(Hen? hen = null) { }")]
    public void A_cycle_an_interface_a_registration_or_a_choice_of_constructors_breaks_is_not_reported(string declarations)
    {
        var source = Page("Hen hen") + declarations;

        var run = BuilderGeneratorHarness.Run(source);

        Assert.Empty(run.WithId("RASK371"));
    }

    [Fact]
    public void Two_cycles_are_two_errors()
    {
        var source = Page("Hen hen, Alpha alpha") + """
                                                    public sealed class Hen(Egg egg) { }
                                                    public sealed class Egg(Hen hen) { }
                                                    public sealed class Alpha(Beta beta) { }
                                                    public sealed class Beta(Alpha alpha) { }
                                                    """;

        var run = BuilderGeneratorHarness.Run(source);

        Assert.Equal(2, run.WithId("RASK371").Count());
    }

    [Fact]
    public void A_class_asked_for_by_two_components_is_registered_once()
    {
        var source = Page("OpsStats stats") + """
                                              public sealed class OpsStats { }
                                              public sealed partial class OpsBadge(OpsStats stats) : Component
                                              {
                                                  protected override Component? Render() => null;
                                              }
                                              """;

        var run = BuilderGeneratorHarness.Run(source);

        Assert.Single(run.Source(Hint).Split('\n'), static l => l.Contains(Registered("Shop.OpsStats"), StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("OpsRow row", "public sealed record OpsRow(int Count);")]
    [InlineData("OpsCount count", "public readonly struct OpsCount { }")]
    [InlineData("OpsBox<int> box", "public sealed class OpsBox<T> { }")]
    [InlineData("OpsFailure failure", "public sealed class OpsFailure : System.Exception { }")]
    [InlineData("OpsPaths paths", "public sealed class OpsPaths : Rask.Core.Live.IPrerenderPaths { public System.Collections.Generic.IEnumerable<string> Paths() => []; }")]
    [InlineData("OpsNoCtor none", "public sealed class OpsNoCtor { private OpsNoCtor() { } }")]
    [InlineData("Rask.Core.Routing.RouteState route", "")]
    [InlineData("System.Text.StringBuilder text", "")]
    [InlineData("[Microsoft.Extensions.DependencyInjection.FromKeyedServices(\"a\")] OpsKeyed keyed", "public sealed class OpsKeyed { }")]
    [InlineData("OpsOptional? optional = null", "public sealed class OpsOptional { }")]
    public void What_is_not_the_app_s_own_service_class_is_left_alone(string parameter, string declaration)
    {
        var source = Page(parameter) + declaration;

        var run = BuilderGeneratorHarness.Run(source);

        Assert.DoesNotContain(run.Sources, static s => s.HintName.Contains(Hint, StringComparison.Ordinal));
        Assert.Empty(run.WithId("RASK367"));
    }

    [Fact]
    public void A_private_nested_class_is_out_of_the_generated_code_s_reach()
    {
        var source = """
                     using Rask.Core;
                     namespace Shop;
                     public sealed partial class OpsPage : Component
                     {
                         public OpsPage(Hidden hidden) { }
                         private sealed class Hidden { }
                         protected override Component? Render() => null;
                     }
                     """;

        var run = BuilderGeneratorHarness.Run(source);

        Assert.DoesNotContain(run.Sources, static s => s.HintName.Contains(Hint, StringComparison.Ordinal));
    }

    [Fact]
    public void A_class_nothing_renders_registers_nothing()
    {
        var source = """
                     namespace Shop;
                     public sealed class OpsStats(OpsClock clock) { }
                     public sealed class OpsClock { }
                     """;

        var run = BuilderGeneratorHarness.Run(source);

        Assert.DoesNotContain(run.Sources, static s => s.HintName.Contains(Hint, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("public interface IOpsSource { }", "interface")]
    [InlineData("public abstract class IOpsSource { }", "abstract class")]
    public void The_app_s_own_interface_nothing_registers_is_RASK367(string declaration, string kind)
    {
        var source = Page("IOpsSource source") + declaration;

        var run = BuilderGeneratorHarness.Run(source);

        var diagnostic = Assert.Single(run.WithId("RASK367"));
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Equal(
            $"'Shop.OpsPage' asks for 'Shop.IOpsSource', an {kind} of the app that nothing registers, so Rask cannot build it — "
            + "add app.Services.AddScoped<Shop.IOpsSource, YourImplementation>() to Program.cs",
            diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("source", source.Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length));
    }

    [Fact]
    public void An_interface_a_registered_class_asks_for_is_reported_where_it_asks()
    {
        var source = Page("OpsStats stats") + """
                                              public sealed class OpsStats(IOpsSource source) { }
                                              public interface IOpsSource { }
                                              """;

        var run = BuilderGeneratorHarness.Run(source);

        var diagnostic = Assert.Single(run.WithId("RASK367"));
        Assert.StartsWith("'Shop.OpsStats' asks for 'Shop.IOpsSource'", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("services.AddScoped<IOpsSource, OpsSource>();")]
    [InlineData("services.AddSingleton<IOpsSource>(new OpsSource());")]
    [InlineData("services.TryAdd(ServiceDescriptor.Transient(typeof(IOpsSource), typeof(OpsSource)));")]
    [InlineData("services.AddScoped(typeof(IOpsSource), typeof(OpsSource));")]
    public void An_interface_the_app_registers_is_not_reported(string registration)
    {
        var source = Page("IOpsSource source") + $$"""
                                                   public interface IOpsSource { }
                                                   public sealed class OpsSource : IOpsSource { }
                                                   public static class OpsServices
                                                   {
                                                       public static void Add(Microsoft.Extensions.DependencyInjection.IServiceCollection services)
                                                       {
                                                           {{registration}}
                                                       }
                                                   }
                                                   """;

        var run = BuilderGeneratorHarness.Run("using Microsoft.Extensions.DependencyInjection;\nusing Microsoft.Extensions.DependencyInjection.Extensions;\n" + source);

        Assert.Empty(run.WithId("RASK367"));
    }

    [Fact]
    public void A_framework_or_package_interface_is_never_reported()
    {
        var source = Page("System.IFormatProvider format, Rask.Core.Authentication.IUserProvider users");

        var run = BuilderGeneratorHarness.Run(source);

        Assert.Empty(run.WithId("RASK367"));
    }

    [Fact]
    public void A_project_that_turns_it_off_registers_and_reports_nothing()
    {
        var source = Page("OpsStats stats, IOpsSource source") + """
                                                                 public sealed class OpsStats { }
                                                                 public interface IOpsSource { }
                                                                 """;

        var run = GeneratorDriverFixture.Run([("OpsPage.cs", source)], [new ComponentFactoryGenerator()], null, new Off());

        Assert.DoesNotContain(run.RunResult.Results.SelectMany(static r => r.GeneratedSources), static s => s.HintName.Contains(Hint, StringComparison.Ordinal));
        Assert.DoesNotContain(run.RunResult.Diagnostics, static d => d.Id == "RASK367");
    }

    // A routed page asking for `parameters`, in namespace Shop, with the rest of the file to follow.
    private static string Page(string parameters) =>
        $$"""
          using Rask.Core;
          namespace Shop;
          [Rask.Core.Routing.Route("/ops")]
          public sealed partial class OpsPage({{parameters}}) : Component
          {
              protected override Component? Render() => null;
          }

          """;

    private static string Registered(string type) =>
        "ServiceCollectionDescriptorExtensions.TryAddScoped<global::" + type + ">(services);";

    // RaskAppServices=false, as Rask's own shipped libraries set it.
    private sealed class Off : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Options();

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => GlobalOptions;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => GlobalOptions;

        private sealed class Options : AnalyzerConfigOptions
        {
            public override bool TryGetValue(string key, out string value)
            {
                value = key == "build_property.RaskAppServices" ? "false" : string.Empty;
                return value.Length > 0;
            }
        }
    }
}
