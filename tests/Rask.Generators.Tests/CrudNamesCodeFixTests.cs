using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>The fixes of RASK138 (rename to Create / Update) and RASK173 / RASK351 (make the factory the public opener).</summary>
public class CrudNamesCodeFixTests
{
    // An aggregate whose generated entries are written by hand, as the generator would write them for these names.
    private static string Source(string members, string entries, string work, string traits = "") => $$"""
        using System;
        using System.CodeDom.Compiler;
        using System.Threading;
        using System.Threading.Tasks;
        using Rask.Data;
        namespace Shop;
        public sealed class Supply : Aggregate<Guid>{{traits}}
        {
            private Supply() { }
            public string Note { get; private set; } = "";
        {{members}}
        }
        public static class SupplyOperations
        {
            extension(Supply)
            {
        {{entries}}
            }
        }
        public static class Form
        {
            public static int For(Func<string, CancellationToken, Task<Guid>> operation) => 0;
            public static int For(Func<Guid, int, string, CancellationToken, Task> operation, Guid id) => 0;
        }
        public static class Page
        {
            public static async Task Run(Guid id, int version)
            {
        {{work}}
            }
        }
        """;

    private const string RegisterEntries = """
                [GeneratedCode("Rask.Operations", "1")]
                public static Task<Guid> Register(string note, CancellationToken cancellationToken = default) => Task.FromResult(Guid.Empty);
                [GeneratedCode("Rask.Operations", "1")]
                public static bool MayRegister => true;
        """;

    private const string ChangeEntries = """
                [GeneratedCode("Rask.Operations", "1")]
                public static Task Change(Guid id, int version, string note, CancellationToken cancellationToken = default) => Task.CompletedTask;
        """;

    [Fact]
    public async Task The_RASK138_fix_renames_a_factory_its_entry_and_every_call_to_Create()
    {
        var source = Source(
            "public static Task<Supply> Register(string note) => Create<Supply>(() => new Supply { Note = note });",
            RegisterEntries,
            "_ = Form.For(Supply.Register);\n        await Supply.Register(\"x\");\n        _ = Supply.MayRegister;");

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new CrudNamesAnalyzer(), new CrudRenameCodeFixProvider(), "RASK138", source, "Rask.Data");

        Assert.Contains("public static Task<Supply> Create(string note) => Create<Supply>(", fixed_, StringComparison.Ordinal);
        Assert.Contains("_ = Form.For(Supply.Create);", fixed_, StringComparison.Ordinal);
        Assert.Contains("await Supply.Create(\"x\");", fixed_, StringComparison.Ordinal);
        Assert.Contains("_ = Supply.MayCreate;", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("Supply.Register", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK138_fix_renames_a_Change_to_Update_and_its_calls_and_adds_no_marker()
    {
        var source = Source(
            "public void Change(string note) => Note = note;\n    public void Twice(string note) { Change(note); this.Change(note); }",
            ChangeEntries,
            "_ = Form.For(Supply.Change, id);\n        await Supply.Change(id, version, \"x\");");

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new CrudNamesAnalyzer(), new CrudRenameCodeFixProvider(), "RASK138", source, "Rask.Data");

        Assert.Contains("public sealed class Supply : Aggregate<Guid>\n", fixed_.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains("public void Update(string note) => Note = note;", fixed_, StringComparison.Ordinal);
        Assert.Contains("{ Update(note); this.Update(note); }", fixed_, StringComparison.Ordinal);
        Assert.Contains("_ = Form.For(Supply.Update, id);", fixed_, StringComparison.Ordinal);
        Assert.Contains("await Supply.Update(id, version, \"x\");", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_renames_each_aggregate_once()
    {
        var source = Source(
            "public static Task<Supply> Register(string note) => Create<Supply>(() => new Supply { Note = note });",
            RegisterEntries,
            "_ = Form.For(Supply.Register);\n        _ = Form.For(Supply.Register);");

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAllAsync(
            new CrudNamesAnalyzer(), new CrudRenameCodeFixProvider(), "RASK138", source, "Rask.Data");

        Assert.Equal(2, fixed_.Split("Form.For(Supply.Create)").Length - 1);
        Assert.Contains("public static Task<Supply> Create(string note) => Create<Supply>(", fixed_, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public static Supply Create(string note) => new() { Note = note };")]
    [InlineData("internal static Supply Create(string note) => new() { Note = note };")]
    public async Task The_RASK173_fix_makes_the_static_method_the_public_opener(string factory)
    {
        var source = Source(factory, "", "await Task.CompletedTask;");

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new CrudNamesAnalyzer(), new PrivateFactoryCodeFixProvider(), "RASK173", source, "Rask.Data");

        Assert.Contains("\npublic static Task<Supply> Create(string note) => Create<Supply>(() => new Supply() { Note = note });", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK351_fix_of_a_private_factory_makes_a_sync_expression_bodied_factory_the_opener_of_the_same_name_and_parameters()
    {
        var source = Source("private static Supply Create(string note) => new() { Note = note };", "", "await Task.CompletedTask;");

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new CrudNamesAnalyzer(), new RetiredMarkerCodeFixProvider(), "RASK351", source, "Rask.Data");

        Assert.Contains("\npublic static Task<Supply> Create(string note) => Create<Supply>(() => new Supply() { Note = note });", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK351_fix_of_a_private_factory_wraps_a_sync_block_body_in_the_build_lambda()
    {
        var source = Source(
            "private static Supply Create(string note)\n{\n    var made = new Supply { Note = note.Trim() };\n    return made;\n}",
            "",
            "await Task.CompletedTask;");

        var fixed_ = Normal(await CodeFixHarness.ApplyAnalyzerFixAsync(
            new CrudNamesAnalyzer(), new RetiredMarkerCodeFixProvider(), "RASK351", source, "Rask.Data"));

        Assert.Contains(
            "public static Task<Supply> Create(string note) => Create<Supply>(() =>\n{\n    var made = new Supply { Note = note.Trim() };\n    return made;\n});",
            fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK351_fix_of_a_private_factory_keeps_an_async_factory_async_inside_the_lambda_and_its_extra_parameter()
    {
        var source = Source(
            "private static async Task<Supply> Create(string note, int user)\n{\n    await Task.Yield();\n    return new() { Note = note + user };\n}",
            "",
            "await Task.CompletedTask;");

        var fixed_ = Normal(await CodeFixHarness.ApplyAnalyzerFixAsync(
            new CrudNamesAnalyzer(), new RetiredMarkerCodeFixProvider(), "RASK351", source, "Rask.Data"));

        Assert.Contains(
            "public static Task<Supply> Create(string note, int user) => Create<Supply>(async () =>\n{\n    await Task.Yield();\n    return new Supply() { Note = note + user };\n});",
            fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("async Task<Supply>", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK351_fix_of_a_private_factory_keeps_a_name_other_than_Create()
    {
        var source = Source("private static Supply Register(string note) => new() { Note = note };", "", "await Task.CompletedTask;");

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new CrudNamesAnalyzer(), new RetiredMarkerCodeFixProvider(), "RASK351", source, "Rask.Data");

        Assert.Contains("public static Task<Supply> Register(string note) => Create<Supply>(() => new Supply() { Note = note });", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_of_RASK351_makes_every_private_factory_an_opener()
    {
        var source = Source(
            "private static Supply Create(string note) => new() { Note = note };\nprivate static Supply Create(string note, int count) => new() { Note = note + count };\nprivate static Supply Imported(int line) => new() { Note = \"line \" + line };",
            "",
            "await Task.CompletedTask;");

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAllAsync(
            new CrudNamesAnalyzer(), new RetiredMarkerCodeFixProvider(), "RASK351", source, "Rask.Data");

        Assert.Contains("public static Task<Supply> Create(string note) => Create<Supply>(() => new Supply() { Note = note });", fixed_, StringComparison.Ordinal);
        Assert.Contains("public static Task<Supply> Create(string note, int count) => Create<Supply>(() => new Supply() { Note = note + count });", fixed_, StringComparison.Ordinal);
        Assert.Contains("public static Task<Supply> Imported(int line) => Create<Supply>(() => new Supply() { Note = \"line \" + line });", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("private static Supply", fixed_, StringComparison.Ordinal);
    }

    private static string Normal(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);
}
