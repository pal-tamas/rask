using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
/// A secret value object — <c>record ApiKey : Secret</c>, <c>record AccessKey : SecretHash</c> — gets its generated half,
/// is stored as its ciphertext (or its hash) wherever it sits, is never on the read face (a hash is, to find a row by) or
/// the generated model, is typed into an empty password field, and is never compared in a query (RASK168).
/// </summary>
public class SecretGeneratorTests
{
    private const string Partner = """
        using System;
        using Rask.Data;
        using Rask.Values;
        namespace Shop;

        public sealed partial record ApiKey : Secret;
        public sealed partial record PartnerToken : Secret;
        public sealed partial record AccessKey : SecretHash;
        public sealed record Pair(string FileId, int DbId);
        public sealed record Well
        {
            private Well() { }
            public string Name { get; init; } = "";
            public ApiKey? Key { get; init; }
            public ValueList<Pair> Pairs { get; init; } = [];
        }

        public sealed partial class Partner : Aggregate<Guid>, IHasTimestamps, IVersioned, IDeletable
        {
            private Partner() { }
            public string Name { get; private set; } = "";
            public PartnerToken? Token { get; private set; }
            public AccessKey? Access { get; private set; }
            public Well? Settings { get; private set; }
            public ValueList<Well> Wells { get; private set; } = [];

            public void Connect(Change<PartnerToken?> token) => Token = token.Applied(Token);
        }
        """;

    private static GeneratorRun Run(params IIncrementalGenerator[] generators) =>
        GeneratorHarness.Run(
            Partner,
            [new SecretValueGenerator(), .. generators],
            "Rask.Data", "Rask.Wire", "Rask.Cqrs", "Rask.Core", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");

    [Fact]
    public void A_secret_and_a_hashed_key_get_a_generated_half_that_compiles()
    {
        var run = Run();

        var (secret, hashed) = (run.GeneratedSource("Shop.ApiKey.Secret"), run.GeneratedSource("Shop.AccessKey.Secret"));

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public static ApiKey Create(string text, string? field = null)", secret, StringComparison.Ordinal);
        Assert.Contains("global::Rask.Values.IStoredSecret<ApiKey>.Purpose => \"ApiKey\"", secret, StringComparison.Ordinal);
        Assert.Contains("JsonConverter(typeof(global::Rask.Values.SecretJson<ApiKey>))", secret, StringComparison.Ordinal);
        Assert.DoesNotContain(" Of(", secret, StringComparison.Ordinal);
        Assert.Contains("public static AccessKey Of(string? presented)", hashed, StringComparison.Ordinal);
        Assert.Contains("New(string prefix = \"\")", hashed, StringComparison.Ordinal);
    }

    [Fact]
    public void A_secret_with_a_parameter_list_or_not_sealed_partial_is_RASK129()
    {
        var run = GeneratorHarness.Run(
            """
            using Rask.Values;
            namespace Shop;
            public sealed partial record Positional(string Value) : Secret(Value);
            public partial record Open : SecretHash;
            """,
            new SecretValueGenerator(),
            "Rask.Core");

        var diagnostics = run.Diagnostics.Where(static d => d.Id == "RASK129").Select(static d => d.GetMessage()).ToList();

        Assert.Equal(2, diagnostics.Count);
        Assert.Contains(diagnostics, static m => m.Contains("'Positional'", StringComparison.Ordinal) && m.Contains("no parameter list", StringComparison.Ordinal));
        Assert.Contains(diagnostics, static m => m.Contains("'Open' is declared from Rask.Values.SecretHash", StringComparison.Ordinal));
    }

    [Fact]
    public void Each_secret_type_the_model_holds_however_deep_is_converted_once()
    {
        var run = Run(new ModelRegistryGenerator());

        var registry = run.GeneratedSource("__RaskModelRegistry");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("configurationBuilder.Properties<global::Shop.ApiKey>()", registry, StringComparison.Ordinal);
        Assert.Contains(".HaveConversion<global::Rask.Data.SecretConverter<global::Shop.ApiKey>>();", registry, StringComparison.Ordinal);
        Assert.Contains(".HaveConversion<global::Rask.Data.SecretConverter<global::Shop.PartnerToken>>();", registry, StringComparison.Ordinal);
        Assert.Contains(".HaveConversion<global::Rask.Data.SecretHashConverter<global::Shop.AccessKey>>();", registry, StringComparison.Ordinal);
        Assert.Equal(2, registry.Split("Properties<global::Shop.ApiKey>()").Length);
    }

    [Fact]
    public void A_secret_is_left_off_the_read_face_on_the_row_inside_a_value_object_and_in_a_list()
    {
        var run = Run(new ReadModelGenerator());

        var face = run.GeneratedSource("Shop_PartnerRead");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(" Name { get; init; }", face, StringComparison.Ordinal);
        Assert.DoesNotContain(" Token { get;", face, StringComparison.Ordinal);
        Assert.Contains(" Access { get;", face, StringComparison.Ordinal);
        Assert.Contains(" SettingsName { get;", face, StringComparison.Ordinal);
        Assert.DoesNotContain(" SettingsKey { get;", face, StringComparison.Ordinal);
        Assert.DoesNotContain(" Wells { get;", face, StringComparison.Ordinal);
    }

    [Fact]
    public void A_change_to_a_secret_is_an_empty_password_field_that_keeps_the_stored_one()
    {
        var run = Run(new OperationGenerator(), new ValueObjectFactoryGenerator());

        var forms = run.GeneratedSource("Shop.Partner.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public string? Token { get; set; }", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("Token = aggregate", forms, StringComparison.Ordinal);
        Assert.Contains("global::Shop.PartnerToken.__Field", forms, StringComparison.Ordinal);
        Assert.Contains(": input.TokenCleared ? global::Rask.Values.Change<global::Shop.PartnerToken?>.Clear : global::Rask.Values.Change<global::Shop.PartnerToken?>.Keep", forms, StringComparison.Ordinal);
    }

    private const string Queried = """
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using Rask.Data;
        using Rask.Values;
        namespace Shop;

        public sealed partial record ApiKey : Secret { private ApiKey(string text) : base(text) { } }
        public sealed partial record AccessKey : SecretHash { private AccessKey(string text) : base(text) { } }
        public sealed class Partner : Aggregate<Guid>
        {
            private Partner() { }
            public ApiKey? Key { get; private set; }
            public AccessKey? Access { get; private set; }
        }

        """;

    [Fact]
    public async Task A_query_that_compares_a_secret_is_RASK168()
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new SecretQueryAnalyzer(), Queried + """
            public static class Lookups
            {
                public static IQueryable<Partner> ByKey(IQueryable<Partner> rows, ApiKey key) => rows.Where(p => p.Key == key);
                public static IQueryable<Partner> ByEquals(IQueryable<Partner> rows, ApiKey key) => rows.Where(p => p.Key!.Equals(key));
                public static IQueryable<Partner> Among(IQueryable<Partner> rows, List<ApiKey> keys) => rows.Where(p => keys.Contains(p.Key!));
            }
            """);

        Assert.Equal(["p.Key == key", "p.Key!.Equals(key)", "keys.Contains(p.Key!)"], diagnostics.Select(static d => d.Flagged()));
        Assert.All(diagnostics, static d => Assert.Equal(("RASK168", DiagnosticSeverity.Error), (d.Id, d.Severity)));
        Assert.Contains("'ApiKey'", diagnostics[0].GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_hashed_key_in_a_query_and_a_secret_compared_in_memory_are_not_RASK168()
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new SecretQueryAnalyzer(), Queried + """
            public static class Lookups
            {
                public static IQueryable<Partner> ByAccess(IQueryable<Partner> rows, AccessKey access) => rows.Where(p => p.Access == access);
                public static IEnumerable<Partner> InMemory(IEnumerable<Partner> rows, ApiKey key) => rows.Where(p => p.Key == key);
                public static bool Same(Partner partner, ApiKey key) => partner.Key == key;
            }
            """);

        Assert.Empty(diagnostics);
    }
}
