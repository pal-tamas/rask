namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     The app's user — the aggregate that says IUser — is written through entries of its own that Rask.Auth runs:
///     <c>User.Create(request)</c>, <c>User.Update(id, request)</c>, <c>User.Delete(id)</c>.
/// </summary>
public class AccountEntriesGeneratorTests
{
    private const string Shop = """
        using System;
        using System.Threading.Tasks;
        using Microsoft.AspNetCore.Authorization;
        using Rask.Data;

        namespace Shop
        {
            [Authorize(Roles = "admin")]
            public sealed partial class User : Aggregate<Guid>, IUser
            {
                public string FullName { get; private set; } = "";
                public string? Phone { get; private set; }
                public Guid? TenantId { get; private set; }
            }

            public static class Calls
            {
                public static async Task Run(Guid id, Rask.Values.RowVersion version)
                {
                    User made = await User.Create(new() { Name = "anna@shop.test", Password = "Password1", FullName = "Kovács Anna" });
                    User changed = await User.Update(id, new() { FullName = "Kovács Anna", Phone = "+36 1 234 5678" });
                    User now = await User.Update(id, new() { Version = version, Password = "Password2" });
                    User.UpdateRequest read = await User.UpdateRequest.Of(id);
                    await User.Delete(id);
                    await User.Delete(id, default(System.Threading.CancellationToken));
                }
            }
        }
        """;

    [Fact]
    public void The_user_gets_a_create_an_update_and_a_delete_that_rask_auth_runs_and_that_compile()
    {
        var run = Run(Shop);

        var generated = run.GeneratedSource("Shop.User.Operations");
        var forms = run.GeneratedSource("Shop.User.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("return await global::Rask.Auth.AccountEntries.Create<global::Shop.User, global::System.Guid>(UserOperations.__Rule0, () => __AccountCreate(", forms, StringComparison.Ordinal);
        Assert.Contains("return await global::Rask.Auth.AccountEntries.Update<global::Shop.User, global::System.Guid>(UserOperations.__Rule0, id, ", forms, StringComparison.Ordinal);
        Assert.Contains(".Delete<global::Shop.User, global::System.Guid>(UserOperations.__Rule0, id, cancellationToken);", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("string password,", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_password_in_the_users_request_is_never_read_off_the_user_and_never_written_as_JSON()
    {
        var run = Run(Shop);

        var forms = run.GeneratedSource("Shop.User.OperationForms").ReplaceLineEndings("\n");

        Assert.Empty(run.GeneratedCompileErrors());
        const string Unwritten = "[global::System.Text.Json.Serialization.JsonIgnore(Condition = global::System.Text.Json.Serialization.JsonIgnoreCondition.WhenWriting)]\n        ";
        Assert.Contains(Unwritten + "public string Password { get; set", forms, StringComparison.Ordinal);
        Assert.Contains(Unwritten + "public string? Password { get; set", forms, StringComparison.Ordinal);
        Assert.Contains("Name = aggregate.Email", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("Password = aggregate", forms, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("await User.Create(new() { Name = \"a@b.test\", Password = \"Password1\", Roles = [] });")]
    [InlineData("await User.Update(id, new() { TenantId = id });")]
    [InlineData("await User.Update(id, new() { Email = \"a@b.test\" });")]
    [InlineData("await User.Create(\"anna@shop.test\", \"Password1\", \"Kovács Anna\");")]
    [InlineData("await User.Update(id, \"anna@shop.test\", null, \"Kovács Anna\");")]
    public void The_users_request_has_no_roles_no_tenant_and_no_second_name_and_its_entries_no_listed_values(string call)
    {
        var run = Run(Shop.Replace("await User.Delete(id);\n", "await User.Delete(id);\n" + call + "\n", StringComparison.Ordinal));

        Assert.NotEmpty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void No_default_write_makes_or_deletes_an_account_around_rask_auth()
    {
        // The default Create could not see the generated Password, so it made an account with none.
        var run = Run(Shop);

        var generated = run.GeneratedSource("Shop.User.Operations");

        Assert.DoesNotContain("GeneratedOperations.Build<global::Shop.User>", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("GeneratedOperations.Remove<global::Shop.User>", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void What_the_account_signs_in_with_and_its_tenant_are_no_parameters_of_their_own()
    {
        var run = Run("""
            using System;
            using System.Threading.Tasks;
            using Rask.Data;

            namespace Shop
            {
                public readonly record struct Username(string Value);

                public sealed partial class User : Aggregate<string>, IUser
                {
                    [Rask.Auth.SignInName] public Username Username { get; private set; }
                    public Guid? TenantId { get; private set; }
                }

                public static class Calls
                {
                    public static async Task Run(string id) => await User.Update(id, new() { Name = "kovacs" });
                }
            }
            """);

        var generated = run.GeneratedSource("Shop.User.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("return (name, password, null);", generated, StringComparison.Ordinal);
        Assert.Contains("return (name, password);", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("TenantId", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(" Username { get", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_user_that_opens_its_own_create_keeps_it_and_still_gets_the_update_and_the_delete()
    {
        var run = Run("""
            using System;
            using Rask.Data;

            namespace Shop
            {
                public sealed partial class User : Aggregate<Guid>, IUser
                {
                    public string FullName { get; private set; } = "";

                    public static System.Threading.Tasks.Task<User> Create(string fullName) => Create<User>(() => new User { FullName = fullName });
                }
            }
            """);

        var generated = run.GeneratedSource("Shop.User.Operations") + run.GeneratedSource("Shop.User.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain("AccountEntries.Create<", generated, StringComparison.Ordinal);
        Assert.Contains("AccountEntries.Update<", generated, StringComparison.Ordinal);
        Assert.Contains("AccountEntries.Delete<", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void The_request_of_a_user_that_signs_in_with_a_name_is_read_with_that_name_and_labels_it_as_the_member()
    {
        var run = RunWithValues("""
            using System;
            using System.ComponentModel.DataAnnotations;
            using Rask.Data;
            using Rask.Values;

            namespace Shop
            {
                public sealed partial record Username(string Value) : Text(Value, MaxLength: 100);

                public sealed partial class User : Aggregate<string>, IUser
                {
                    [Display(Name = "Felhasználónév")]
                    [Rask.Auth.SignInName]
                    public Username Username { get; private set; } = null!;
                }
            }
            """);

        var forms = run.GeneratedSource("Shop.User.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("Felhasználónév", forms, StringComparison.Ordinal);
        Assert.Contains("Name = aggregate.Username.Value", forms, StringComparison.Ordinal);
    }

    // As an app builds: the entries, the account the user is given, and the generated writes beside them.
    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            source,
            [new OperationGenerator(), new AuthUserGenerator(), new ModelInputGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Core", "Rask.Auth",
            "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");

    // The same with the value objects' factories.
    private static GeneratorRun RunWithValues(string source) =>
        GeneratorHarness.Run(
            source,
            [new OperationGenerator(), new AuthUserGenerator(), new ModelInputGenerator(), new ValueObjectFactoryGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Core", "Rask.Auth",
            "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");
}
