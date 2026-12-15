namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     What the build registers for an entity: the stamps it declares — at any accessibility — and the <c>Version</c> every
///     aggregate has, no marker interface asked for either.
/// </summary>
public class TraitRegistrationGeneratorTests
{
    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            source, new ModelRegistryGenerator(), "Rask.Data", "Rask.Cqrs", "Microsoft.EntityFrameworkCore");

    [Fact]
    public void An_aggregate_that_declares_its_stamps_is_registered_with_them_and_its_version()
    {
        var run = Run("""
            using System;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public sealed class Order : Aggregate<Guid>
            {
                public Timestamp CreatedAt { get; }
                public Timestamp UpdatedAt { get; }
                public new void Delete() => base.Delete();
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());

        var conventions = run.GeneratedSource("__RaskConventions");
        Assert.Contains("Declare(typeof(global::Shop.Order), (global::Rask.Data.TraitSet)39)", conventions, StringComparison.Ordinal);
    }

    [Fact]
    public void An_archivable_aggregate_is_registered_with_its_stamps_its_version_and_its_archive()
    {
        var run = Run("""
            using System;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public sealed class Order : Aggregate<Guid>
            {
                public Timestamp CreatedAt { get; }
                public Timestamp UpdatedAt { get; }
                public Timestamp? ArchivedAt { get; }
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());

        var conventions = run.GeneratedSource("__RaskConventions");
        Assert.Contains("Declare(typeof(global::Shop.Order), (global::Rask.Data.TraitSet)1031)", conventions, StringComparison.Ordinal);
    }

    [Fact]
    public void An_aggregate_that_declares_nothing_is_registered_with_its_version_alone()
    {
        var run = Run("""
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Order : Aggregate<Guid>
            {
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());

        var conventions = run.GeneratedSource("__RaskConventions");
        Assert.Contains("Declare(typeof(global::Shop.Order), (global::Rask.Data.TraitSet)4)", conventions, StringComparison.Ordinal);
    }

    [Fact]
    public void A_private_or_protected_stamp_is_registered_like_a_public_one()
    {
        var run = Run("""
            using System;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public class Order : Aggregate<Guid>
            {
                private Timestamp CreatedAt { get; }
                protected Timestamp UpdatedAt { get; }
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());

        var conventions = run.GeneratedSource("__RaskConventions");
        Assert.Contains("Declare(typeof(global::Shop.Order), (global::Rask.Data.TraitSet)7)", conventions, StringComparison.Ordinal);
    }

    [Fact]
    public void A_stamp_of_another_type_or_name_is_no_stamp()
    {
        var run = Run("""
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Order : Aggregate<Guid>
            {
                public string CreatedAt { get; private set; } = "";
                public DateTimeOffset UpdatedAt { get; private set; }
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());

        var conventions = run.GeneratedSource("__RaskConventions");
        Assert.Contains("Declare(typeof(global::Shop.Order), (global::Rask.Data.TraitSet)4)", conventions, StringComparison.Ordinal);
    }
}
