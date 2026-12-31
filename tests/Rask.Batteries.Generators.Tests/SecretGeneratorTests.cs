using Microsoft.CodeAnalysis;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
/// A <c>Secret</c> an aggregate holds is stored as its ciphertext, and a <c>Password</c> as its hash, wherever it sits —
/// its own column, a value object's member, a JSON collection's element — and neither is on the read face or the
/// generated model.
/// </summary>
public class SecretGeneratorTests
{
    private const string Partner = """
        using System;
        using Rask.Data;
        using Rask.Values;
        namespace Shop;

        public sealed partial record ApiKey(string Value) : Secret;
        public sealed partial record PartnerPassword(string Value) : Password(Value, MaxLength: 64, New: true);
        public sealed record Pair(string FileId, int DbId);
        public sealed record Well
        {
            private Well() { }
            public string Name { get; init; } = "";
            public ApiKey? Key { get; init; }
            public ValueList<Pair> Pairs { get; init; } = [];
        }

        public sealed class Partner : Aggregate<Guid>
        {
            public Moment CreatedAt { get; }
            public Moment UpdatedAt { get; }

            private Partner() { }
            public string Name { get; private set; } = "";
            public ApiKey? Token { get; private set; }
            public PartnerPassword Password { get; private set; } = null!;
            public Well? Settings { get; private set; }
            public ValueList<Well> Wells { get; private set; } = [];

            public new void Delete() => base.Delete();
        }
        """;

    private static GeneratorRun Run(IIncrementalGenerator generator) =>
        GeneratorHarness.Run(Partner, generator, "Rask.Data", "Rask.Core", "Microsoft.EntityFrameworkCore");

    // EF Core makes each from its type alone, which the trimmer cannot see: a browser app would lose the constructors.
    [Theory]
    [InlineData("__PartnerIdConverter")]
    [InlineData("global::Rask.Data.SecretConverter<global::Shop.ApiKey>")]
    [InlineData("global::Rask.Data.PasswordConverter<global::Shop.PartnerPassword>")]
    public void The_trimmer_keeps_the_constructor_of_every_converter_named_by_its_type(string converter)
    {
        var run = GeneratorHarness.Run(
            Partner.Replace("Aggregate<Guid>", "Aggregate<PartnerId>", StringComparison.Ordinal) + "\npublic readonly record struct PartnerId(Guid Value);",
            new ModelRegistryGenerator(), "Rask.Data", "Rask.Core", "Microsoft.EntityFrameworkCore");

        var registry = run.GeneratedSource("__RaskModelRegistry");

        Assert.Contains($".HaveConversion<{converter}>()", registry, StringComparison.Ordinal);
        Assert.Contains($"DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof({converter}))]", registry, StringComparison.Ordinal);
    }

    [Fact]
    public void Each_secret_and_password_type_the_model_holds_however_deep_is_converted_once()
    {
        var run = Run(new ModelRegistryGenerator());

        var registry = run.GeneratedSource("__RaskModelRegistry");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("configurationBuilder.Properties<global::Shop.ApiKey>()", registry, StringComparison.Ordinal);
        Assert.Contains(".HaveConversion<global::Rask.Data.SecretConverter<global::Shop.ApiKey>>();", registry, StringComparison.Ordinal);
        Assert.Contains("configurationBuilder.Properties<global::Shop.PartnerPassword>()", registry, StringComparison.Ordinal);
        Assert.Contains(".HaveConversion<global::Rask.Data.PasswordConverter<global::Shop.PartnerPassword>>();", registry, StringComparison.Ordinal);
        Assert.Equal(2, registry.Split("Properties<global::Shop.ApiKey>()").Length);
    }

    [Fact]
    public void A_secret_or_a_password_is_left_off_the_read_face_on_the_row_inside_a_value_object_and_in_a_list()
    {
        var run = Run(new ReadModelGenerator());

        var face = run.GeneratedSource("Shop_PartnerRead");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(" Name { get; init; }", face, StringComparison.Ordinal);
        Assert.DoesNotContain(" Token { get;", face, StringComparison.Ordinal);
        Assert.DoesNotContain(" Password { get;", face, StringComparison.Ordinal);
        Assert.Contains(" SettingsName { get;", face, StringComparison.Ordinal);
        Assert.DoesNotContain(" SettingsKey { get;", face, StringComparison.Ordinal);
        Assert.DoesNotContain(" Wells { get;", face, StringComparison.Ordinal);
    }
}
