using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     A <c>Country</c>, a <c>Currency</c>, a <c>Culture</c> or a code of the app's is a value a request holds, wherever an entry
///     takes one; an entry that takes a value no request holds gets no request, and where one is written RASK383 names the parameter.
/// </summary>
public class IsoCodeRequestTests
{
    private static string Shop(string members, string page = "") => $$"""
        using System;
        using System.Collections.Generic;
        using System.Threading.Tasks;
        using Rask.Data;
        using Rask.Values;

        namespace Trade
        {
            public sealed partial record FuelType : Code
            {
                private FuelType(int id, string code) : base(id, code) { }
                public static readonly FuelType Diesel = new(1, "D");
            }

            public sealed partial record Place(string City, Country Country, Country? Second) : Value;

            public sealed partial class Shop : Aggregate<Guid>
            {
                private Shop() { }
                {{members}}
            }

            public static class Page
            {
                public static async Task Run(Guid id)
                {
                    await Task.CompletedTask;
                    {{page}}
                }
            }
        }
        """;

    private const string Stored = """
        public string Name { get; private set; } = "";
        public Country Country { get; private set; } = Country.HU;
        public Currency Currency { get; private set; } = Currency.HUF;
        public Country? BankCountry { get; private set; }
        """;

    private const string Written = Stored + """

        public static Task<Shop> Create(string name, Country country, Currency currency, Country? bankCountry = null) =>
            Create<Shop>(() => new Shop() { Id = Guid.CreateVersion7(), Name = name, Country = country, Currency = currency, BankCountry = bankCountry });
        public void Update(string name, Country country, Currency currency, Country? bankCountry = null) =>
            (Name, Country, Currency, BankCountry) = (name, country, currency, bankCountry);
        """;

    [Fact]
    public void A_written_create_and_update_that_take_a_country_and_a_currency_get_the_entries_that_take_their_request()
    {
        var run = RunWithForms(Shop(Written, """
            Shop shop = await Shop.Create(new() { Name = "Tea", Country = Country.AT, Currency = Currency.EUR });
            await Shop.Update(shop.Id, new() { Name = "Tea", Country = Country.AT, Currency = Currency.EUR, BankCountry = Country.DE });
            await Shop.Update(id, await Shop.UpdateRequest.Of(id));
            """));

        var forms = run.GeneratedSource("Trade.Shop.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(run.RunResult.Diagnostics, static d => d.Id == "RASK188");
        Assert.Contains("public global::Rask.Values.Country? Country { get; set; }", forms, StringComparison.Ordinal);
        Assert.Contains("public global::Rask.Values.Currency? Currency { get; set; }", forms, StringComparison.Ordinal);
        Assert.Contains("Country = aggregate.Country, Currency = aggregate.Currency, BankCountry = aggregate.BankCountry", forms, StringComparison.Ordinal);
        Assert.Contains("public const string __Needed = \"Name,Country,Currency\";", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void A_step_that_takes_a_culture_or_a_code_gets_its_request()
    {
        var run = RunWithForms(Shop("""
            public Culture Language { get; private set; } = Culture.Hu;
            public FuelType Fuel { get; private set; } = FuelType.Diesel;
            public void Speak(Culture language) => Language = language;
            public void Fill(FuelType fuel) => Fuel = fuel;
            """, """
            await Shop.Speak(id, new Shop.SpeakRequest { Language = Culture.En });
            await Shop.Fill(id, new Shop.FillRequest { Fuel = FuelType.Diesel });
            """));

        var forms = run.GeneratedSource("Trade.Shop.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public global::Rask.Values.Culture? Language { get; set; }", forms, StringComparison.Ordinal);
        Assert.Contains("public global::Trade.FuelType? Fuel { get; set; }", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void A_country_inside_a_value_object_or_a_row_is_a_member_of_its_group_or_its_row()
    {
        var run = RunWithForms(Shop("""
            public Place? Seat { get; private set; }
            public sealed record Branch(string City, Country Country, Currency? Currency);
            public void Move(Place seat) => Seat = seat;
            public void Open(IReadOnlyList<Branch> branches) => Seat = Place.Create(branches[0].City, branches[0].Country, null);
            """, """
            await Shop.Move(id, new Shop.MoveRequest { Seat = new() { City = "Wien", Country = Country.AT } });
            await Shop.Open(id, new Shop.OpenRequest { Branches = [new() { City = "Wien", Country = Country.AT }] });
            """));

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(run.RunResult.Diagnostics, static d => d.Id == "RASK188");
    }

    [Fact]
    public void The_opener_of_the_generated_request_and_of_a_draft_hold_them_too()
    {
        var run = RunWithForms(Shop(Stored + """

            public sealed record FromFile(string Name, Country Country, Currency Currency, Country? BankCountry);
            public static Task<Shop> Create(CreateRequest r) => Create<Shop>(r);
            public static Task<Shop> Create(FromFile r) => Create<Shop>(r);
            public void Update(UpdateRequest r) => base.Update(r);
            public static object Open(Rask.Core.RaskSeed_Form form, Guid id) => form.For(Shop.Update, id);
            """, """
            await Shop.Create(new Shop.CreateRequest { Name = "Tea", Country = Country.AT });
            await Shop.Create(new Shop.FromFile("Tea", Country.AT, Currency.EUR, null));
            await Shop.Update(id, new() { Country = Country.AT });
            """));

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(run.RunResult.Diagnostics, static d => d.Id == "RASK353" || d.GetMessage(System.Globalization.CultureInfo.InvariantCulture).Contains("its parameter", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("new Shop.CreateRequest { Name = \"Tea\" }")]
    [InlineData("await Shop.Create(new() { Name = \"Tea\" })")]
    [InlineData("await Shop.Create(new Shop.CreateRequest { Name = \"Tea\" })")]
    public async Task An_entry_whose_parameter_no_request_holds_gets_no_request_and_RASK383_names_the_parameter_where_one_is_written(string used)
    {
        var source = Shop("""
            public string Name { get; private set; } = "";
            public long Size { get; private set; }
            public static Task<Shop> Create(string name, System.IO.Stream logo) =>
                Create<Shop>(() => new Shop() { Id = Guid.CreateVersion7(), Name = name, Size = logo.Length });
            """, "var made = " + used + ";");

        var run = RunWithForms(source);
        var diagnostics = await Analyze(run);

        Assert.DoesNotContain("class CreateRequest", string.Concat(run.RunResult.GeneratedTrees.Select(static t => t.ToString())), StringComparison.Ordinal);
        var refused = Assert.Single(diagnostics, static d => d.Id == "RASK383").GetMessage(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains("'Shop.CreateRequest' is not generated, as its parameter 'logo' (System.IO.Stream) is no value a request holds", refused, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_step_whose_parameter_no_request_holds_is_told_the_same()
    {
        var run = RunWithForms(Shop("""
            public long Size { get; private set; }
            public void Brand(System.IO.Stream logo) => Size = logo.Length;
            """, "await Shop.Brand(id, new Shop.BrandRequest());"));

        var diagnostics = await Analyze(run);

        var refused = Assert.Single(diagnostics, static d => d.Id == "RASK383").GetMessage(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains("'Shop.BrandRequest' is not generated, as its parameter 'logo' (System.IO.Stream) is no value a request holds", refused, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_entry_called_with_its_parameters_is_told_nothing()
    {
        var run = RunWithForms(Shop("""
            public string Name { get; private set; } = "";
            public static Task<Shop> Create(string name, System.IO.Stream logo) =>
                Create<Shop>(() => new Shop() { Id = Guid.CreateVersion7(), Name = name + logo.Length });
            """, "await Shop.Create(\"Tea\", System.IO.Stream.Null);"));

        var diagnostics = await Analyze(run);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(diagnostics, static d => d.Id == "RASK383");
    }

    private static async Task<IReadOnlyList<Diagnostic>> Analyze(GeneratorRun run)
    {
        var generated = run.RunResult.Results
            .SelectMany(static r => r.GeneratedSources)
            .Select(static g => CSharpSyntaxTree.ParseText(g.SourceText, new CSharpParseOptions(LanguageVersion.Latest), path: g.HintName));
        return await run.Compilation.AddSyntaxTrees(generated)
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new UngeneratedRequestAnalyzer()))
            .GetAnalyzerDiagnosticsAsync();
    }

    private static GeneratorRun RunWithForms(string source) =>
        GeneratorHarness.Run(
            source,
            [new OperationGenerator(), new ValueObjectFactoryGenerator(), new CodeGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Core", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");
}
