using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;

namespace Rask.Generators.Tests;

// The generated list loaded and resolved through: an app compiled with the factory generator, its module initializer
// run, AppServiceRegistry applied to a container, and the page built the way the router builds one
// (ActivatorUtilities, RoutePageInstances). The failure cases live here rather than in a host's test assembly: a class
// that cannot be built, registered for real, would fail every Development host of that assembly at startup — which is
// exactly what it does to an app.
//
// The registry is process-wide, so each test takes its group out again when it is done; the tests of one class run one
// after another.
public sealed class AppServicesRuntimeTests
{
    [Fact]
    public void A_page_is_built_with_its_own_class_and_what_that_asks_for()
    {
        using var app = LoadedApp.Of("""
                                     public sealed class OpsClock { }
                                     public sealed class OpsStats(OpsClock clock) { public OpsClock Clock => clock; }
                                     public sealed partial class OpsPage(OpsStats stats) : Component
                                     {
                                         public OpsStats Stats => stats;
                                         protected override Component? Render() => null;
                                     }
                                     """);
        using var services = app.Services().BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        using var scope = services.CreateScope();

        var page = app.Build("Shop.OpsPage", scope.ServiceProvider);

        var stats = page.GetType().GetProperty("Stats")!.GetValue(page)!;
        Assert.Equal("Shop.OpsStats", stats.GetType().FullName);
        Assert.Equal("Shop.OpsClock", stats.GetType().GetProperty("Clock")!.GetValue(stats)!.GetType().FullName);
    }

    [Fact]
    public void The_class_is_one_per_scope()
    {
        using var app = LoadedApp.Of("""
                                     public sealed class OpsStats { }
                                     public sealed partial class OpsPage(OpsStats stats) : Component
                                     {
                                         public OpsStats Stats => stats;
                                         protected override Component? Render() => null;
                                     }
                                     """);
        using var services = app.Services().BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var session = services.CreateScope();
        using var other = services.CreateScope();

        var first = app.Build("Shop.OpsPage", session.ServiceProvider);
        var second = app.Build("Shop.OpsPage", session.ServiceProvider);
        var elsewhere = app.Build("Shop.OpsPage", other.ServiceProvider);

        var stats = static (object page) => page.GetType().GetProperty("Stats")!.GetValue(page);
        Assert.Same(stats(first), stats(second));
        Assert.NotSame(stats(first), stats(elsewhere));
        Assert.Equal(ServiceLifetime.Scoped, Assert.Single(app.Services(), static d => d.ServiceType.FullName == "Shop.OpsStats").Lifetime);
    }

    [Fact]
    public void Running_the_initializer_again_registers_each_class_once()
    {
        using var app = LoadedApp.Of("""
                                     public sealed class OpsStats { }
                                     public sealed partial class OpsPage(OpsStats stats) : Component
                                     {
                                         protected override Component? Render() => null;
                                     }
                                     """);

        app.RunInitializerAgain();
        var services = app.Services();

        Assert.Single(services, static d => d.ServiceType.FullName == "Shop.OpsStats");
    }

    [Fact]
    public void A_missing_dependency_names_the_class_and_what_it_lacks()
    {
        using var app = LoadedApp.Of("""
                                     public sealed record OpsSetting(string Value);
                                     public sealed class OpsStats(OpsSetting setting) { }
                                     public sealed partial class OpsPage(OpsStats stats) : Component
                                     {
                                         protected override Component? Render() => null;
                                     }
                                     """);
        using var services = app.Services().BuildServiceProvider();
        using var scope = services.CreateScope();

        var built = Record.Exception(() => app.Build("Shop.OpsPage", scope.ServiceProvider));
        var validated = Record.Exception(() => app.Services().BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true }));

        Assert.IsType<InvalidOperationException>(built);
        Assert.Contains("Shop.OpsSetting", built.Message, StringComparison.Ordinal);
        Assert.Contains("Shop.OpsStats", built.Message, StringComparison.Ordinal);
        Assert.NotNull(validated);
        Assert.Contains("Shop.OpsSetting", validated.Message, StringComparison.Ordinal);
        Assert.Contains("Shop.OpsStats", validated.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_cycle_names_every_class_in_it()
    {
        using var app = LoadedApp.Of("""
                                     public sealed class Hen(Egg egg) { }
                                     public sealed class Egg(Hen hen) { }
                                     public sealed partial class FarmPage(Hen hen) : Component
                                     {
                                         protected override Component? Render() => null;
                                     }
                                     """);
        using var services = app.Services().BuildServiceProvider();
        using var scope = services.CreateScope();

        var built = Record.Exception(() => app.Build("Shop.FarmPage", scope.ServiceProvider));

        Assert.IsType<InvalidOperationException>(built);
        Assert.Contains("Shop.Hen", built.Message, StringComparison.Ordinal);
        Assert.Contains("Shop.Egg", built.Message, StringComparison.Ordinal);
        Assert.Contains("circular", built.Message, StringComparison.OrdinalIgnoreCase);
    }

    // One app compiled with the factory generator and loaded; disposing it takes its group out of the registry.
    private sealed class LoadedApp : IDisposable
    {
        private static readonly MethodInfo AddTo =
            typeof(AppServiceRegistry).GetMethod("AddTo", BindingFlags.NonPublic | BindingFlags.Static)!;

        private readonly Assembly _assembly;
        private readonly Type _key;

        private LoadedApp(Assembly assembly)
        {
            _assembly = assembly;
            _key = assembly.GetType("__RaskAppServices") ?? throw new InvalidOperationException("No __RaskAppServices was generated.");
            RuntimeHelpers.RunModuleConstructor(assembly.ManifestModule.ModuleHandle);
        }

        public static LoadedApp Of(string declarations)
        {
            var source = "using Rask.Core;\nnamespace Shop;\n" + declarations;
            var compilation = BuilderGeneratorHarness.Compile(source, "AppServices" + Guid.NewGuid().ToString("N"));
            using var image = new MemoryStream();
            var emitted = compilation.Emit(image);
            Assert.DoesNotContain(emitted.Diagnostics, static d => d.Severity == DiagnosticSeverity.Error);
            return new LoadedApp(Assembly.Load(image.ToArray()));
        }

        // What the registry applies, kept to this app's classes: another assembly's group in the process (this test
        // assembly's own, one a test running beside this one loaded) is not this app's to answer for.
        public ServiceCollection Services()
        {
            var services = new ServiceCollection();
            AddTo.Invoke(null, [services]);
            for (var i = services.Count - 1; i >= 0; i--)
            {
                if (services[i].ServiceType.Assembly != _assembly)
                {
                    services.RemoveAt(i);
                }
            }

            return services;
        }

        public void RunInitializerAgain() =>
            _key.GetMethod("Init", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null);

        public object Build(string type, IServiceProvider services) =>
            ActivatorUtilities.CreateInstance(services, _assembly.GetType(type)!);

        public void Dispose() => AppServiceRegistry.Replace(_key, static _ => { });
    }
}
