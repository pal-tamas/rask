using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     F-42 + F-16: every public method of a partial aggregate gets a static entry of the same name that runs it as one
///     write, and the rule its [Authorize] says is asked by that entry.
/// </summary>
public class OperationGeneratorTests
{
    private const string Supply = """
        using System.Collections.Generic;
        using System.Threading.Tasks;
        using Microsoft.AspNetCore.Authorization;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask.Data;

        namespace Shop
        {
            public static class Roles { public const string Admin = "Admin"; }

            public sealed partial class Supply : Aggregate<System.Guid>
            {
                public string Note { get; private set; } = "";
                public int Opening { get; private set; }

                public void Change(string note, IReadOnlyList<int> parts) => Note = note + parts.Count;
                public Supply Rename(string note) { Note = note; return this; }
                public async Task Distribute(int count = 3) { await Task.Yield(); Opening = count; }
                [Authorize(Roles = Roles.Admin)]
                public void SetOpening(int opening) => Opening = opening;
                public bool IsOpen() => Opening > 0;
                public static void Configure(EntityTypeBuilder<Supply> b) => b.Operation(s => s.SetOpening);
            }
        }
        """;

    [Fact]
    public void Each_public_method_that_changes_the_aggregate_gets_an_entry_of_its_name_that_compiles()
    {
        var run = Run(Supply);

        var generated = run.GeneratedSource("Shop.Supply.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public static global::System.Threading.Tasks.Task Change(global::System.Guid id, global::Rask.Values.RowVersion version, string note, global::System.Collections.Generic.IReadOnlyList<int> parts, global::System.Threading.CancellationToken cancellationToken = default) =>", generated, StringComparison.Ordinal);
        Assert.Contains("Run<global::Shop.Supply>(\"Change\", null, id!, version, __aggregate => { __aggregate.Change(note, parts); return global::System.Threading.Tasks.Task.CompletedTask; }, cancellationToken);", generated, StringComparison.Ordinal);
        Assert.Contains("public static global::System.Threading.Tasks.Task<global::Shop.Supply> Rename(global::System.Guid id, global::Rask.Values.RowVersion version, string note,", generated, StringComparison.Ordinal);
        Assert.Contains("__aggregate => global::System.Threading.Tasks.Task.FromResult(__aggregate.Rename(note)), cancellationToken);", generated, StringComparison.Ordinal);
        Assert.Contains("Distribute(global::System.Guid id, global::Rask.Values.RowVersion version, int count = (int)3, global::System.Threading.CancellationToken", generated, StringComparison.Ordinal);
        Assert.Contains("__aggregate => __aggregate.Distribute(count), cancellationToken);", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void An_operation_of_a_versioned_aggregate_also_gets_an_entry_without_a_version_for_a_system_actor()
    {
        var run = Run(Supply);

        var generated = run.GeneratedSource("Shop.Supply.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public static global::System.Threading.Tasks.Task Change(global::System.Guid id, string note, global::System.Collections.Generic.IReadOnlyList<int> parts, global::System.Threading.CancellationToken cancellationToken = default) =>", generated, StringComparison.Ordinal);
        Assert.Contains("Run<global::Shop.Supply>(\"Change\", null, id!, null, __aggregate =>", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void An_operation_whose_first_parameter_takes_a_number_gets_an_entry_without_a_version_too()
    {
        // A version is a RowVersion, never a number, so a number first is no version an entry could mistake it for.
        var run = Run(Supply);

        var generated = run.GeneratedSource("Shop.Supply.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("Distribute(global::System.Guid id, int count", generated, StringComparison.Ordinal);
        Assert.Contains("SetOpening(global::System.Guid id, int opening", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_method_that_answers_a_question_and_the_conventions_get_no_entry()
    {
        var run = Run(Supply);

        var generated = run.GeneratedSource("Shop.Supply.Operations");

        Assert.DoesNotContain(" IsOpen(", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(" Configure(", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void The_rule_its_Authorize_says_is_asked_by_the_entry()
    {
        var run = Run(Supply);

        var generated = run.GeneratedSource("Shop.Supply.Operations");

        Assert.Contains("Run<global::Shop.Supply>(\"SetOpening\", SupplyOperations.__Rule0", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void An_aggregate_with_no_version_is_found_by_its_id_alone()
    {
        var run = Run("""
            using Rask.Data;
            namespace Shop
            {
                public sealed partial class Tag : Aggregate<int>
                {
                    public string Name { get; private set; } = "";
                    public void Rename(string name) => Name = name;
                }
            }
            """);

        var generated = run.GeneratedSource("Shop.Tag.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("Rename(int id, string name, global::System.Threading.CancellationToken cancellationToken = default)", generated, StringComparison.Ordinal);
        Assert.Contains("(\"Rename\", null, id!, null, __aggregate =>", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void An_aggregate_that_is_not_partial_gets_its_entries_as_extension_members_beside_it()
    {
        var run = Run("""
            using Rask.Data;
            namespace Shop
            {
                public sealed class Tag : Aggregate<int>
                {
                    public string Name { get; private set; } = "";
                    public void Rename(string name) => Name = name;
                }
            }
            """);

        var generated = run.GeneratedSource("Shop.Tag.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public static class TagOperations", generated, StringComparison.Ordinal);
        Assert.Contains("    extension(global::Shop.Tag)", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("partial class", generated, StringComparison.Ordinal);
    }

    private const string Crud = """
        using System;
        using System.Threading.Tasks;
        using Rask.Data;
        namespace Shop
        {
            public sealed class Supply : Aggregate<Guid>
            {
                private Supply() { }
                public string Note { get; private set; } = "";
                public static Task<Supply> Create(string note) => Create<Supply>(() => new Supply() { Id = Guid.CreateVersion7(), Note = note });
                public void Update(string note) => Note = note;
                public void Distribute(int parts) => Note += parts;

                public new void Delete() => base.Delete();
            }

            public static class Page
            {
                public static async Task Run(Guid id, Rask.Values.RowVersion version)
                {
                    Supply made = await Supply.Create("first");
                    made.Distribute(2);
                    await made.Save();
                    await Supply.Distribute(made.Id, made.Version, 1);
                    await Supply.Distribute(made, 4);
                    await Supply.Update(made, "third");
                    await Supply.Delete(made);
                    var fresh = await Supply.Create("fourth");
                    fresh.Distribute(5);
                    await fresh.Save();
                    await Supply.Update(id, version, "second");
                    await Supply.Distribute(id, version, 3);
                    await Supply.Delete(id, version);
                    var supply = await Supply.Find(id);
                    supply!.Update("in hand");
                    await supply.Save();
                }
            }
        }
        """;

    [Fact]
    public void Create_Update_Delete_and_a_step_of_its_own_are_entries_called_by_the_types_name()
    {
        var run = RunWithWrites(Crud);

        var generated = run.GeneratedSource("Shop.Supply.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public static global::System.Threading.Tasks.Task<global::Shop.Supply> Create(string note, global::System.Threading.CancellationToken cancellationToken) =>", generated, StringComparison.Ordinal);
        Assert.Contains("public static global::System.Threading.Tasks.Task Update(global::System.Guid id, global::Rask.Values.RowVersion version, string note, global::System.Threading.CancellationToken cancellationToken = default) =>", generated, StringComparison.Ordinal);
        Assert.Contains("public static global::System.Threading.Tasks.Task Delete(global::System.Guid id, global::Rask.Values.RowVersion version, global::System.Threading.CancellationToken cancellationToken = default) =>", generated, StringComparison.Ordinal);
        Assert.Contains("public static global::System.Threading.Tasks.Task Distribute(global::System.Guid id, global::Rask.Values.RowVersion version, int parts,", generated, StringComparison.Ordinal);
        Assert.Contains("public static global::System.Threading.Tasks.Task Update(global::Shop.Supply supply, string note, global::System.Threading.CancellationToken cancellationToken = default) =>", generated, StringComparison.Ordinal);
        Assert.Contains("public static global::System.Threading.Tasks.Task Delete(global::Shop.Supply supply, global::System.Threading.CancellationToken cancellationToken = default) =>", generated, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Update", "await Supply.Update(id, new Rask.Values.RowVersion(1), \"x\");")]
    [InlineData("Delete", "await Supply.Delete(id, new Rask.Values.RowVersion(1));")]
    public void Without_its_public_member_an_aggregate_has_no_entry_of_that_name_so_the_call_does_not_compile(string missing, string call)
    {
        var member = string.Equals(missing, "Update", StringComparison.Ordinal)
            ? "public new void Delete() => base.Delete();"
            : "public void Update(string note) => Note = note;";
        var run = Run($$"""
            using System;
            using System.Threading.Tasks;
            using Rask.Data;
            namespace Shop
            {
                public sealed class Supply : Aggregate<Guid>
                {
                    public string Note { get; private set; } = "";
                    {{member}}
                    public void Submit() => Note += "!";
                }

                public static class Page
                {
                    public static async Task Run(Guid id)
                    {
                        await Supply.Submit(id, new Rask.Values.RowVersion(1));
                        {{call}}
                    }
                }
            }
            """);

        var generated = run.GeneratedSource("Shop.Supply.Operations");

        Assert.Contains(" Submit(global::System.Guid id, global::Rask.Values.RowVersion version,", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(" " + missing + "(global::System.Guid id", generated, StringComparison.Ordinal);
        Assert.NotEmpty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void Several_Create_openers_are_each_an_entry_with_a_token_overload()
    {
        var run = Run("""
            using System;
            using System.Threading.Tasks;
            using Rask.Data;
            namespace Shop
            {
                public sealed class Supply : Aggregate<Guid>
                {
                    public string Note { get; private set; } = "";
                    public static Task<Supply> Create(string note) => Create<Supply>(() => new Supply() { Id = Guid.CreateVersion7(), Note = note });
                    public static Task<Supply> Create(string file, int line) => Create<Supply>(() => new Supply() { Id = Guid.CreateVersion7(), Note = file + line });
                }

                public static class Page
                {
                    public static async Task Run()
                    {
                        Supply typed = await Supply.Create("typed");
                        Supply loaded = await Supply.Create("a.csv", 3);
                        Supply other = await Supply.Create("a.csv", 4, default(System.Threading.CancellationToken));
                    }
                }
            }
            """);

        var generated = run.GeneratedSource("Shop.Supply.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("Create(string note, global::System.Threading.CancellationToken cancellationToken) =>", generated, StringComparison.Ordinal);
        Assert.Contains("Create(string file, int line, global::System.Threading.CancellationToken cancellationToken) =>", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("extern", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_form_over_overloaded_Create_entries_takes_the_first_declared_without_a_cast()
    {
        var run = RunWithForms("""
            using System;
            using Rask.Data;
            namespace Shop
            {
                public sealed record FuelFileRow(string Note);

                public sealed class Supply : Aggregate<Guid>
                {
                    public string Note { get; private set; } = "";
                    public static System.Threading.Tasks.Task<Supply> Create(string note) => Create<Supply>(() => new Supply() { Id = Guid.CreateVersion7(), Note = note });
                    public static System.Threading.Tasks.Task<Supply> Create(FuelFileRow row) => Create<Supply>(() => new Supply() { Id = Guid.CreateVersion7(), Note = row.Note });
                    public static object Open(Rask.Core.RaskSeed_Form form) => form.For(Supply.Create);
                }
            }
            """);

        var forms = run.GeneratedSource("Shop.Supply.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public sealed class SupplyCreateInput", forms, StringComparison.Ordinal);
        Assert.Contains(run.RunResult.Diagnostics, static d => d.Id == "RASK188");
    }

    [Fact]
    public void A_step_of_an_aggregate_without_an_Update_still_gets_its_entry()
    {
        var run = Run("""
            using System;
            using System.Threading.Tasks;
            using Rask.Data;
            namespace Shop
            {
                public sealed class Claim : Aggregate<Guid>
                {
                    public bool Submitted { get; private set; }
                    public void Submit() => Submitted = true;
                }

                public static class Page
                {
                    public static Task Run(Guid id, Rask.Values.RowVersion version) => Claim.Submit(id, version);
                }
            }
            """);

        var generated = run.GeneratedSource("Shop.Claim.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public static global::System.Threading.Tasks.Task Submit(global::System.Guid id, global::Rask.Values.RowVersion version, global::System.Threading.CancellationToken cancellationToken = default) =>", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(" Update(", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void An_aggregate_with_no_version_is_deleted_by_its_id_alone_beside_the_generated_write()
    {
        var run = RunWithWrites("""
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using Rask.Data;
            namespace Shop
            {
                public sealed class Tag : Aggregate<int>
                {
                    public string Name { get; private set; } = "";

                    public new void Delete() => base.Delete();
                }

                public static class Page
                {
                    public static async Task Run(int id, CancellationToken token)
                    {
                        await Tag.Delete(id);
                        await Tag.Delete(id, token);
                    }
                }
            }
            """);

        var generated = run.GeneratedSource("Shop.Tag.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public static global::System.Threading.Tasks.Task Delete(int id, global::System.Threading.CancellationToken cancellationToken) =>", generated, StringComparison.Ordinal);
        Assert.Contains("public static global::System.Threading.Tasks.Task Delete(int id) =>", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void An_operation_whose_parameter_takes_the_entrys_name_is_RASK171_and_gets_no_entry()
    {
        var run = Run("""
            using Rask.Data;
            namespace Shop
            {
                public sealed partial class Tag : Aggregate<int>
                {
                    public int Level { get; private set; }
                    public void Bump(int version) => Level = version;
                }
            }
            """);

        var diagnostic = Assert.Single(run.RunResult.Diagnostics, static d => d.Id == "RASK171");

        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Contains("'Tag.Bump' has a parameter named 'version'", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.DoesNotContain(" Bump(", run.GeneratedSource("Shop.Tag.Operations"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_reason_that_is_not_a_constant_is_RASK172_and_no_entry_is_left_without_it()
    {
        var source = """
            private static readonly string Why = "A tag bumps its board";
            public int Level { get; private set; }
            public void Bump(int level) => Level = level;
            public static void Configure(EntityTypeBuilder<Tag> b) => b.Operation(t => t.Bump, manyAggregates: Why);
            """;

        var run = Run(Tagged(source));
        var diagnostics = await Analyze(Tagged(source), new UnreadConfigurationAnalyzer());

        var diagnostic = Assert.Single(diagnostics, static d => d.Id == "RASK172");
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains("its manyAggregates reason is not a constant", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.DoesNotContain(" Bump(", run.GeneratedSource("Shop.Tag.Operations"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task How_an_operation_runs_said_outside_the_aggregates_Configure_is_RASK172()
    {
        var diagnostics = await Analyze(Tagged("""
            public int Level { get; private set; }
            public void Bump(int level) => Level = level;
            public static void Configure(EntityTypeBuilder<Tag> b) => Lock(b);
            private static void Lock(EntityTypeBuilder<Tag> b) => b.Operation(t => t.Bump, forUpdate: true);
            """), new UnreadConfigurationAnalyzer());

        var diagnostic = Assert.Single(diagnostics, static d => d.Id == "RASK172");
        Assert.Contains("it is made outside that method", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_constant_reason_in_the_aggregates_Configure_is_not_RASK172()
    {
        var diagnostics = await Analyze(Tagged("""
            public int Level { get; private set; }
            public void Bump(int level) => Level = level;
            public static void Configure(EntityTypeBuilder<Tag> b) => b.Operation(t => t.Bump, manyAggregates: "A tag bumps its board");
            """), new UnreadConfigurationAnalyzer());

        Assert.DoesNotContain(diagnostics, static d => d.Id == "RASK172");
    }

    [Fact]
    public void A_public_opener_is_its_own_entry_its_rule_told_by_its_name_and_reached_by_a_form_through_a_token_overload()
    {
        var run = Run(Tagged("""
            public int Level { get; private set; }
            [Microsoft.AspNetCore.Authorization.Authorize(Roles = "Admin")]
            public static System.Threading.Tasks.Task<Tag> Open(int level) => Create<Tag>(() => new Tag() { Id = Guid.CreateVersion7(), Level = level });
            public static Task<Tag> Later(int level) => Create<Tag>(async () => { await Task.Yield(); return new Tag { Id = Guid.CreateVersion7(), Level = level }; });
            """));

        var generated = run.GeneratedSource("Shop.Tag.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public static global::System.Threading.Tasks.Task<global::Shop.Tag> Open(int level, global::System.Threading.CancellationToken cancellationToken) =>", generated, StringComparison.Ordinal);
        Assert.Contains("global::Shop.Tag.Open(level);", generated, StringComparison.Ordinal);
        Assert.Contains("Later(int level, global::System.Threading.CancellationToken cancellationToken) =>", generated, StringComparison.Ordinal);
        Assert.Contains("[\"Open\"] = TagOperations.__Rule0,", generated, StringComparison.Ordinal);
        Assert.Contains("[\"Later\"] = [],", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("UnsafeAccessorKind.StaticMethod", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("GeneratedOperations.Build<", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void Each_operation_and_factory_gets_a_hidden_dry_run_that_compiles()
    {
        var run = Run(Tagged("""
            public int Level { get; private set; }
            public void Bump(int level) => Level = level;
            public static System.Threading.Tasks.Task<Tag> Open(int level) => Create<Tag>(() => new Tag() { Id = Guid.CreateVersion7(), Level = level });
            """));

        var generated = run.GeneratedSource("Shop.Tag.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("DryRunBump(global::System.Guid id, global::Rask.Values.RowVersion? version, int level, global::System.Threading.CancellationToken cancellationToken = default) =>", generated, StringComparison.Ordinal);
        Assert.Contains("GeneratedOperations.Try<global::Shop.Tag>(id!, version, __aggregate => { __aggregate.Bump(level); return", generated, StringComparison.Ordinal);
        Assert.Contains("GeneratedOperations.TryBuild<global::Shop.Tag>(() => global::Rask.Data.GeneratedDrafts.Unsaved(() => global::Shop.Tag.Open(level)), null, cancellationToken);", generated, StringComparison.Ordinal);
        Assert.Contains("EditorBrowsableState.Never", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void The_typed_ids_an_operation_is_handed_are_asked_by_its_entry_and_its_dry_run()
    {
        var run = Run(Tagged("""
            public int Level { get; private set; }
            public void Use(PumpId pump, PumpId? spare, System.Collections.Generic.IReadOnlyList<PumpId> pumps, System.Collections.Generic.IReadOnlyList<Reading> readings, int count) => Level = count;
            public void Bump(int level) => Level = level;
            public static System.Threading.Tasks.Task<Tag> Open(PumpId? pump) => Create<Tag>(() => new Tag() { Id = Guid.CreateVersion7() });
            }
            public readonly partial record struct PumpId(Guid Value);
            public sealed record Reading(PumpId Pump, decimal Litres, string Note);
            public sealed class Unused {
            """));

        var generated = run.GeneratedSource("Shop.Tag.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        const string Given = "new global::Rask.Data.GivenIds().One(\"Pump\", pump).One(\"Spare\", spare).Many(\"Pumps\", pumps)"
                             + ".Rows(\"Readings\", readings, static (ids, row, at) => ids.One(at + \"Pump\", row.Pump))";
        Assert.Contains("readings, count); return global::System.Threading.Tasks.Task.CompletedTask; }, " + Given + ", cancellationToken);", generated, StringComparison.Ordinal);
        Assert.Contains("GeneratedOperations.Try<global::Shop.Tag>(id!, version, __aggregate => { __aggregate.Use(", generated, StringComparison.Ordinal);
        Assert.Contains("global::Shop.Tag.Open(pump)), new global::Rask.Data.GivenIds().One(\"Pump\", pump), cancellationToken);", generated, StringComparison.Ordinal);
        Assert.Contains("__aggregate => { __aggregate.Bump(level); return global::System.Threading.Tasks.Task.CompletedTask; }, cancellationToken);", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_typed_id_is_named_by_its_parameters_Display_else_by_the_aggregate_property_it_writes()
    {
        var run = Run(Tagged("""
            [System.ComponentModel.DataAnnotations.Display(Name = "Kút")]
            public PumpId? Pump { get; private set; }
            public void Use(PumpId pump, [System.ComponentModel.DataAnnotations.Display(Name = "Tartalék")] PumpId? spare, System.Collections.Generic.IReadOnlyList<Reading> readings) => Pump = pump;
            }
            public readonly partial record struct PumpId(Guid Value);
            public sealed record Reading([property: System.ComponentModel.DataAnnotations.Display(Name = "Mérőkút")] PumpId Pump, decimal Litres);
            public sealed class Unused {
            """));

        var generated = run.GeneratedSource("Shop.Tag.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("new global::Rask.Data.GivenIds().One(\"Pump\", pump).Named(\"Pump\", \"Kút\").One(\"Spare\", spare).Named(\"Spare\", \"Tartalék\")", generated, StringComparison.Ordinal);
        Assert.Contains("ids.One(at + \"Pump\", row.Pump).Named(at + \"Pump\", \"Mérőkút\")", generated, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public", "'Tag.Open' is a public static method that returns a Tag without going through the base Create")]
    [InlineData("internal", "'Tag.Open' is a internal static method that returns a Tag without going through the base Create")]
    public async Task A_static_method_the_caller_sees_that_hands_back_an_unsaved_aggregate_is_RASK173_and_gets_no_entry(string accessibility, string message)
    {
        var source = Tagged($$"""
            public int Level { get; private set; }
            {{accessibility}} static Tag Open(int level) => new() { Id = Guid.CreateVersion7(), Level = level };
            """);

        var diagnostics = await Analyze(source, new CrudNamesAnalyzer());
        var run = Run(source);

        var diagnostic = Assert.Single(diagnostics, static d => d.Id == "RASK173");
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains(message, diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.DoesNotContain(" Open(", run.HasGeneratedSource(".Operations") ? run.GeneratedSource(".Operations") : "", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_factory_named_by_nameof_in_its_Configure_is_not_RASK172()
    {
        var diagnostics = await Analyze(Tagged("""
            public int Level { get; private set; }
            public static System.Threading.Tasks.Task<Tag> Open(int level) => Create<Tag>(() => new Tag() { Id = Guid.CreateVersion7(), Level = level });
            public static void Configure(EntityTypeBuilder<Tag> b) => b.Operation(nameof(Open), manyAggregates: "A tag opens its board");
            """), new UnreadConfigurationAnalyzer());

        Assert.DoesNotContain(diagnostics, static d => d.Id == "RASK172");
    }

    private const string Driver = """
        using System;
        using System.Threading.Tasks;
        using Rask.Data;
        using Rask.Values;

        namespace Shop
        {
            public sealed partial record DriverName(string Value) : Text(Value, MaxLength: 40);
            public sealed partial record Nickname(string Value) : Text(Value, MaxLength: 10);

            public sealed partial class Driver : Aggregate<Guid>
            {
                public DriverName Name { get; private set; } = null!;
                public Nickname? Nick { get; private set; }
                public int Seats { get; private set; }

                public void Change(DriverName name, Nickname? nick, int seats) => (Name, Nick, Seats) = (name, nick, seats);
                public static Task<Driver> Hire(DriverName name) => Create<Driver>(() => new Driver() { Id = Guid.CreateVersion7(), Name = name });
            }
        }
        """;

    [Fact]
    public void A_forms_field_carries_its_parameters_Display_else_the_aggregate_propertys_it_writes()
    {
        var run = RunWithForms("""
            using System;
            using System.ComponentModel.DataAnnotations;
            using Rask.Data;
            using Rask.Values;

            namespace Shop
            {
                public sealed partial record DriverName(string Value) : Text(Value, MaxLength: 40);

                public sealed partial class Driver : Aggregate<Guid>
                {
                    [Display(Name = "Név", Description = "Ahogy a papírjain áll.")]
                    public DriverName Name { get; private set; } = null!;

                    [Display(Name = "Férőhely")]
                    public int Seats { get; private set; }

                    public void Change(DriverName name, [Display(Name = "Ülések")] int seats) => (Name, Seats) = (name, seats);
                }
            }
            """);

        var forms = run.GeneratedSource("Shop.Driver.OperationForms").ReplaceLineEndings("\n");
        var change = forms[forms.IndexOf("class DriverChangeInput", StringComparison.Ordinal)..];
        change = change[..change.IndexOf("\n}\n", StringComparison.Ordinal)];

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("[global::System.ComponentModel.DataAnnotations.DisplayAttribute(Name = \"Név\", Description = \"Ahogy a papírjain áll.\")]\n    public string? Name { get; set; }", change, StringComparison.Ordinal);
        Assert.Contains("[global::System.ComponentModel.DataAnnotations.DisplayAttribute(Name = \"Ülések\")]\n    public int? Seats { get; set; }", change, StringComparison.Ordinal);
        Assert.DoesNotContain("Férőhely", change, StringComparison.Ordinal);
        Assert.Contains("[global::System.ComponentModel.DataAnnotations.DisplayAttribute(Name = \"Férőhely\")]", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void An_operation_gets_a_form_over_its_parameters_that_compiles()
    {
        var run = RunWithForms(Driver);

        var forms = run.GeneratedSource("Shop.Driver.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public sealed class DriverChangeInput", forms, StringComparison.Ordinal);
        Assert.Contains("public string? Name { get; set; }", forms, StringComparison.Ordinal);
        Assert.Contains("public int? Seats { get; set; }", forms, StringComparison.Ordinal);
        Assert.Contains("__p_seats = global::Rask.Data.GeneratedOperations.Given(() => input.Seats is { } __given ? __given : throw", forms, StringComparison.Ordinal);
        Assert.Contains("For(this global::Rask.Core.RaskSeed_Form form, global::System.Func<global::System.Guid, global::Rask.Values.RowVersion, global::Shop.DriverName, global::Shop.Nickname?, int, global::System.Threading.CancellationToken, global::System.Threading.Tasks.Task> operation, global::System.Guid id)", forms, StringComparison.Ordinal);
        Assert.Contains("Name = aggregate.Name.Value, Nick = aggregate.Nick?.Value, Seats = aggregate.Seats", forms, StringComparison.Ordinal);
        Assert.Contains("\"Name\" => global::Shop.DriverName.__Field,", forms, StringComparison.Ordinal);
        Assert.Contains("property is \"Name\" or \"Seats\";", forms, StringComparison.Ordinal);
        Assert.Contains("global::Shop.Nickname.CreateOptional(input.Nick, \"Nick\")", forms, StringComparison.Ordinal);
        Assert.Contains("DryRunChange(input.Id, default(global::Rask.Values.RowVersion?), __p_name, __p_nick, __p_seats, cancellationToken)", forms, StringComparison.Ordinal);
        Assert.Contains("public sealed class DriverChangeInput : global::Rask.Core.Forms.IStoredFields", forms, StringComparison.Ordinal);
        Assert.Contains("shown.Add(this.Name);", forms, StringComparison.Ordinal);
        Assert.Contains("shown.Add(this.Seats);", forms, StringComparison.Ordinal);
        Assert.Contains("static () => global::Rask.Data.GeneratedOperations.Admits(null)", forms, StringComparison.Ordinal);
    }

    // Every name the generated entry, form, reader and rules declare for themselves — none a parameter may shadow.
    private const string TakenNames = """
        using System;
        using Rask.Data;

        namespace Shop
        {
            public sealed partial class Memo : Aggregate<Guid>
            {
                public string Text { get; private set; } = "";

                public void Note(string field, string model, string input, string failures) => Text = field + model + input + failures;
                public void Reword(string operation, string form, string aggregate, string editing) => Text = operation + form + aggregate + editing;
                public static System.Threading.Tasks.Task<Memo> Open(string field, string model, string input, string failures, string operation, string form, string aggregate) => Create<Memo>(() =>
                    new Memo() { Id = Guid.CreateVersion7(), Text = field + model + input + failures + operation + form + aggregate });
            }
        }
        """;

    [Fact]
    public void Parameters_named_as_the_generated_locals_get_an_entry_and_a_form_that_compile()
    {
        var run = RunWithForms(TakenNames);

        var forms = run.GeneratedSource("Shop.Memo.OperationForms");
        var entries = run.GeneratedSource("Shop.Memo.Operations");

        Assert.Empty(run.Diagnostics);
        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public sealed class MemoNoteInput", forms, StringComparison.Ordinal);
        Assert.Contains("public sealed class MemoRewordInput", forms, StringComparison.Ordinal);
        Assert.Contains("public sealed class MemoOpenInput", forms, StringComparison.Ordinal);
        Assert.Contains(".Reword(operation, form, aggregate, editing)", entries, StringComparison.Ordinal);
    }

    [Fact]
    public void A_parameter_named_cancellationToken_is_RASK171_and_leaves_code_that_compiles()
    {
        var run = RunWithForms("""
            using System;
            using System.Threading;
            using Rask.Data;

            namespace Shop
            {
                public sealed partial class Memo : Aggregate<Guid>
                {
                    public string Text { get; private set; } = "";

                    public void Note(string field, CancellationToken cancellationToken) => Text = field;
                    public static System.Threading.Tasks.Task<Memo> Open(string model, CancellationToken cancellationToken) => Create<Memo>(() => new Memo() { Id = Guid.CreateVersion7(), Text = model });
                }
            }
            """);

        var refused = run.Diagnostics.Where(static d => d.Id == "RASK171").Select(static d => d.GetMessage()).ToList();

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Equal(2, refused.Count);
        Assert.All(refused, static m => Assert.Contains("parameter named 'cancellationToken'", m, StringComparison.Ordinal));
    }

    [Fact]
    public void An_operation_input_reads_itself_filled_from_the_aggregate_as_its_form_does_and_a_factory_s_does_not()
    {
        var run = RunWithForms(Driver);

        var forms = run.GeneratedSource("Shop.Driver.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public static async global::System.Threading.Tasks.Task<DriverChangeInput> Of(global::System.Guid id, global::System.Threading.CancellationToken cancellationToken = default) =>", forms, StringComparison.Ordinal);
        Assert.Contains("await DriverOperationForms.ChangeLoad(id, cancellationToken) ?? throw new global::System.InvalidOperationException(", forms, StringComparison.Ordinal);
        Assert.Contains("cancellationToken => ChangeLoad(id, cancellationToken),", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("Task<DriverHireInput> Of(", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void A_factory_gets_a_form_that_starts_empty_and_saves_through_its_entry()
    {
        var run = RunWithForms(Driver);

        var forms = run.GeneratedSource("Shop.Driver.OperationForms");

        Assert.Contains("For(this global::Rask.Core.RaskSeed_Form form, global::System.Func<global::Shop.DriverName, global::System.Threading.CancellationToken, global::System.Threading.Tasks.Task<global::Shop.Driver>> operation)", forms, StringComparison.Ordinal);
        Assert.Contains("Task.FromResult<DriverHireInput?>(new DriverHireInput())", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void A_number_nothing_prefills_starts_empty_and_required_unless_it_declares_a_default_and_a_bool_is_held_as_it_is()
    {
        var run = RunWithForms(Tagged("""
            public int Level { get; private set; }
            public bool Pinned { get; private set; }
            public static System.Threading.Tasks.Task<Tag> Make(int level, bool pinned, int count = 3, DateOnly? from = null) => Create<Tag>(() => new Tag() { Id = Guid.CreateVersion7(), Level = level + count, Pinned = pinned && from is null });
            """));

        var forms = run.GeneratedSource("Shop.Tag.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public int? Level { get; set; }", forms, StringComparison.Ordinal);
        Assert.Contains("public bool Pinned { get; set; }", forms, StringComparison.Ordinal);
        Assert.Contains("property is \"Level\" or \"Count\";", forms, StringComparison.Ordinal);
        Assert.Contains("public int? Count { get; set; } = (int)3;", forms, StringComparison.Ordinal);
        Assert.Contains("public global::System.DateOnly? From { get; set; }\n", forms.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_one_value_value_object_declared_from_Value_is_a_field_held_as_its_value_and_made_through_Create()
    {
        var run = RunWithForms("""
            using System;
            using Rask.Data;
            using Rask.Values;

            namespace Shop
            {
                public sealed partial record TankSize(int Value) : Value;

                public sealed partial class Vehicle : Aggregate<Guid>
                {
                    public TankSize Size { get; private set; } = null!;
                    public void ProbeA(TankSize size) => Size = size;
                }
            }
            """);

        var forms = run.GeneratedSource("Shop.Vehicle.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(run.RunResult.Diagnostics, static d => d.Id == "RASK188");
        Assert.Contains("public sealed class VehicleProbeAInput", forms, StringComparison.Ordinal);
        Assert.Contains("public int? Size { get; set; }", forms, StringComparison.Ordinal);
        Assert.Contains("global::Shop.TankSize.Create(", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("TankSize.__Field", forms, StringComparison.Ordinal);
    }

    private const string Delivering = """
        using System;
        using System.ComponentModel.DataAnnotations;
        using Rask.Data;
        using Rask.Values;

        namespace Shop
        {
            public sealed partial record Amount(decimal Value) : Value;
            public sealed partial record Litres(decimal Value) : Number(Value, Min: 0);
            public sealed partial record Note(string Value) : Text(Value, MaxLength: 40);
            public sealed partial record WallMoment(DateTime Value) : Moment(Value);

            public sealed partial class Supply : Aggregate<Guid>
            {
                public Amount? TotalSum { get; private set; }
                public Litres Volume { get; private set; } = null!;
                public Note? Remark { get; private set; }
                public Note Title { get; private set; } = null!;
                public decimal? Paid { get; private set; }
                public WallMoment? DeliveredAt { get; private set; }

                public void Change(decimal? totalSum, decimal volume, string remark, string title, Amount? paid) =>
                    (TotalSum, Volume, Remark, Title, Paid) = (totalSum is { } sum ? Amount.Create(sum) : null, Litres.Create(volume), Note.Create(remark), Note.Create(title), paid?.Value);

                public void Deliver(WallMoment? deliveredAt, DateTime? invoicedAt) =>
                    DeliveredAt = deliveredAt ?? (invoicedAt is { } on ? WallMoment.Create(on) : null);
            }
        }
        """;

    [Fact]
    public void A_plain_parameter_is_prefilled_from_the_one_value_value_object_of_its_name_and_a_value_object_from_a_plain_value()
    {
        var run = RunWithForms(Delivering);

        var forms = run.GeneratedSource("Shop.Supply.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("TotalSum = aggregate.TotalSum?.Value, Volume = aggregate.Volume.Value, Title = aggregate.Title.Value, Paid = aggregate.Paid", forms, StringComparison.Ordinal);
        // Change's plain `string remark` is not filled from the optional Note; the generated UpdateRequest, which holds the
        // Note's value as optional, is.
        var changeFills = forms.Split('\n').Where(static l => l.Contains("TotalSum = aggregate.TotalSum?.Value, Volume", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(changeFills);
        Assert.All(changeFills, static l => Assert.DoesNotContain("Remark", l, StringComparison.Ordinal));
    }

    [Fact]
    public void A_moment_value_object_parameter_tells_its_field_its_kind_and_a_plain_moment_is_told_nothing_more()
    {
        var run = RunWithForms(Delivering);

        var forms = run.GeneratedSource("Shop.Supply.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("\"DeliveredAt\" => global::Shop.WallMoment.__Field,", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("\"InvoicedAt\" => new", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("InputType.Date", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void An_operation_with_a_parameter_no_field_holds_gets_no_form_and_RASK188_names_the_parameter()
    {
        var run = RunWithForms(Tagged("""
            public int Level { get; private set; }
            public void Weigh(System.IO.Stream scale) => Level = (int)scale.Length;
            """));

        var reported = Assert.Single(run.RunResult.Diagnostics, static d => d.Id == "RASK188");
        Assert.Contains("'Tag.Weigh'", reported.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("'scale' (System.IO.Stream)", reported.GetMessage(), StringComparison.Ordinal);
        Assert.Empty(run.GeneratedCompileErrors());
    }

    // Fifteen parameters: a factory's entry (16 with the token) still fits a Func, an operation's (18 with id, version
    // and token) does not, and gets a delegate of its own its method group converts to.
    private static readonly string FifteenParameters = string.Join(", ", Enumerable.Range(1, 15).Select(static i => "int p" + i));

    private static readonly string FifteenArguments = string.Join(" + ", Enumerable.Range(1, 15).Select(static i => "p" + i));

    [Fact]
    public void A_factory_of_fifteen_parameters_gets_a_form_whose_call_compiles()
    {
        var run = RunWithForms(Tagged($$"""
            public int Level { get; private set; }
            public static System.Threading.Tasks.Task<Tag> Register({{FifteenParameters}}) => Create<Tag>(() => new Tag() { Id = Guid.CreateVersion7(), Level = {{FifteenArguments}} });
            public static object Open(Rask.Core.RaskSeed_Form form) => form.For(Tag.Register);
            """));

        var forms = run.GeneratedSource("Shop.Tag.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(run.RunResult.Diagnostics, static d => d.Id == "RASK188");
        Assert.Contains("public sealed class TagRegisterInput", forms, StringComparison.Ordinal);
        Assert.Contains("For(this global::Rask.Core.RaskSeed_Form form, global::System.Func<int, int, int, int, int, int, int, int, int, int, int, int, int, int, int, global::System.Threading.CancellationToken, global::System.Threading.Tasks.Task<global::Shop.Tag>> operation)", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void An_operation_of_fifteen_parameters_gets_a_form_over_an_entry_delegate_of_its_own_whose_call_compiles()
    {
        var run = RunWithForms(Tagged($$"""
            public int Level { get; private set; }
            public void Change({{FifteenParameters}}) => Level = {{FifteenArguments}};
            public static object Edit(Rask.Core.RaskSeed_Form form, Guid id) => form.For(Tag.Change, id);
            """));

        var forms = run.GeneratedSource("Shop.Tag.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(run.RunResult.Diagnostics, static d => d.Id == "RASK188");
        Assert.Contains("public delegate global::System.Threading.Tasks.Task ChangeEntry(global::System.Guid id, global::Rask.Values.RowVersion version, int p1, ", forms, StringComparison.Ordinal);
        Assert.Contains(", int p15, global::System.Threading.CancellationToken cancellationToken);", forms, StringComparison.Ordinal);
        Assert.Contains("For(this global::Rask.Core.RaskSeed_Form form, ChangeEntry operation, global::System.Guid id)", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_operations_that_take_the_same_parameters_each_get_a_form_their_method_group_picks()
    {
        var run = RunWithForms(Tagged("""
            public int Level { get; private set; }
            public void Bump(int level) => Level = level;
            public void Lower(int level) => Level = -level;
            public void Stow() => Level = 0;
            public void Unstow() => Level = 1;
            public static object Up(Rask.Core.RaskSeed_Form form, Guid id) => form.For(Tag.Bump, id);
            public static object Down(Rask.Core.RaskSeed_Form form, Guid id) => form.For(Tag.Lower, id);
            public static object Shelve(Rask.Core.RaskSeed_Form form, Guid id) => form.For(Tag.Stow, id);
            public static object Unshelve(Rask.Core.RaskSeed_Form form, Guid id) => form.For(Tag.Unstow, id);
            """));

        var forms = run.GeneratedSource("Shop.Tag.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public readonly struct StowMark { }", forms, StringComparison.Ordinal);
        Assert.Contains("public delegate global::System.Threading.Tasks.Task StowEntry(TagOperationForms.StowMark __mark, global::System.Guid id, global::Rask.Values.RowVersion version, global::System.Threading.CancellationToken cancellationToken);", forms, StringComparison.Ordinal);
        Assert.Contains("For(this global::Rask.Core.RaskSeed_Form form, UnstowEntry operation, global::System.Guid id)", forms, StringComparison.Ordinal);
        Assert.Contains("public static global::System.Threading.Tasks.Task Lower(TagOperationForms.LowerMark __mark, global::System.Guid id, global::Rask.Values.RowVersion version, int level, global::System.Threading.CancellationToken cancellationToken) =>", forms, StringComparison.Ordinal);
        Assert.Contains("await operation(default, input.Id, input.Version, __p_level, cancellationToken);", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void An_operation_whose_signature_no_other_shares_keeps_its_Func_and_no_mark()
    {
        var run = RunWithForms(Tagged("""
            public int Level { get; private set; }
            public void Bump(int level) => Level = level;
            public void Stow() => Level = 0;
            """));

        var forms = run.GeneratedSource("Shop.Tag.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain("Mark __mark", forms, StringComparison.Ordinal);
        Assert.Contains("For(this global::Rask.Core.RaskSeed_Form form, global::System.Func<global::System.Guid, global::Rask.Values.RowVersion, global::System.Threading.CancellationToken, global::System.Threading.Tasks.Task> operation, global::System.Guid id)", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void An_aggregate_that_can_be_deleted_gets_a_delete_entry_its_dry_run_and_who_may()
    {
        var run = Run("""
            using Microsoft.EntityFrameworkCore.Metadata.Builders;
            using Rask.Data;
            namespace Shop
            {
                [Microsoft.AspNetCore.Authorization.Authorize(Roles = "Admin")]
                public sealed partial class Tag : Aggregate<System.Guid>
                {
                    public string Name { get; private set; } = "";

                    public new void Delete() => base.Delete();
                }
            }
            """);

        var generated = run.GeneratedSource("Shop.Tag.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public static global::System.Threading.Tasks.Task Delete(global::System.Guid id, global::Rask.Values.RowVersion version, global::System.Threading.CancellationToken cancellationToken = default) =>", generated, StringComparison.Ordinal);
        Assert.Contains("GeneratedOperations.Remove<global::Shop.Tag>(\"Delete\", TagOperations.__Rule0, id!, version, static __x => __x.Delete(), cancellationToken);", generated, StringComparison.Ordinal);
        Assert.Contains("GeneratedOperations.RemoveHeld<global::Shop.Tag>(\"Delete\", TagOperations.__Rule0, tag.Id!, tag.Version, static __x => __x.Delete(), cancellationToken);", generated, StringComparison.Ordinal);
        Assert.Contains("GeneratedOperations.TryRemove<global::Shop.Tag>(id!, version, static __x => __x.Delete(), cancellationToken);", generated, StringComparison.Ordinal);
    }

    // What Rask.Ui gives an aggregate's generated Editor(…), as its signatures are: the generator writes against these.
    internal const string EditorKit = """
        namespace Rask
        {
            public sealed class UiAggregateEditor<TAggregate, TId, TInput> where TAggregate : class where TId : notnull where TInput : class { }

            public sealed class UiAggregateEditorWiring<TAggregate, TId, TInput>(
                string name,
                System.Func<string, TId> id,
                System.Func<TId, System.Exception> missing,
                System.Func<TId, System.Threading.CancellationToken, System.Threading.Tasks.Task<TAggregate>> stored,
                System.Func<Rask.Core.Forms.OperationForm<TInput>>? create,
                System.Func<TId, Rask.Core.Forms.OperationForm<TInput>>? update,
                System.Func<TId, System.Threading.CancellationToken, System.Threading.Tasks.Task<System.Collections.Generic.IReadOnlyList<Rask.Wire.FieldFailure>>>? check,
                System.Func<TId, System.Threading.CancellationToken, System.Threading.Tasks.Task>? delete,
                System.Func<bool> mayDelete,
                System.Action<TAggregate>? saved,
                System.Action? deleted)
                where TAggregate : class where TId : notnull where TInput : class
            {
                public string Name { get; } = name;
            }

            public static class UiAggregateEditors
            {
                public static UiAggregateEditor<A, I, T> Of<A, I, T>(UiAggregateEditorWiring<A, I, T> wiring)
                    where A : class where I : notnull where T : class => new();
            }
        }
        """;

    [Fact]
    public void An_aggregate_whose_create_and_update_take_the_same_fields_gets_an_editor_over_one_shared_model()
    {
        var run = RunWithForms(EditorKit + """
            namespace Shop
            {
                [System.ComponentModel.DisplayName("Címke")]
                public sealed partial class Tag : Rask.Data.Aggregate<System.Guid>
                {
                    public string Name { get; private set; } = "";
                    public int Level { get; private set; }

                    public static System.Threading.Tasks.Task<Tag> Create(CreateRequest r) => Create<Tag>(r);

                    public void Update(UpdateRequest r) => base.Update(r);

                    public new void Delete() => base.Delete();
                }
            }
            """);

        var forms = run.GeneratedSource("Shop.Tag.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public sealed class TagInput", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("TagCreateInput", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("TagUpdateInput", forms, StringComparison.Ordinal);
        Assert.Contains("public TagInput() => (Id, IsNew) = (default!, true);", forms, StringComparison.Ordinal);
        Assert.Contains("RegisterStoreRules(typeof(TagInput), static _ => new InputRules());", forms, StringComparison.Ordinal);
        Assert.Contains("public static global::Rask.UiAggregateEditor<global::Shop.Tag, global::System.Guid, TagInput> Editor(global::System.Action<global::Shop.Tag>? saved = null, global::System.Action? deleted = null) =>", forms, StringComparison.Ordinal);
        Assert.Contains("\"Címke\",", forms, StringComparison.Ordinal);
        Assert.Contains("TagOperationForms.For(default(global::Rask.Core.RaskSeed_Form), global::Shop.Tag.Create)", forms, StringComparison.Ordinal);
        Assert.Contains("TagOperationForms.For(default(global::Rask.Core.RaskSeed_Form), global::Shop.Tag.Update, id)", forms, StringComparison.Ordinal);
        Assert.Contains("global::System.Guid.TryParse(text, out var id) ? id : throw global::Rask.Data.GeneratedOperations.Missing<global::Shop.Tag>(text)", forms, StringComparison.Ordinal);
        Assert.Contains("GeneratedOperations.TryRemoveAsStored<global::Shop.Tag>(id!, cancellationToken)", forms, StringComparison.Ordinal);
        Assert.Contains("static (id, cancellationToken) => global::Shop.Tag.Delete(id, cancellationToken),", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void An_aggregate_whose_create_and_update_take_other_fields_gets_an_editor_with_no_model_of_its_own()
    {
        var run = RunWithForms(EditorKit + """
            namespace Shop
            {
                public sealed partial class Tag : Rask.Data.Aggregate<System.Guid>
                {
                    public string Name { get; private set; } = "";
                    public int Level { get; private set; }

                    public static System.Threading.Tasks.Task<Tag> Open(string name) => Create<Tag>(() => new Tag() { Name = name });

                    public void Update(string name, int level) => (Name, Level) = (name, level);
                }
            }
            """);

        var forms = run.GeneratedSource("Shop.Tag.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("TagOpenInput", forms, StringComparison.Ordinal);
        Assert.Contains("TagUpdateInput", forms, StringComparison.Ordinal);
        Assert.Contains("global::Rask.UiAggregateEditor<global::Shop.Tag, global::System.Guid, object> Editor(", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("InputRules", forms, StringComparison.Ordinal);
        Assert.Contains("static () => false,", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void An_aggregate_with_no_kit_to_edit_it_in_gets_no_editor()
    {
        var run = RunWithForms("""
            namespace Shop
            {
                public sealed partial class Tag : Rask.Data.Aggregate<System.Guid>
                {
                    public string Name { get; private set; } = "";

                    public static System.Threading.Tasks.Task<Tag> Create(CreateRequest r) => Create<Tag>(r);
                }
            }
            """);

        var forms = run.GeneratedSource("Shop.Tag.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(" Editor(", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void An_aggregate_that_is_never_deleted_gets_no_delete_entry()
    {
        var run = Run(Tagged("""
            public int Level { get; private set; }
            public void Bump(int level) => Level = level;
            """));

        var generated = run.GeneratedSource("Shop.Tag.Operations");

        Assert.DoesNotContain(" Delete(", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("MayDelete", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_change_parameter_starts_empty_keeps_when_empty_and_a_nullable_one_can_be_cleared()
    {
        var run = RunWithForms("""
            using System;
            using Rask.Data;
            using Rask.Values;

            namespace Shop
            {
                public sealed partial record Nickname(string Value) : Text(Value, MaxLength: 10);
                public sealed partial record Pin(string Value) : Password(Value, MinLength: 8);

                public sealed partial class Driver : Aggregate<Guid>
                {
                    public Nickname? Nick { get; private set; }
                    public Pin Code { get; private set; } = null!;

                    public void Change(Change<Nickname?> nick, Change<Pin> code) => (Nick, Code) = (nick.Applied(Nick), code.Applied(Code)!);
                }
            }
            """);

        var forms = run.GeneratedSource("Shop.Driver.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public string? Nick { get; set; }", forms, StringComparison.Ordinal);
        Assert.Contains("public bool NickCleared { get; set; }", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("CodeCleared", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("Nick = aggregate", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("Code = aggregate", forms, StringComparison.Ordinal);
        Assert.Contains("RegisterClearing(typeof(DriverChangeInput), static property => property switch { \"Nick\" => \"NickCleared\", _ => null });", forms, StringComparison.Ordinal);
        Assert.Contains("input.NickCleared ? global::Rask.Values.Change<global::Shop.Nickname?>.Clear : (!string.IsNullOrWhiteSpace(input.Nick) ? global::Rask.Values.Change<global::Shop.Nickname?>.Set(", forms, StringComparison.Ordinal);
        Assert.Contains(": global::Rask.Values.Change<global::Shop.Nickname?>.Keep)", forms, StringComparison.Ordinal);
        Assert.Contains(": global::Rask.Values.Change<global::Shop.Pin>.Keep)", forms, StringComparison.Ordinal);
        Assert.Contains("public bool NickStored { get; init; }", forms, StringComparison.Ordinal);
        Assert.Contains("NickStored = aggregate.Nick is not null", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void An_attachment_parameter_is_a_picked_file_field_handed_on_as_an_attachment_of_its_field()
    {
        var run = RunWithForms("""
            using System;
            using Rask.Data;

            namespace Rask.Storage
            {
                // Stands in for Rask.Storage's: the generator knows the type by its name.
                public sealed class Attachment
                {
                    public static Attachment Of(Saving saving, string? field = null) => new();
                }

                public readonly struct Saving;

                public static class Files
                {
                    public static Saving Save(System.IO.Stream content, string name) => default;
                }
            }

            namespace Shop
            {
                public sealed partial class Vehicle : Aggregate<Guid>
                {
                    public Rask.Storage.Attachment? Registration { get; private set; }
                    public Rask.Storage.Attachment? Photo { get; private set; }

                    public void Attach(Rask.Storage.Attachment registration, Rask.Storage.Attachment? photo) => (Registration, Photo) = (registration, photo);
                }
            }
            """);

        var forms = run.GeneratedSource("Shop.Vehicle.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public global::Rask.Values.Upload? Registration { get; set; }", forms, StringComparison.Ordinal);
        Assert.Contains("public global::Rask.Values.Upload? Photo { get; set; }", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("Registration = aggregate", forms, StringComparison.Ordinal);
        Assert.Contains("input.Registration is { } __picked_Registration ? global::Rask.Storage.Attachment.Of(global::Rask.Storage.Files.Save(__picked_Registration.OpenRead(), __picked_Registration.Name), \"Registration\") : throw", forms, StringComparison.Ordinal);
        Assert.Contains("input.PhotoCleared ? global::Rask.Values.Change<global::Rask.Storage.Attachment?>.Clear : (input.Photo is { } __Photo ? global::Rask.Values.Change<global::Rask.Storage.Attachment?>.Set(global::Rask.Storage.Attachment.Of(global::Rask.Storage.Files.Save(__Photo.OpenRead(), __Photo.Name), \"Photo\"))", forms, StringComparison.Ordinal);
        Assert.Contains("PhotoStored = aggregate.Photo is not null", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void A_secret_a_password_and_a_file_a_step_takes_start_empty_keep_the_stored_one_and_reach_the_aggregate_final()
    {
        var run = RunWithForms("""
            using System;
            using Rask.Data;
            using Rask.Values;

            namespace Rask.Storage
            {
                public sealed class Attachment
                {
                    public static Attachment Of(Saving saving, string? field = null) => new();
                }

                public readonly struct Saving;

                public static class Files
                {
                    public static Saving Save(System.IO.Stream content, string name) => default;
                }
            }

            namespace Shop
            {
                public sealed partial record UserName(string Value) : Text(Value, MaxLength: 50);
                public sealed partial record UserPassword(string Value) : Password(Value, MaxLength: 64, New: true);
                public sealed partial record AmnisApiKey(string Value) : Secret;

                public sealed partial class User : Aggregate<Guid>
                {
                    public UserName Name { get; private set; } = null!;
                    public UserPassword Password { get; private set; } = null!;
                    public AmnisApiKey? ApiKey { get; private set; }
                    public Rask.Storage.Attachment? Photo { get; private set; }

                    public static User Create(UserName name, UserPassword password) => new() { Name = name, Password = password };

                    public void Revise(UserName name, UserPassword password, AmnisApiKey? apiKey, Rask.Storage.Attachment? photo) =>
                        (Name, Password, ApiKey, Photo) = (name, password, apiKey, photo);
                }
            }
            """);

        var forms = run.GeneratedSource("Shop.User.OperationForms");
        var operations = run.GeneratedSource("Shop.User.Operations");
        var key = run.GeneratedSource("AmnisApiKey.Secret.g.cs");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public string? Password { get; set; }", forms, StringComparison.Ordinal);
        Assert.Contains("public string? ApiKey { get; set; }", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("Password = aggregate", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("ApiKey = aggregate", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("PasswordCleared", forms, StringComparison.Ordinal);
        Assert.Contains("public bool ApiKeyCleared { get; set; }", forms, StringComparison.Ordinal);
        Assert.Contains("ApiKeyStored = aggregate.ApiKey is not null", forms, StringComparison.Ordinal);
        Assert.Contains("\"ApiKey\" => global::Shop.AmnisApiKey.__Field", forms, StringComparison.Ordinal);
        Assert.Contains("global::Rask.Values.Change<global::Shop.UserPassword> password", operations, StringComparison.Ordinal);
        Assert.Contains("password.Applied(__aggregate.Password)!", operations, StringComparison.Ordinal);
        Assert.Contains("apiKey.Applied(__aggregate.ApiKey)", operations, StringComparison.Ordinal);
        Assert.Contains("photo.Applied(__aggregate.Photo)", operations, StringComparison.Ordinal);
        Assert.Contains("shown.Add(this.Name);", forms, StringComparison.Ordinal);
        Assert.Contains("unread.Add(this.Password);", forms, StringComparison.Ordinal);
        Assert.Contains("unread.Add(this.ApiKey);", forms, StringComparison.Ordinal);
        Assert.Contains("unread.Add(this.ApiKeyCleared);", forms, StringComparison.Ordinal);
        Assert.Contains("shown.Add(this.ApiKeyStored);", forms, StringComparison.Ordinal);
        Assert.Contains("global::Shop.UserPassword password, global::Shop.AmnisApiKey? apiKey", operations, StringComparison.Ordinal);
        Assert.Contains("Input = global::Rask.Core.InputType.Password", key, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_value_object_parameter_is_a_file_field_made_through_its_rules_and_told_them()
    {
        var run = RunWithForms("""
            using System;
            using Rask.Data;
            using Rask.Values;

            namespace Shop
            {
                public sealed partial record InvoiceScan(Upload File) : FileValue(File, MaxSize: 10 * 1024 * 1024, Types: [".pdf", ".jpg"]);

                public sealed partial class Invoice : Aggregate<Guid>
                {
                    public string? ScanName { get; private set; }

                    public void Attach(InvoiceScan scan, InvoiceScan? copy) => ScanName = scan.File.Name + copy?.File.Name;
                }
            }
            """);

        var forms = run.GeneratedSource("Shop.Invoice.OperationForms");
        var scan = run.GeneratedSource("InvoiceScan.Value.g.cs");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public global::Rask.Values.Upload? Scan { get; set; }", forms, StringComparison.Ordinal);
        Assert.Contains("input.Scan is { } __given ? global::Shop.InvoiceScan.Create(__given, \"Scan\")", forms, StringComparison.Ordinal);
        Assert.Contains("global::Shop.InvoiceScan.CreateOptional(input.Copy, \"Copy\")", forms, StringComparison.Ordinal);
        Assert.Contains("\"Scan\" => global::Shop.InvoiceScan.__Field", forms, StringComparison.Ordinal);
        Assert.Contains("__Field => global::Rask.Values.GeneratedValueRules.FileField(static () => _ = new InvoiceScan(default(global::Rask.Values.Upload)!));", scan, StringComparison.Ordinal);
    }

    private const string Cargo = """
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using Rask.Data;
        using Rask.Values;

        namespace Shop
        {
            public sealed partial record Tonnage(decimal Value) : Number(Value, Min: 0.1m, Scale: 2);
            public sealed partial record Hold(string Value) : Text(Value, MaxLength: 8);
            public sealed record CargoPartSpec(Guid? Id, Hold Hold, Tonnage Tonnes, int Crates, bool Fragile);

            public sealed partial class Cargo : Aggregate<Guid>
            {
                public HasMany<CargoPart> Parts { get; } = [];
                public void Load(IReadOnlyList<CargoPartSpec> parts) => Parts.Add(parts.Select(CargoPart.For));
            }

            public sealed class CargoPart : Entity<Guid>
            {
                public Hold Hold { get; private set; } = null!;
                public decimal Tonnes { get; private set; }
                public int Crates { get; private set; }
                internal static CargoPart For(CargoPartSpec spec) { var part = new CargoPart { Id = Guid.CreateVersion7() }; part.Take(spec); return part; }
                internal void Take(CargoPartSpec spec) => (Hold, Tonnes, Crates) = (spec.Hold, spec.Tonnes.Value, spec.Crates);
            }
        }
        """;

    [Fact]
    public void A_list_of_rows_is_an_editable_list_filled_from_the_children_each_row_made_under_its_place()
    {
        var run = RunWithForms(Cargo);

        var forms = run.GeneratedSource("Shop.Cargo.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public global::System.Collections.Generic.List<PartsRow> Parts { get; set; } = [];", forms, StringComparison.Ordinal);
        Assert.Contains("public sealed class PartsRow", forms, StringComparison.Ordinal);
        Assert.Contains("public global::System.Guid? Id { get; set; }", forms, StringComparison.Ordinal);
        Assert.Contains("public int? Crates { get; set; }", forms, StringComparison.Ordinal);
        Assert.Contains("public bool Fragile { get; set; }", forms, StringComparison.Ordinal);
        Assert.Contains("Parts = [.. global::System.Linq.Enumerable.Select(aggregate.Parts, static __PartsChild => new CargoLoadInput.PartsRow { Id = __PartsChild.Id, Hold = __PartsChild.Hold.Value, Tonnes = __PartsChild.Tonnes, Crates = __PartsChild.Crates })]", forms, StringComparison.Ordinal);
        Assert.Contains("parts = [.. LoadPartsMade(input.Parts, \"Parts\", failures)];", forms, StringComparison.Ordinal);
        Assert.Contains("global::Shop.Tonnage.Create(__given, __at + \".Tonnes\")", forms, StringComparison.Ordinal);
        Assert.Contains("__made.Add(new global::Shop.CargoPartSpec(Id: __m_Id, Hold: __m_Hold, Tonnes: __m_Tonnes, Crates: __m_Crates, Fragile: __m_Fragile));", forms, StringComparison.Ordinal);
        Assert.Contains("RegisterFieldShapes(typeof(CargoLoadInput.PartsRow), LoadPartsShapeOf);", forms, StringComparison.Ordinal);
        Assert.Contains("property is \"Hold\" or \"Tonnes\" or \"Crates\";", forms, StringComparison.Ordinal);
        Assert.Contains("\"Crates\" => new global::Rask.Core.Forms.FieldShape(global::Rask.Core.Forms.FieldKind.Integer),", forms, StringComparison.Ordinal);
        Assert.Contains("DynamicDependency(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicProperties, typeof(CargoLoadInput.PartsRow))", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void A_list_whose_rows_hold_a_member_no_field_holds_gets_no_form()
    {
        var run = RunWithForms(Tagged("""
            public sealed record Pair(int A, int B);
            public sealed record TagSpec(Guid? Id, Pair Pair);
            public void Retag(System.Collections.Generic.IReadOnlyList<TagSpec> tags) { }
            """));

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain("TagRetagInput", run.GeneratedSource("Shop.Tag.OperationForms"), StringComparison.Ordinal);
    }

    private const string Depot = """
        using System;
        using System.Collections.Generic;
        using Rask.Data;
        using Rask.Values;

        namespace Shop
        {
            public sealed partial record KmRange(int Start, int End) : Rask.Values.Range(Start, End, Strict: true, Min: 0);

            public sealed partial record Opening(DateOnly? Date, decimal? Quantity) : Value
            {
                protected override IEnumerable<Problem> Rules()
                {
                    if (Quantity < 0)
                    {
                        yield return Problem.At(Quantity, "An opening is never below zero.");
                    }
                }
            }

            public sealed partial class Depot : Aggregate<Guid>
            {
                public KmRange Km { get; private set; } = null!;
                public Opening? Opening { get; private set; }
                public void Reach(KmRange km) => Km = km;
                public void Open(Opening? opening) => Opening = opening;
            }
        }
        """;

    [Fact]
    public void A_value_object_of_several_values_is_a_group_of_fields_made_through_its_create()
    {
        var run = RunWithForms(Depot);

        var forms = run.GeneratedSource("Shop.Depot.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public KmFields Km { get; set; } = new();", forms, StringComparison.Ordinal);
        Assert.Contains("public int? Start { get; set; }", forms, StringComparison.Ordinal);
        Assert.Contains("Km = aggregate.Km is { } __Km ? new DepotReachInput.KmFields { Start = __Km.Start, End = __Km.End } : new()", forms, StringComparison.Ordinal);
        Assert.Contains("km = ReachKmMade(input.Km, \"Km\", failures)!;", forms, StringComparison.Ordinal);
        Assert.Contains("global::Shop.KmRange.Create(__m_Start, __m_End, at)", forms, StringComparison.Ordinal);
        Assert.Contains("\"Km\" => global::Shop.KmRange.__Field,", forms, StringComparison.Ordinal);
        Assert.Contains("\"Start\" => __EndOf(global::Shop.KmRange.__Field),", forms, StringComparison.Ordinal);
        Assert.Contains("property is \"Start\" or \"End\";", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void A_value_object_that_may_be_absent_is_nothing_when_its_group_is_left_empty()
    {
        var run = RunWithForms(Depot);

        var forms = run.GeneratedSource("Shop.Depot.OperationForms");

        Assert.Contains("opening = OpenOpeningMade(input.Opening, \"Opening\", failures);", forms, StringComparison.Ordinal);
        Assert.Contains("if (given.Date is null && given.Quantity is null)", forms, StringComparison.Ordinal);
        Assert.Contains("RegisterOptionalFields(typeof(DepotOpenInput), static property => property is \"Opening\");", forms, StringComparison.Ordinal);
        Assert.Contains("\"Quantity\" => new global::Rask.Core.Forms.FieldShape(global::Rask.Core.Forms.FieldKind.Number),", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void A_row_member_of_several_values_is_a_group_of_its_own_filled_from_the_child_and_refused_under_its_place()
    {
        var run = RunWithForms("""
            using System;
            using System.Collections.Generic;
            using Rask.Data;
            using Rask.Values;

            namespace Shop
            {
                public sealed partial record Opening(DateOnly? Date, decimal? Quantity) : Value;

                public sealed record ProbeRow(string? Id, Opening Start);

                public sealed class Probe : Entity<string>
                {
                    public Opening Start { get; private set; } = null!;
                }

                public sealed partial class Vehicle : Aggregate<Guid>
                {
                    private readonly List<Probe> _rows = [];
                    public IReadOnlyList<Probe> Rows => _rows;
                    public void ProbeR(IReadOnlyList<ProbeRow> rows) { }
                }
            }
            """);

        var forms = run.GeneratedSource("Shop.Vehicle.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(run.RunResult.Diagnostics, static d => d.Id == "RASK188");
        Assert.Contains("public sealed class VehicleProbeRInput", forms, StringComparison.Ordinal);
        Assert.Contains("public RowsStartFields Start { get; set; } = new();", forms, StringComparison.Ordinal);
        Assert.Contains("Start = __RowsChild.Start is { } __Start ? new VehicleProbeRInput.RowsStartFields { Date = __Start.Date, Quantity = __Start.Quantity } : new()", forms, StringComparison.Ordinal);
        Assert.Contains("var __m_Start = ProbeRRowsStartMade(__row.Start, __at + \".Start\", failures)!;", forms, StringComparison.Ordinal);
        Assert.Contains("global::Shop.Opening.Create(__m_Date, __m_Quantity, at)", forms, StringComparison.Ordinal);
        Assert.Contains("RegisterFieldShapes(typeof(VehicleProbeRInput.RowsStartFields), ProbeRRowsStartShapeOf);", forms, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("decimal", "decimal?")]
    [InlineData("DateTime", "global::System.DateTime?")]
    [InlineData("DateOnly", "global::System.DateOnly?")]
    [InlineData("Guid", "global::System.Guid?")]
    [InlineData("string", "string?")]
    public void Every_kind_of_one_value_declared_from_Value_is_a_field_held_as_its_value(string held, string field)
    {
        var run = RunWithForms($$"""
            using System;
            using Rask.Data;
            using Rask.Values;

            namespace Shop
            {
                public sealed partial record WallMoment({{held}} Value) : Value;

                public sealed partial class Vehicle : Aggregate<Guid>
                {
                    public void Stamp(WallMoment at) { }
                }
            }
            """);

        var forms = run.GeneratedSource("Shop.Vehicle.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public " + field + " At { get; set; }", forms, StringComparison.Ordinal);
        Assert.Contains("global::Shop.WallMoment.Create(", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void A_parameter_writing_a_gated_member_is_hidden_and_unread_while_its_gate_is_shut()
    {
        var run = RunWithForms("""
            using System;
            using Microsoft.EntityFrameworkCore.Metadata.Builders;
            using Rask.Data;
            using Rask.Values;

            namespace Shop
            {
                public enum Module { Tachograph }

                public sealed partial class Driver : Aggregate<Guid>
                {
                    public string Name { get; private set; } = "";
                    public string? Card { get; private set; }
                    public void Describe(string name, string? card) => (Name, Card) = (name, card);
                    public static void Configure(EntityTypeBuilder<Driver> b) => b.Gated(d => d.Card, Module.Tachograph);
                }
            }
            """);

        var forms = run.GeneratedSource("Shop.Driver.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("RegisterHiddenFields(typeof(DriverDescribeInput), static property => property switch { \"Card\" => global::Rask.Data.GeneratedGates.IsShut(typeof(global::Shop.Driver), \"Card\"), _ => false });", forms, StringComparison.Ordinal);
        Assert.Contains("card = global::Rask.Data.GeneratedGates.IsShut(typeof(global::Shop.Driver), \"Card\") ? default! : ", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Name\" => global::Rask.Data.GeneratedGates", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void A_gated_member_is_declared_at_startup_from_its_Configure()
    {
        var run = GeneratorHarness.Run(
            """
            using System;
            using Microsoft.EntityFrameworkCore.Metadata.Builders;
            using Rask.Data;

            namespace Shop
            {
                public enum Module { Fleet, Tachograph }

                public sealed class Driver : Aggregate<Guid>
                {
                    public string? Card { get; private set; }
                    public static void Configure(EntityTypeBuilder<Driver> b) => b.Gated(d => d.Card, Module.Tachograph);
                }
            }
            """,
            [new GatedMembersGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Core", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");

        var generated = run.GeneratedSource("__RaskGatedMembers");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("global::Rask.Data.GeneratedGates.Declare(typeof(global::Shop.Driver), \"Card\", (global::Shop.Module)(1));", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_password_is_never_read_from_the_aggregate_into_its_form()
    {
        var run = RunWithForms("""
            using System;
            using Rask.Data;
            using Rask.Values;

            namespace Shop
            {
                public sealed partial record Secret(string Value) : Password(Value, MinLength: 8);

                public sealed partial class Driver : Aggregate<Guid>
                {
                    public Secret Code { get; private set; } = null!;
                    public void Recode(Secret code) => Code = code;
                }
            }
            """);

        var forms = run.GeneratedSource("Shop.Driver.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain("Code = aggregate", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void A_bare_call_inside_the_aggregate_never_reaches_the_entry()
    {
        var run = Run(Tagged("""
            public int Level { get; private set; }
            public void Bump(int level) => Level = level;
            public Task Again(Guid other) => Bump(other, 0, 4);
            """));

        var errors = run.GeneratedCompileErrors();

        Assert.Contains(errors, static e => e.Id == "CS1501");
    }

    [Fact]
    public void The_entry_named_by_its_type_and_the_method_on_an_instance_both_compile_inside_the_aggregate()
    {
        var run = Run(Tagged("""
            public int Level { get; private set; }
            public void Bump(int level) => Level = level;
            public Task Other(Guid other) => Tag.Bump(other, new global::Rask.Values.RowVersion(1), 4);
            public void Twice(int level) { Bump(level); this.Bump(level); }
            """));

        var errors = run.GeneratedCompileErrors();

        Assert.Empty(errors);
    }

    [Fact]
    public void An_aggregate_that_declares_ArchivedAt_and_opens_Archive_and_Restore_gets_both_entries_calling_its_openers()
    {
        var run = RunWithCore("""
            using System;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public sealed class Bay : Aggregate<Guid>
            {
                private Bay() { }
                public Moment? ArchivedAt { get; }
                public new void Archive() => base.Archive();
                public new void Restore() => base.Restore();
            }
            """);

        var generated = run.GeneratedSource("Shop.Bay.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public static global::System.Threading.Tasks.Task Archive(global::System.Guid id, global::Rask.Values.RowVersion version,", generated, StringComparison.Ordinal);
        Assert.Contains("public static global::System.Threading.Tasks.Task Restore(global::System.Guid id, global::Rask.Values.RowVersion version,", generated, StringComparison.Ordinal);
        Assert.Contains("public static global::System.Threading.Tasks.Task Archive(global::System.Guid id, global::System.Threading.CancellationToken cancellationToken) =>", generated, StringComparison.Ordinal);
        Assert.Contains("public static global::System.Threading.Tasks.Task Archive(global::System.Guid id) =>", generated, StringComparison.Ordinal);
        Assert.Contains("public static global::System.Threading.Tasks.Task Restore(global::System.Guid id) =>", generated, StringComparison.Ordinal);
        Assert.Contains("__aggregate.Archive(); return global::System.Threading.Tasks.Task.CompletedTask;", generated, StringComparison.Ordinal);
        Assert.Contains("__aggregate.Restore(); return global::System.Threading.Tasks.Task.CompletedTask;", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void An_aggregate_that_opens_Archive_alone_gets_no_Restore_entry()
    {
        var run = RunWithCore("""
            using System;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public sealed class Bay : Aggregate<Guid>
            {
                private Bay() { }
                public Moment? ArchivedAt { get; private set; }
                public new void Archive() => base.Archive();
                public void Rename(string name) { }
            }
            """);

        var generated = run.GeneratedSource("Shop.Bay.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("Task Archive(global::System.Guid id, global::Rask.Values.RowVersion version,", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("Task Restore(", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void An_aggregate_without_an_ArchivedAt_gets_no_archive_entry_even_when_it_opens_Archive()
    {
        var run = RunWithCore("""
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Bay : Aggregate<Guid>
            {
                private Bay() { }
                public new void Archive() => base.Archive();
                public new void Restore() => base.Restore();
                public void Rename(string name) { }
            }
            """);

        var generated = run.GeneratedSource("Shop.Bay.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain("Task Archive(", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("Task Restore(", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void An_aggregate_that_declares_ArchivedAt_but_opens_nothing_gets_no_archive_entry()
    {
        var run = RunWithCore("""
            using System;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public sealed class Bay : Aggregate<Guid>
            {
                private Bay() { }
                public Moment? ArchivedAt { get; }
                public void Rename(string name) { }
            }
            """);

        var generated = run.GeneratedSource("Shop.Bay.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain("Task Archive(", generated, StringComparison.Ordinal);
    }

    private static GeneratorRun RunWithCore(string source) =>
        GeneratorHarness.Run(
            source,
            [new OperationGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Core", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            source,
            [new OperationGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Core", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");

    // With the generated writes beside the entries, as an app builds: Find, Save, Update and Delete.
    private static GeneratorRun RunWithWrites(string source) =>
        GeneratorHarness.Run(
            source,
            [new OperationGenerator(), new ModelInputGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Core", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");

    private static GeneratorRun RunWithForms(string source) =>
        GeneratorHarness.Run(
            source,
            [new OperationGenerator(), new ValueObjectFactoryGenerator(), new SecretValueGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Core", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");

    // A partial, versioned Tag around the members given.
    [Fact]
    public void A_reason_and_a_row_lock_in_Configure_reach_the_entry_that_compiles()
    {
        var run = Run(Tagged("""
            public int Level { get; private set; }
            public void Bump(int level) => Level = level;
            public void Raise(int level) => Level = level;
            public static System.Threading.Tasks.Task<Tag> Open() => Create<Tag>(() => new Tag() { Id = Guid.NewGuid() });
            public static void Configure(EntityTypeBuilder<Tag> b)
            {
                b.Operation(t => t.Bump, manyAggregates: "A tag is bumped with its board", forUpdate: true);
                b.Operation(nameof(Open), manyAggregates: "A tag opens its board");
            }
            """));

        var generated = run.GeneratedSource("Shop.Tag.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("Run<global::Shop.Tag>(\"Bump\", null, \"A tag is bumped with its board\", static (key, token) => global::Rask.Data.GeneratedLocks.Row<global::Shop.Tag>(key, token), id!,", generated, StringComparison.Ordinal);
        Assert.Contains("Run<global::Shop.Tag>(\"Raise\", null, id!,", generated, StringComparison.Ordinal);
        Assert.Contains("static __operation => __operation switch { \"Open\" => \"A tag opens its board\", _ => null });", generated, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_Update_of_its_own_beside_the_base_s_is_locked_through_its_request_and_compiles()
    {
        var source = Tagged("""
            public int Level { get; private set; }
            public void Update(int level) => Level = level;
            public static void Configure(EntityTypeBuilder<Tag> b) => b.Operation<Tag.UpdateRequest>(forUpdate: true);
            """);

        var run = Run(source);
        var diagnostics = await Analyze(source, new UnreadConfigurationAnalyzer());

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("Run<global::Shop.Tag>(\"Update\", null, null, static (key, token) => global::Rask.Data.GeneratedLocks.Row<global::Shop.Tag>(key, token), id!,",
            run.GeneratedSource("Shop.Tag.Operations"), StringComparison.Ordinal);
        Assert.DoesNotContain(diagnostics, static d => d.Id == "RASK172");
    }

    [Fact]
    public void A_request_form_with_a_reason_in_place_reaches_the_entry()
    {
        var run = Run(Tagged("""
            public int Level { get; private set; }
            public void Bump(int level) => Level = level;
            public static void Configure(EntityTypeBuilder<Tag> b) => b.Operation<Tag.BumpRequest>("A tag is bumped with its board");
            """));

        var generated = run.GeneratedSource("Shop.Tag.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("Run<global::Shop.Tag>(\"Bump\", null, \"A tag is bumped with its board\", null, id!,", generated, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_request_that_names_no_operation_is_RASK172()
    {
        var source = Tagged("""
            public int Level { get; private set; }
            public void Bump(int level) => Level = level;
            public sealed class Nothing { }
            public static void Configure(EntityTypeBuilder<Tag> b) => b.Operation<Tag.Nothing>(forUpdate: true);
            """);

        var diagnostics = await Analyze(source, new UnreadConfigurationAnalyzer());

        var refused = Assert.Single(diagnostics, static d => d.Id == "RASK172");
        Assert.Contains("its request names no operation of 'Tag'", refused.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("partial class Tag", "public void Weigh(System.IO.Stream scale) => Level = (int)scale.Length;", "its parameter 'scale' (System.IO.Stream) is no value a request holds")]
    [InlineData("class Tag", "public void Weigh(int scale) => Level = scale;", "the aggregate is not declared partial")]
    public async Task A_request_that_is_not_generated_is_RASK172_saying_why(string declared, string operation, string why)
    {
        var source = Tagged("public int Level { get; private set; }\n" + operation +
                            "\npublic static void Configure(EntityTypeBuilder<Tag> b) => b.Operation<Tag.WeighRequest>(forUpdate: true);")
            .Replace("partial class Tag", declared, StringComparison.Ordinal);

        var diagnostics = await Analyze(source, new UnreadConfigurationAnalyzer(), missing: "WeighRequest");

        var refused = Assert.Single(diagnostics, static d => d.Id == "RASK172").GetMessage(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains("'Tag.WeighRequest' is not generated, as " + why + " — write it directly in the static Configure of 'Tag', the operation as a lambda", refused, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_child_collection_to_lock_given_in_place_is_not_read_as_roles()
    {
        var source = """
            private readonly System.Collections.Generic.List<Peg> _pegs = [];
            public System.Collections.Generic.IReadOnlyCollection<Peg> Pegs => _pegs;
            public void Hang(string name) => _pegs.Add(Peg.Named(name));
            public static void Configure(EntityTypeBuilder<Tag> b) => b.Operation(t => t.Hang, t => t.Pegs);
            }

            public sealed class Peg : Entity<Guid>
            {
                public string Name { get; private set; } = "";
                public static Peg Named(string name) => new() { Id = Guid.NewGuid(), Name = name };
            """;

        var generated = Run(Tagged(source)).GeneratedSource("Shop.Tag.Operations");
        var diagnostics = await Analyze(Tagged(source), new UnreadConfigurationAnalyzer());

        Assert.Contains("GeneratedLocks.Children<global::Shop.Tag, global::Shop.Peg>(key, \"Pegs\", token)", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(diagnostics, static d => d.Id == "RASK172");
    }

    [Fact]
    public async Task A_reason_that_is_not_a_constant_is_RASK172_and_no_entry_runs_without_it()
    {
        var source = """
            private static readonly string Why = "board";
            public int Level { get; private set; }
            public void Bump(int level) => Level = level;
            public static void Configure(EntityTypeBuilder<Tag> b) => b.Operation(t => t.Bump, manyAggregates: Why);
            """;

        var run = Run(Tagged(source));
        var diagnostics = await Analyze(Tagged(source), new UnreadConfigurationAnalyzer());

        Assert.Contains("manyAggregates reason is not a constant", Assert.Single(diagnostics, static d => d.Id == "RASK172").GetMessage(), StringComparison.Ordinal);
        Assert.DoesNotContain(" Bump(", run.GeneratedSource("Shop.Tag.Operations"), StringComparison.Ordinal);
    }

    private static string Tagged(string members) => $$"""
        using System;
        using System.Threading.Tasks;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask.Data;
        namespace Shop
        {
            public sealed partial class Tag : Aggregate<Guid>
            {
        {{members}}
            }
        }
        """;

    // The analyzer runs over the snippet AND the entries the generator writes for it, as a build does.
    // `missing` names the one type the snippet is to lack: what the analyzer explains beside the compiler's own error.
    private static async Task<IReadOnlyList<Diagnostic>> Analyze(string source, DiagnosticAnalyzer analyzer, string? missing = null)
    {
        var run = Run(source);

        Assert.All(run.GeneratedCompileErrors(), d => Assert.Contains($"'{missing}' does not exist", d.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal));
        var generated = run.RunResult.Results
            .SelectMany(static r => r.GeneratedSources)
            .Select(static g => CSharpSyntaxTree.ParseText(g.SourceText, new CSharpParseOptions(LanguageVersion.Latest), path: g.HintName));
        return await run.Compilation.AddSyntaxTrees(generated)
            .WithAnalyzers(ImmutableArray.Create(analyzer))
            .GetAnalyzerDiagnosticsAsync();
    }
}
