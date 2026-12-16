namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     The app's user — the aggregate that says IUser — is written through entries of its own that Rask.Auth runs:
///     <c>User.Create(name, password, …)</c>, <c>User.Update(id, [version,] name, password, …)</c>, <c>User.Delete(id)</c>.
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
                    User made = await User.Create("anna@shop.test", "Password1", "Kovács Anna");
                    User named = await User.Create("anna@shop.test", "Password1", "Kovács Anna", phone: "+36 1 234 5678");
                    User changed = await User.Update(id, version, "anna@shop.test", null, "Kovács Anna");
                    User now = await User.Update(id, "anna@shop.test", "", "Kovács Anna", "+36 1 234 5678");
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

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(
            "public static global::System.Threading.Tasks.Task<global::Shop.User> Create(string name, string password, string fullName, string? phone = default, global::System.Threading.CancellationToken cancellationToken = default) =>",
            generated, StringComparison.Ordinal);
        Assert.Contains(
            "global::Rask.Auth.AccountEntries.Create<global::Shop.User, global::System.Guid>(UserOperations.__Rule0, name, password, __aggregate => __aggregate.__DefaultUpdate(fullName, phone), cancellationToken);",
            generated, StringComparison.Ordinal);
        Assert.Contains(
            "Update(global::System.Guid id, global::Rask.Values.RowVersion version, string name, string? password, string fullName, string? phone = default, global::System.Threading.CancellationToken cancellationToken = default) =>",
            generated, StringComparison.Ordinal);
        Assert.Contains(
            "Update(global::System.Guid id, string name, string? password, string fullName, string? phone = default, global::System.Threading.CancellationToken cancellationToken = default) =>",
            generated, StringComparison.Ordinal);
        Assert.Contains(".Update<global::Shop.User, global::System.Guid>(UserOperations.__Rule0, id, version, name, password,", generated, StringComparison.Ordinal);
        Assert.Contains(".Delete<global::Shop.User, global::System.Guid>(UserOperations.__Rule0, id, cancellationToken);", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void No_default_write_makes_or_deletes_an_account_around_rask_auth()
    {
        // The default Create could not see the generated Password, so it made an account with none.
        var run = Run(Shop);

        var generated = run.GeneratedSource("Shop.User.Operations");

        Assert.DoesNotContain("GeneratedOperations.Build<global::Shop.User>", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("GeneratedOperations.Remove<global::Shop.User>", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(" New(", generated, StringComparison.Ordinal);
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
                    public static async Task Run(string id) => await User.Update(id, "kovacs", null);
                }
            }
            """);

        var generated = run.GeneratedSource("Shop.User.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(
            "Create(string name, string password, global::System.Threading.CancellationToken cancellationToken = default) =>",
            generated, StringComparison.Ordinal);
        Assert.Contains(".Create<global::Shop.User, string>(null, name, password, null, cancellationToken);", generated, StringComparison.Ordinal);
        Assert.Contains("Update(string id, string name, string? password, global::System.Threading.CancellationToken cancellationToken = default) =>", generated, StringComparison.Ordinal);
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

        var generated = run.GeneratedSource("Shop.User.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain("AccountEntries.Create<", generated, StringComparison.Ordinal);
        Assert.Contains("AccountEntries.Update<", generated, StringComparison.Ordinal);
        Assert.Contains("AccountEntries.Delete<", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void The_user_gets_its_account_entries_and_no_form_model_of_its_own()
    {
        var run = RunWithValues(Shop);

        var forms = run.HasGeneratedSource("Shop.User.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.False(forms);
        Assert.Contains("AccountEntries.Create<", run.GeneratedSource("Shop.User.Operations"), StringComparison.Ordinal);
    }

    // As an app builds: the entries, the account the user is given, and the generated writes beside them.
    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            source,
            [new OperationGenerator(), new AuthUserGenerator(), new ModelInputGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Cqrs", "Rask.Core", "Rask.Auth",
            "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");

    // The same with the value objects' factories, as an app with value objects builds.
    private static GeneratorRun RunWithValues(string source) =>
        GeneratorHarness.Run(
            source,
            [new OperationGenerator(), new AuthUserGenerator(), new ModelInputGenerator(), new ValueObjectFactoryGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Cqrs", "Rask.Core", "Rask.Auth",
            "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");
}
