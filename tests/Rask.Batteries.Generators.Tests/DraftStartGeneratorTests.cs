using System.Globalization;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     Where a create's members start: one the draft leaves out is not written, so its initializer stands; the generated
///     <c>CreateRequest</c> starts at the initializer generated code can say again; and RASK354 is left to a member that may
///     not be null and starts at nothing.
/// </summary>
public class DraftStartGeneratorTests
{
    private const string DraftOpener = "public static Task<Yard> Create(YardDraft d) => Create<Yard>(d);";

    private const string RequestOpener = "public static Task<Yard> Create(CreateRequest r) => Create<Yard>(r);\n        public void Update(UpdateRequest r) => base.Update(r);";

    private const string Starts = """

                public static class Starts
                {
                    public static readonly bool Held = true;
                    public static bool Active => true;
                    public static bool Asked() => true;
                }
        """;

    private static string Package(string members, string opener) => $$"""
        using System;
        using System.Collections.Generic;
        using System.Threading.Tasks;
        using Rask;
        using Rask.Data;
        using Rask.Values;

        namespace Package
        {
            public enum Grade { Box, Tube }

            public sealed partial record Label(string Value) : Text(Value, MaxLength: 10);

            public sealed partial record Box(int Width, int Height) : Value;

            public sealed record Total(decimal Amount, string Currency)
            {
                public static readonly Total None = new(0m, "EUR");
                public static Total Unset { get; } = new(0m, "");
                public static Total Today => new(DateTime.UtcNow.Day, "EUR");
            }

            public sealed partial class Yard : Aggregate<Guid>
            {
                private Yard() { }
                public string Name { get; private set; } = "";
                {{members}}

                {{opener}}
            }

            public sealed record YardDraft(string Name);
        }
        """;

    [Theory]
    [InlineData("public string? Note { get; private set; } = \"x\";")]
    [InlineData("public string? Note { get; private set; }")]
    [InlineData("public bool Active { get; private set; } = true;")]
    [InlineData("public bool Active { get; private set; } = false;")]
    [InlineData("public int Slots { get; private set; } = 0;")]
    [InlineData("public Grade Grade { get; private set; } = Grade.Tube;")]
    [InlineData("public Label Label { get; private set; } = Label.Create(\"main\");")]
    [InlineData("public Total Sum { get; private set; } = new(0m, \"EUR\");")]
    [InlineData("public DateTimeOffset At { get; private set; } = Clock.Now;")]
    [InlineData("public List<string> Tags { get; private set; } = [];")]
    public void A_member_that_starts_somewhere_may_be_left_off_the_draft_and_is_not_written(string member)
    {
        var run = Run(Package(member, DraftOpener));

        var mapping = Method(run.GeneratedSource("Package.Yard.Operations"), " __Draft0(");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(run.Diagnostics, static d => d.Id == "RASK354");
        Assert.DoesNotContain("default;", mapping, StringComparison.Ordinal);
        Assert.DoesNotContain(member.Split(' ')[2], mapping, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Active", "public bool Active { get; private set; }")]
    [InlineData("Slots", "public int Slots { get; private set; }")]
    [InlineData("Slots", "public int Slots { get; private set; } = default;")]
    [InlineData("Label", "public Label Label { get; private set; } = null!;")]
    [InlineData("Label", "public Label Label { get; private set; } = default!;")]
    [InlineData("Label", "public Label Label { get; private set; } = new(\"\");")]
    [InlineData("Code", "public string Code { get; private set; } = \"\";")]
    [InlineData("Code", "public string Code { get; private set; } = string.Empty;")]
    public void A_member_that_starts_at_nothing_is_RASK354_when_the_draft_leaves_it_out(string name, string member)
    {
        var run = Run(Package(member, DraftOpener));

        var diagnostic = Assert.Single(run.Diagnostics, static d => d.Id == "RASK354");

        Assert.Contains(
            "has no '" + name + "', which Yard may not be without and gives no value of its own",
            diagnostic.GetMessage(CultureInfo.InvariantCulture),
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public string? Note { get; private set; } = \"x\";", "public string? Note { get; set; } = \"x\";")]
    [InlineData("public string Code { get; private set; } = \"A1\";", "public string Code { get; set; } = \"A1\";")]
    [InlineData("public bool Active { get; private set; } = true;", "public bool Active { get; set; } = true;")]
    [InlineData("public int Slots { get; private set; } = 12;", "internal int? __Slots = 12;")]
    [InlineData("public int? Slots { get; private set; } = 12;", "public int? Slots { get; set; } = 12;")]
    [InlineData("public Grade Grade { get; private set; } = Grade.Tube;", "internal global::Package.Grade? __Grade = (global::Package.Grade)(1);")]
    [InlineData("public Label? Label { get; private set; } = Label.Create(\"main\");", "public string? Label { get; set; } = (global::Package.Label.Create(\"main\")).Value;")]
    [InlineData("public Total? Sum { get; private set; } = new(1m, \"EUR\");", "public global::Package.Total? Sum { get; set; } = new global::Package.Total(@Amount: 1m, @Currency: \"EUR\");")]
    [InlineData("public Total? Sum { get; private set; } = Total.None;", "public global::Package.Total? Sum { get; set; } = global::Package.Total.None;")]
    [InlineData("public Total? Sum { get; private set; } = Total.Unset;", "public global::Package.Total? Sum { get; set; } = global::Package.Total.Unset;")]
    [InlineData("public List<string> Tags { get; private set; } = [\"a\", \"b\"];", "Tags { get; set; } = [\"a\", \"b\"];")]
    [InlineData("public Box? Box { get; private set; } = Box.Create(3, 4);", "public BoxFields Box { get; set { field = value ?? new(); } } = (global::Package.Box.Create(3, 4)) is { } __Box ? new global::Package.Yard.CreateRequest.BoxFields { __Width = __Box.Width, __Height = __Box.Height } : new();")]
    public void The_create_request_starts_at_the_initializer_and_the_update_request_does_not(string member, string started)
    {
        var run = Run(Package(member, RequestOpener));

        var forms = run.GeneratedSource("Package.Yard.OperationForms");
        var update = forms.IndexOf("partial class UpdateRequest", StringComparison.Ordinal);
        var start = started.Substring(started.IndexOf("= ", StringComparison.Ordinal));

        Assert.Empty(run.GeneratedCompileErrors());
        // An update's setter says `__set_Active = true;`, which starts nothing.
        var updated = forms.Substring(update, forms.IndexOf("OperationForms", update, StringComparison.Ordinal) - update).Replace(" = true; } }", " } }", StringComparison.Ordinal);
        Assert.Contains(started, forms.Substring(0, update), StringComparison.Ordinal);
        Assert.DoesNotContain(start, updated, StringComparison.Ordinal);
    }

    // What generated code cannot safely say again: the clock, a call that may answer differently each time, a computed static.
    [Theory]
    [InlineData("public DateTimeOffset At { get; private set; } = Clock.Now;", "internal global::System.DateTimeOffset? __At;")]
    [InlineData("public Guid? Token { get; private set; } = Guid.NewGuid();", "Token { get; set { field = value; __set_Token = true; } }\n")]
    [InlineData("public Total? Sum { get; private set; } = Total.Today;", "public global::Package.Total? Sum { get; set { field = value; __set_Sum = true; } }\n")]
    [InlineData("public string Code { get; private set; } = Guid.NewGuid().ToString();", "public string Code { get; set { field = value; __set_Code = true; } } = \"\";")]
    [InlineData("public bool Active { get; private set; } = DateTime.UtcNow.Day > 0;", "public bool Active { get; set { field = value; __set_Active = true; } }\n")]
    public void An_initializer_that_cannot_be_said_again_leaves_the_request_empty(string member, string started)
    {
        var run = Run(Package(member, RequestOpener));

        var forms = run.GeneratedSource("Package.Yard.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(started, forms.Substring(0, forms.IndexOf("partial class UpdateRequest", StringComparison.Ordinal)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public Guid? Token { get; private set; } = Guid.NewGuid();", "Token", "!request.__set_Token")]
    [InlineData("public Total? Sum { get; private set; } = Total.Today;", "Sum", "!request.__set_Sum")]
    [InlineData("public bool Active { get; private set; } = DateTime.UtcNow.Day > 0;", "Active", "!request.__set_Active")]
    [InlineData("public Box? Size { get; private set; } = Box.Create(DateTime.UtcNow.Day, 4);", "Size", "!request.__set_Size && !request.Size.__touched")]
    public void A_member_nothing_set_is_not_written_over_an_initializer_the_request_cannot_say(string member, string name, string unset)
    {
        var run = Run(Package(member, RequestOpener));

        var create = Method(run.GeneratedSource("Package.Yard.Operations"), " __Create0(");
        var drafted = Method(run.GeneratedSource("Package.Yard.OperationForms"), " __CreateDrafted(");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(", bool __unset_" + name + " = false)", create, StringComparison.Ordinal);
        Assert.Contains("if (!__unset_" + name + ") { ", create, StringComparison.Ordinal);
        Assert.Contains("__unset_" + name + ": " + unset + ")", drafted, StringComparison.Ordinal);
    }

    // One the request starts at, one that starts at nothing, and one refused as required while it is empty.
    [Theory]
    [InlineData("public string? Note { get; private set; } = \"x\";")]
    [InlineData("public string? Note { get; private set; }")]
    [InlineData("public string Code { get; private set; } = \"\";")]
    [InlineData("public bool Active { get; private set; } = true;")]
    [InlineData("public DateTimeOffset At { get; private set; } = Clock.Now;")]
    [InlineData("public Label Label { get; private set; } = Label.Create(Guid.NewGuid().ToString());")]
    public void Only_a_member_the_request_cannot_start_and_takes_unset_is_tracked(string member)
    {
        var run = Run(Package(member, RequestOpener));

        // The UpdateRequest after it tracks every member, as it keeps what is stored.
        var forms = run.GeneratedSource("Package.Yard.OperationForms");
        var create = forms.Substring(0, forms.IndexOf("partial class UpdateRequest", StringComparison.Ordinal));

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain("__set_", create, StringComparison.Ordinal);
        Assert.DoesNotContain("__unset_", run.GeneratedSource("Package.Yard.Operations"), StringComparison.Ordinal);
    }

    [Fact]
    public void What_an_app_calls_says_nothing_of_the_members_nothing_set()
    {
        var run = Run(Package("public Guid? Token { get; private set; } = Guid.NewGuid();", RequestOpener));

        var said = (run.GeneratedSource("Package.Yard.OperationForms") + run.GeneratedSource("Package.Yard.Operations"))
            .Split('\n')
            .Where(static line => line.TrimStart().StartsWith("public ", StringComparison.Ordinal) && line.Contains('('));

        Assert.NotEmpty(said);
        Assert.DoesNotContain(said, static line => line.Contains("__unset_", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("DateTime.UtcNow.Day > 0")]
    [InlineData("Starts.Active")]
    [InlineData("Starts.Asked()")]
    public void A_bool_the_create_request_cannot_start_where_the_aggregate_does_is_RASK380(string starts)
    {
        var run = Run(Package("public bool Active { get; private set; } = " + starts + ";" + Starts, RequestOpener));

        var diagnostic = Assert.Single(run.Diagnostics, static d => d.Id == "RASK380");

        Assert.Equal(Microsoft.CodeAnalysis.DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.StartsWith(
            "'Yard.Active' starts at '" + starts + "', which the generated Yard.CreateRequest cannot say again: a form over it draws the box unticked",
            diagnostic.GetMessage(CultureInfo.InvariantCulture),
            StringComparison.Ordinal);
    }

    // A value the request starts at, a member drawn empty rather than unticked, and a request no opener takes.
    [Theory]
    [InlineData("public bool Active { get; private set; } = true;", RequestOpener)]
    [InlineData("public bool Active { get; private set; } = !false;", RequestOpener)]
    [InlineData("public bool Active { get; private set; }", RequestOpener)]
    [InlineData("public bool Active { get; private set; } = Starts.Held;" + Starts, RequestOpener)]
    [InlineData("public bool? Active { get; private set; } = Starts.Active;" + Starts, RequestOpener)]
    [InlineData("public string? Note { get; private set; } = Guid.NewGuid().ToString();", RequestOpener)]
    [InlineData("public bool Active { get; private set; } = Starts.Active;" + Starts, DraftOpener)]
    public void No_other_member_is_RASK380(string member, string opener)
    {
        var run = Run(Package(member, opener));

        var told = run.Diagnostics.Where(static d => d.Id == "RASK380");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Empty(told);
    }

    [Fact]
    public void RASK380_is_silenced_at_its_line()
    {
        var run = Run(Package(
            "\n#pragma warning disable RASK380\npublic bool Active { get; private set; } = Starts.Active;\n#pragma warning restore RASK380\n" + Starts,
            RequestOpener));

        var told = run.Diagnostics.Where(static d => d.Id == "RASK380" && !d.IsSuppressed);

        Assert.Empty(told);
    }

    [Fact]
    public void A_bool_of_a_child_row_the_request_holds_is_RASK380_too()
    {
        var run = Run(Package(
            "public HasMany<Valve> Valves { get; } = [];" + Starts,
            RequestOpener).Replace(
            "public sealed record YardDraft(string Name);",
            """
            public sealed partial class Valve : Entity<Guid>
                {
                    private Valve() { }
                    public bool Open { get; private set; } = DateTime.UtcNow.Day > 0;
                }
            """,
            StringComparison.Ordinal));

        var diagnostic = Assert.Single(run.Diagnostics, static d => d.Id == "RASK380");

        Assert.Contains("'Valve.Open' starts at 'DateTime.UtcNow.Day > 0'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    // The text of the generated method that `name` starts, through its closing brace.
    private static string Method(string generated, string name)
    {
        var start = generated.IndexOf(name, StringComparison.Ordinal);
        var end = generated.IndexOf("\n    }", start, StringComparison.Ordinal);
        return generated.Substring(start, end - start);
    }

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            source,
            [new OperationGenerator(), new BelongsToGenerator(), new ValueObjectFactoryGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Core", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");
}
