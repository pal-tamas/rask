namespace Rask.Generators.Tests;

/// <summary>
///     An enum whose members say how they are shown — <c>[Display(Name, Order)]</c> — gets its options written out and
///     registered as the assembly loads, so a select of it reads no attribute by reflection.
/// </summary>
public class EnumOptionsGeneratorTests
{
    [Fact]
    public void An_enum_with_Display_names_registers_its_members_by_those_names_in_their_Display_order()
    {
        const string Source = """
            using System.ComponentModel.DataAnnotations;
            namespace Bank;
            public enum AccountOwnerType
            {
                [Display(Name = "Kérelmező", Order = 2)] Kerelmezo,
                [Display(Name = "Képviselő", Order = 1)] Kepviselo,
                JogiKepviselo,
            }
            """;

        var run = GeneratorDriverFixture.Run([("Owner.cs", Source)], new EnumOptionsGenerator());

        var generated = run.GeneratedSource("Bank.AccountOwnerType.EnumOptions.g.cs");
        Assert.Contains("EnumOptions.Register(typeof(global::Bank.AccountOwnerType),", generated, StringComparison.Ordinal);
        var representative = generated.IndexOf("global::Bank.AccountOwnerType.Kepviselo, \"Képviselő\"", StringComparison.Ordinal);
        var applicant = generated.IndexOf("global::Bank.AccountOwnerType.Kerelmezo, \"Kérelmező\"", StringComparison.Ordinal);
        var authorised = generated.IndexOf("global::Bank.AccountOwnerType.JogiKepviselo, \"Jogi kepviselo\"", StringComparison.Ordinal);
        Assert.True(representative >= 0 && representative < applicant && applicant < authorised, generated);
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void An_enum_without_Display_one_named_by_resources_and_one_a_file_cannot_name_get_nothing()
    {
        const string Source = """
            using System.ComponentModel.DataAnnotations;
            namespace Bank;
            public enum Plain { One, Two }
            public static class Texts { public static string Waiting => "Vár"; }
            public enum Translated { [Display(Name = nameof(Texts.Waiting), ResourceType = typeof(Texts))] Waiting, [Display(Name = "Kész")] Done }
            public class Holder
            {
                private enum Hidden { [Display(Name = "Rejtett")] Inside }
            }
            """;

        var run = GeneratorDriverFixture.Run([("Plain.cs", Source)], new EnumOptionsGenerator());

        Assert.False(run.HasGeneratedSource("EnumOptions.g.cs"));
    }
}
