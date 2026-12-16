namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     A generated entry refuses a null where the method takes none — a plain form's <c>Name!</c> left empty — as
///     required under the member of the parameter's name, never a NullReferenceException inside the aggregate; a nullable
///     parameter, a value type and a parameter with a default are handed on as they are.
/// </summary>
public class EntryNullGuardTests
{
    private const string Source = """
        using System;
        using System.Collections.Generic;
        using System.Threading.Tasks;
        using Rask.Data;
        namespace Shop
        {
            public sealed class Shelf : Aggregate<Guid>
            {
                public string Name { get; private set; } = "";
                public string? Note { get; private set; }
                public int Stars { get; private set; }
                public static Task<Shelf> Create(string name) => Create<Shelf>(() => new Shelf { Name = name });
                public void Relabel(string name, string? note, int stars, IReadOnlyList<string> tags, string label = "x") =>
                    (Name, Note, Stars) = (name, note, stars);
            }
        }
        """;

    [Fact]
    public void A_non_nullable_reference_argument_is_refused_as_required_under_its_member_and_the_rest_pass_as_they_are()
    {
        var run = GeneratorHarness.Run(
            Source,
            [new OperationGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Cqrs", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational",
            "Microsoft.AspNetCore.Authorization");

        var generated = run.GeneratedSource("Shop.Shelf.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("Relabel(global::Rask.Data.GeneratedOperations.Required(name, \"Name\"), note, stars, global::Rask.Data.GeneratedOperations.Required(tags, \"Tags\"), label)", generated, StringComparison.Ordinal);
        Assert.Contains("GeneratedOperations.Required(name, \"Name\")", generated[generated.IndexOf("Build<", StringComparison.Ordinal)..], StringComparison.Ordinal);
    }
}
