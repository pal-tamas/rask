using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
/// RASK175 and RASK176: a password value object is input only — never stored on an aggregate or an entity, never
/// carried outward by an event — and a form or a record that takes one in is what it is for.
/// </summary>
public class PasswordExposureAnalyzerTests
{
    private const string Values = """
        using System;
        using System.Collections.Generic;
        using Rask.Cqrs;
        using Rask.Data;
        using Rask.Values;
        namespace Shop;

        public sealed partial record SignInPassword(string Value) : Password(Value, MinLength: 8);
        public sealed partial record ContactEmail(string Value) : Email(Value);
        public sealed partial record Credentials(ContactEmail Email, SignInPassword Password) : Value;

        """;

    private static Task<IReadOnlyList<Microsoft.CodeAnalysis.Diagnostic>> Run(string source) =>
        ModelStateAnalyzerHarness.RunAsync(new PasswordExposureAnalyzer(), Values + source);

    [Fact]
    public async Task An_aggregate_that_stores_a_password_is_RASK175()
    {
        var diagnostics = await Run("""
            public sealed class User : Aggregate<Guid>
            {
                private User() { }
                public ContactEmail Email { get; private set; } = null!;
                public SignInPassword Password { get; private set; } = null!;
            }
            """);

        var diagnostic = Assert.Single(diagnostics);

        Assert.Equal("RASK175", diagnostic.Id);
        Assert.Equal(Microsoft.CodeAnalysis.DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal("Password", diagnostic.Flagged());
        Assert.Contains("'User.Password' stores the password 'SignInPassword'", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_password_inside_a_value_object_or_a_list_the_entity_holds_is_RASK175()
    {
        var diagnostics = await Run("""
            public sealed class Account : Aggregate<Guid>
            {
                private Account() { }
                public Credentials? Login { get; private set; }
                public List<SignInPassword> Previous { get; private set; } = [];
            }
            """);

        Assert.Equal(["Login", "Previous"], diagnostics.Select(d => d.Flagged()));
        Assert.All(diagnostics, d => Assert.Equal("RASK175", d.Id));
    }

    [Fact]
    public async Task A_password_kept_as_a_secret_is_stored_as_its_ciphertext_and_not_reported()
    {
        var diagnostics = await Run("""
            public sealed class Partner : Aggregate<Guid>
            {
                private Partner() { }
                public Secret<SignInPassword>? ApiKey { get; private set; }
            }
            """);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_computed_property_and_a_plain_class_holding_a_password_are_not_reported()
    {
        var diagnostics = await Run("""
            public sealed class User : Aggregate<Guid>
            {
                private User() { }
                public string PasswordHash { get; private set; } = "";
                public SignInPassword? Typed => null;
            }

            public sealed class SignInForm
            {
                public SignInPassword? Password { get; set; }
            }
            """);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_record_that_takes_a_password_in_is_not_reported()
    {
        var diagnostics = await Run("""
            public sealed record SignIn(ContactEmail Email, SignInPassword Password);
            public sealed record ChangePassword(SignInPassword Old, SignInPassword New);
            """);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task An_event_that_carries_a_password_however_deep_is_RASK176()
    {
        var diagnostics = await Run("""
            public sealed record Login(ContactEmail Email, SignInPassword Password);
            public sealed record PasswordChanged(SignInPassword Password) : IEvent;
            public sealed record LoginsReset(IReadOnlyList<Login> Logins) : IEvent;
            """);

        Assert.Equal(2, diagnostics.Count);
        Assert.All(diagnostics, d => Assert.Equal("RASK176", d.Id));
        Assert.Contains("'PasswordChanged' sends the password 'SignInPassword' outward through 'IEvent'", diagnostics[0].GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_event_interface_of_the_apps_own_is_not_Rask_s_and_is_not_reported()
    {
        var diagnostics = await Run("""
            public interface IEvent;
            public sealed record PasswordNote(SignInPassword Password) : Shop.IEvent;
            """);

        Assert.Empty(diagnostics);
    }
}
