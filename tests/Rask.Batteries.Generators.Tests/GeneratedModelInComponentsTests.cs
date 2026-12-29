using Rask.Generators;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
/// A component whose props are typed as a Rask.Data entity's generated read face, driven through the read-face,
/// component-factory and routes generators in ONE run.
/// </summary>
/// <remarks>
/// To the factory generator <c>CompanyRead</c> is an unresolved error type, which displays as the bare name the
/// author wrote; only a compilation holding all three outputs shows whether the setters the chain calls exist.
/// </remarks>
public class GeneratedModelInComponentsTests
{
    private static readonly Dictionary<string, string> BuilderSurface = new()
    {
        ["build_property.RaskBuilderSurface"] = "true",
    };

    [Fact]
    public void A_component_in_another_namespace_takes_read_face_props_by_their_full_name()
    {
        var run = GeneratorHarness.Run(
            """
            using System;
            using System.Collections.Generic;
            using Rask.Core;
            using Rask.Data;
            using Haul.Data;

            namespace Haul.Data
            {
                public sealed class Company : Aggregate<Guid>
                {
                    private Company() { }
                    public string Name { get; private set; } = "";
                }
            }

            namespace Haul.Features.Companies
            {
                public partial class CompanyRow : Component
                {
                    public CompanyRead Company { get; set; }
                    public CompanyRead? Previous { get; set; }
                    public IReadOnlyList<CompanyRead>? Others { get; set; }
                    public Callback<CompanyRead> OnRemove { get; set; }
                }
            }
            """,
            [new ReadModelGenerator(), new ComponentFactoryGenerator(), new RoutesGenerator()],
            BuilderSurface,
            "Rask.Data", "Rask.Core", "Microsoft.EntityFrameworkCore");

        Assert.Empty(run.GeneratedCompileErrors());

        var setters = run.GeneratedSource("RaskBuilderSetters");
        Assert.Contains("global::Haul.Data.CompanyRead value)", setters, StringComparison.Ordinal);
        Assert.Contains("global::Haul.Data.CompanyRead? value)", setters, StringComparison.Ordinal);
        Assert.Contains("global::System.Collections.Generic.IReadOnlyList<global::Haul.Data.CompanyRead>? value)", setters, StringComparison.Ordinal);
        Assert.Contains("global::Rask.Core.Callback<global::Haul.Data.CompanyRead>", setters, StringComparison.Ordinal);
    }
}
