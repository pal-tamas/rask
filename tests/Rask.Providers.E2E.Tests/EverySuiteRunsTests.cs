namespace Rask.Providers.E2E.Tests;

/// <summary>A suite is written once and run by a class for each provider: one nobody named runs nowhere, and says nothing.</summary>
public sealed class EverySuiteRunsTests
{
    [Fact]
    public void Every_suite_written_for_the_providers_has_a_class_that_runs_it()
    {
        var types = typeof(EverySuiteRunsTests).Assembly.GetTypes();
        var suites = types.Where(static t => t.IsAbstract && t.GetMethods().Any(static m => m.IsDefined(typeof(FactAttribute), inherit: true))).ToList();

        var run = types.Where(static t => !t.IsAbstract).SelectMany(BasesOf).ToHashSet();
        var nowhere = suites.Where(suite => !run.Contains(suite)).Select(static suite => suite.Name);

        Assert.NotEmpty(suites);
        Assert.Empty(nowhere);
    }

    private static IEnumerable<Type> BasesOf(Type type)
    {
        for (var of = type.BaseType; of is not null; of = of.BaseType)
        {
            yield return of.IsGenericType ? of.GetGenericTypeDefinition() : of;
        }
    }
}
