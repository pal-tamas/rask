namespace Rask.Batteries.Generators.Tests;

/// <summary>
/// What a save asks of an aggregate, as the generator registers it: the attributes on its properties, its
/// <c>Saving()</c>, <c>Creating()</c>, <c>Updating(changed)</c> and <c>Deleting()</c> overrides, and nothing for an entity that overrides none.
/// </summary>
public class DomainRulesGeneratorTests
{
    [Fact]
    public void Each_hook_override_is_registered_through_the_base_and_compiles()
    {
        var run = Run("""
            using System.Collections.Generic;
            using System.ComponentModel.DataAnnotations;
            using Rask.Data;
            using Rask.Values;

            namespace Shop
            {
                public sealed class Order : Aggregate<System.Guid>, IDeletable
                {
                    [Required, StringLength(200)] public string Title { get; private set; } = "";

                    protected override async IAsyncEnumerable<Problem> Saving() { yield break; }

                    protected override async IAsyncEnumerable<Problem> Creating() { yield break; }

                    protected override async IAsyncEnumerable<Problem> Updating(Changes changed)
                    {
                        if (changed.Has(() => Title)) yield return Problem.Whole("Was " + changed.Was(() => Title));
                    }

                    protected override async IAsyncEnumerable<Problem> Deleting()
                    {
                        await System.Threading.Tasks.Task.Yield();
                        yield break;
                    }
                }
            }
            """);

        var generated = run.GeneratedSource("__RaskDomainRules");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("new global::Rask.Data.CheckedProperty(\"Title\", static () => \"Title\", null, new global::System.ComponentModel.DataAnnotations.RequiredAttribute(), new global::System.ComponentModel.DataAnnotations.StringLengthAttribute(200))", generated, StringComparison.Ordinal);
        Assert.Contains("static (global::Shop.Order entity) => global::Rask.Data.GeneratedDomainRules.SavingOf(entity)", generated, StringComparison.Ordinal);
        Assert.Contains("static (global::Shop.Order entity) => global::Rask.Data.GeneratedDomainRules.CreatingOf(entity)", generated, StringComparison.Ordinal);
        Assert.Contains("static (global::Shop.Order entity, global::Rask.Data.Changes changed) => global::Rask.Data.GeneratedDomainRules.UpdatingOf(entity, changed)", generated, StringComparison.Ordinal);
        Assert.Contains("static (global::Shop.Order entity) => global::Rask.Data.GeneratedDomainRules.DeletingOf(entity)", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("UnsafeAccessor", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_Deleting_hook_of_conditions_alone_is_registered_as_asked_in_SQL()
    {
        var run = Run("""
            using System.Collections.Generic;
            using Rask.Data;
            using Rask.Values;

            namespace Shop
            {
                public sealed class Order : Aggregate<System.Guid>, IDeletable
                {
                    public const string Held = "Held.";
                    public bool Filed { get; private set; }
                    public int Lines { get; private set; }

                    protected override async IAsyncEnumerable<Problem> Deleting()
                    {
                        yield return Problem.When(() => Filed, Held);
                        yield return Problem.When(() => Lines > 3, "Too many " + nameof(Lines) + ".");
                    }
                }
            }
            """);

        var generated = run.GeneratedSource("__RaskDomainRules");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("global::Rask.Data.GeneratedDomainRules.QueryShapedDeletionRules<global::Shop.Order>();", generated, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("if (Filed) yield return Problem.Whole(\"Held.\");")]
    [InlineData("await System.Threading.Tasks.Task.Yield(); yield return Problem.When(() => Filed, \"Held.\");")]
    [InlineData("yield return Problem.When(() => Filed, Name);")]
    [InlineData("yield return Problem.When(() => Filed, $\"{this.Name} is held.\");")]
    [InlineData("yield return Problem.Whole(\"Never.\");")]
    public void A_Deleting_hook_of_more_than_conditions_is_asked_of_each_row(string body)
    {
        var run = Run($$"""
            using System.Collections.Generic;
            using Rask.Data;
            using Rask.Values;

            namespace Shop
            {
                public sealed class Order : Aggregate<System.Guid>, IDeletable
                {
                    public bool Filed { get; private set; }
                    public string Name { get; private set; } = "";

                    protected override async IAsyncEnumerable<Problem> Deleting()
                    {
                        {{body}}
                    }
                }
            }
            """);

        var generated = run.GeneratedSource("__RaskDomainRules");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("DeletingOf(entity)", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("QueryShapedDeletionRules", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_Validate_method_is_no_rule_a_save_asks()
    {
        var run = Run("""
            using System.Collections.Generic;
            using Rask.Data;
            using Rask.Values;

            namespace Shop
            {
                public sealed class Order : Aggregate<System.Guid>
                {
                    public string Title { get; private set; } = "";

                    public bool Validate() => true;
                }
            }
            """);

        var generated = run.RunResult.Results.SelectMany(static r => r.GeneratedSources);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(generated, static s => s.HintName.Contains("__RaskDomainRules", StringComparison.Ordinal));
    }

    [Fact]
    public void A_value_object_of_one_value_is_checked_by_the_value_it_holds()
    {
        var run = Run("""
            using System.ComponentModel.DataAnnotations;
            using Rask.Data;
            using Rask.Values;

            namespace Shop
            {
                public sealed record Code(string Value);

                public sealed class Order : Aggregate<System.Guid>
                {
                    [MaxLength(5)] public Code Code { get; private set; } = new("A");
                }
            }
            """);

        var generated = run.GeneratedSource("__RaskDomainRules");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("static held => held is global::Shop.Code value ? (object?)value.Value : null", generated, StringComparison.Ordinal);
    }

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            source,
            [new DomainRulesGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Cqrs", "Microsoft.EntityFrameworkCore");
}
