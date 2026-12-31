using Microsoft.JSInterop;
using Rask.Core.Browser;

namespace Rask.Core.Tests.Browser;

/// <summary>A device that already holds the passkey is told apart from every other refusal of the browser's.</summary>
public sealed class WebAuthnTests
{
    private static readonly PublicKeyCredentialCreationOptions Options = new()
    {
        Challenge = "AAAA",
        Rp = new RelyingParty("Shop", "localhost"),
        User = new PublicKeyCredentialUser("AAAA", "ann@example.com", "Ann"),
    };

    [Fact]
    public async Task A_device_that_already_holds_the_credential_is_an_exception_of_its_own()
    {
        var js = new TestJSRuntime();
        js.SetException("__raskWebAuthn.create", new JSException("InvalidStateError: The user attempted to register an authenticator"));

        await Assert.ThrowsAsync<CredentialAlreadyRegisteredException>(async () => await new WebAuthn(js).Create(Options));
    }

    [Fact]
    public async Task Any_other_refusal_stays_the_browsers()
    {
        var js = new TestJSRuntime();
        js.SetException("__raskWebAuthn.create", new JSException("The relying party ID is not a registrable domain suffix"));

        await Assert.ThrowsAsync<JSException>(async () => await new WebAuthn(js).Create(Options));
    }

    [Fact]
    public void The_browser_half_puts_the_errors_name_in_front_of_its_words()
    {
        var dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "Rask.slnx")))
        {
            dir = Path.GetDirectoryName(dir)!;
        }

        var script = File.ReadAllText(Path.Combine(dir, "src", "Rask.Core", "Resources", "browser", "webAuthn.ts"));

        Assert.Contains("throw new Error(`${(e as Error).name}: ${(e as Error).message}`);", script, StringComparison.Ordinal);
    }
}
