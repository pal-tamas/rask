namespace Rask.Core.Browser;

/// <summary>
///     The browser's half of passkeys: it asks for a fingerprint, a face or a security key and hands back what the authenticator
///     signed. The challenge and the check of the answer stay with your server.
/// </summary>
/// <remarks>
///     <para>
///         For the accounts of your own app you do not need this: <c>User.AddPasskey("Laptop")</c> and
///         <c>User.SignInWithPasskey()</c> do both ends. See
///         <see href="https://rask.sh/docs/guides/authentication/#passkeys">Passkeys</see>. Use <c>IWebAuthn</c> when the relying
///         party is somebody else's server, or when you check the ceremony yourself.
///     </para>
///     <para>
///         Inject it through the constructor and call it from a button's handler, since a browser asks for a passkey only after a
///         press. <c>Create</c> registers a new passkey and <c>Get</c> signs in with one, each returning what to send to your backend
///         as base64url strings. A reader who cancels, or a prompt that times out, returns <c>null</c>. It runs
///         <see href="https://rask.sh/docs/guides/browser-apis/">live among the browser demos</see>.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Trusting what the browser returned. The security is the server's check of the signature against a fresh random challenge
///         your server made. Gate the button on <c>IsSupported()</c>, and ask <c>IsPlatformAuthenticatorAvailable()</c> before you
///         say "create a passkey on this device".
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial class PasskeyButton(IWebAuthn webAuthn) : Component
/// {
///     private bool _can;
///     private string _status = "";
///
///     protected override async Task OnFirstRender() =>
///         _can = await webAuthn.IsSupported() && await webAuthn.IsPlatformAuthenticatorAvailable();
///
///     private async Task Create(PublicKeyCredentialCreationOptions options)
///     {
///         // The options carry the challenge your server made. A cancel is null.
///         var attestation = await webAuthn.Create(options);
///         _status = attestation is null ? "Cancelled" : "Send it to your server to check";
///     }
///
///     protected override Component? Render() => _can ? P[_status] : P["Passkeys are not available here."];
/// }
///     ]]></code>
/// </example>
/// <page address="webauthn" description="The browser's half of passkeys in C#: ask for a fingerprint, face or key and get what the authenticator signed back." title="Passkeys in the browser" group="Browser &amp; devices" order="6" steps="none" search="WebAuthn passkeys in C# and .NET (IWebAuthn)" />
public interface IWebAuthn
{
    /// <summary>Whether the browser supports WebAuthn (<c>window.PublicKeyCredential</c> present).</summary>
    ValueTask<bool> IsSupported();

    /// <summary>
    ///     Whether a user-verifying <b>platform</b> authenticator (built-in biometric) is available — use it
    ///     to decide whether to offer "create a passkey on this device".
    /// </summary>
    ValueTask<bool> IsPlatformAuthenticatorAvailable();

    /// <summary>
    ///     Registers a new passkey (<c>navigator.credentials.create</c>) and returns the attestation to send
    ///     to your backend, or <c>null</c> if the user cancelled. Must be called from a user-gesture handler.
    /// </summary>
    /// <exception cref="CredentialAlreadyRegisteredException">The device already holds one of the credentials to exclude.</exception>
    ValueTask<AttestationResult?> Create(PublicKeyCredentialCreationOptions options);

    /// <summary>
    ///     Authenticates with an existing passkey (<c>navigator.credentials.get</c>) and returns the assertion
    ///     to verify on your backend, or <c>null</c> if the user cancelled. Must be called from a user-gesture
    ///     handler.
    /// </summary>
    ValueTask<AssertionResult?> Get(PublicKeyCredentialRequestOptions options);
}
