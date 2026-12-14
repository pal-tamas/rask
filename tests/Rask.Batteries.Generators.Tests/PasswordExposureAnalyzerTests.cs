using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
/// RASK176: a password or a secret value object comes in and is stored as its hash or its ciphertext — never carried
/// outward by an event — and a record that takes one in is what it is for.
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
        public sealed partial record PartnerKey(string Value) : Secret;

        """;

    private static Task<IReadOnlyList<Microsoft.CodeAnalysis.Diagnostic>> Run(string source) =>
        ModelStateAnalyzerHarness.RunAsync(new PasswordExposureAnalyzer(), Values + source);

    [Fact]
    public async Task An_aggregate_that_stores_a_password_or_a_secret_is_not_reported()
    {
        var diagnostics = await Run("""
            public sealed class User : Aggregate<Guid>
            {
                private User() { }
                public ContactEmail Email { get; private set; } = null!;
                public SignInPassword Password { get; private set; } = null!;
                public PartnerKey? ApiKey { get; private set; }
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
        Assert.Contains("'PasswordChanged' sends 'SignInPassword' outward through 'IEvent'", diagnostics[0].GetMessage(), StringComparison.Ordinal);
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

    [Fact]
    public async Task An_event_that_carries_a_secret_is_RASK176()
    {
        var diagnostics = await Run("""
            public sealed record Partner(string Name, PartnerKey Key);
            public sealed record PartnerRekeyed(Partner Partner) : IEvent;
            """);

        var diagnostic = Assert.Single(diagnostics);

        Assert.Equal("RASK176", diagnostic.Id);
        Assert.Contains("'PartnerRekeyed' sends 'PartnerKey' outward", diagnostic.GetMessage(), StringComparison.Ordinal);
    }
}
