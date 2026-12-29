using Microsoft.CodeAnalysis;

namespace Rask.Generators.Tests;

// src/Rask.Mail/NUGET.md — the README nuget.org shows for Rask.Mail, and docs/mail.md, which teaches the same component.
// Both still taught the factory call (`Div()[…]`, `WelcomeEmail(Name: …)`) long after the chain replaced it, and nothing
// compiled either (#1082). The component and the body are mirrored here character-for-character, over the real Mail base.
public sealed class MailSnippetTests
{
    [Fact]
    public void The_welcome_email_component_and_its_body_compile() => AssertCompiles("""
        using Rask.Core;
        using Rask.Mailing;

        namespace TestAssembly;

        public sealed partial class WelcomeEmail : Component
        {
            public string Name { get; set; } = "";

            protected override Component? Render() =>
                Div[H1[$"Welcome, {Name}!"], P["Thanks for signing up."]];
        }

        public sealed partial class WelcomeMail(string name) : Mail
        {
            protected override string Subject => "Welcome";

            protected override Component Body() => WelcomeEmail.Name(name);
        }
        """);

    [Fact]
    public void Only_a_component_a_test_or_a_mail_is_a_markup_host()
    {
        var errors = Errors("""
            namespace TestAssembly;

            public sealed partial class Letters : Rask.Core.RaskMarkup;
            """);

        var error = Assert.Single(errors);
        Assert.Equal("CS0534", error.Id);
        Assert.Contains("IsWrittenInAComponentATestOrAMail", error.GetMessage(), StringComparison.Ordinal);
    }

    private static Diagnostic[] Errors(string source) =>
        [.. BuilderGeneratorHarness.Compile(source).GetDiagnostics().Where(static d => d.Severity == DiagnosticSeverity.Error)];

    private static void AssertCompiles(string source)
    {
        var errors = Errors(source);

        Assert.True(
            errors.Length == 0,
            "The snippet did not compile:\n" + string.Join(
                "\n", errors.Select(d => $"  {d.Id} {d.Location.GetLineSpan().StartLinePosition}: {d.GetMessage()}")));
    }
}
