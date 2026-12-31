using System.Net.Http.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.JSInterop;
using Rask.Core;
using Rask.Core.Authentication;
using Rask.Core.Browser;
using Rask.Core.Globalization;
using Rask.Core.Routing;
using Rask.Wire;

namespace Rask.Auth.Client;

/// <summary>
/// <see cref="IAuth" /> for a component running in the browser.
/// </summary>
/// <remarks>
/// The three calls are the ones a server-rendered component makes; only what happens behind them
/// differs. There is no principal to mint here and no cookie this code can write, so each flow is a
/// POST to the app's own endpoint, followed by a refresh of <see cref="IUserProvider" /> so every
/// component that reads the current user re-renders.
/// </remarks>
public sealed class BrowserAuth(
    HttpClient http,
    IUserProvider users,
    IWebAuthn webAuthn,
    AuthClientOptions options,
    IJSRuntime js) : IAuth
{
    /// <inheritdoc />
    public Task<AuthResult> Register(
        string email, string password, string? returnUrl = null, string? firstRunToken = null) =>
        PostAsync(
            AuthApi.Register,
            new RegisterRequest(email, password, firstRunToken),
            AuthJsonContext.Default.RegisterRequest,
            returnUrl);

    /// <inheritdoc />
    public Task<AuthResult> SignIn(
        string email, string password, bool remember = false, string? returnUrl = null) =>
        PostAsync(
            AuthApi.Login,
            new LoginRequest(email, password, remember),
            AuthJsonContext.Default.LoginRequest,
            returnUrl);

    /// <inheritdoc />
    public Task SignOut(string? returnUrl = null) => SignOutVia(AuthApi.Logout, returnUrl ?? options.LoginPath);

    /// <inheritdoc />
    public async Task SignOutOtherDevices()
    {
        using var request = Request(AuthApi.LogoutOtherDevices);
        await http.SendAsync(request).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task SignOutEverywhere(string? returnUrl = null) => SignOutVia(AuthApi.LogoutEverywhere, returnUrl ?? options.LoginPath);

    // What the service worker kept offline, it kept for whoever was signed in: emptied whatever the request did — a sign-out
    // that never reached the server (offline, a 500) must not leave the next person at this device the last one's pages.
    private async Task SignOutVia(string path, string? returnUrl)
    {
        try
        {
            // the push subscription is handed back first, while the session it belongs to is still signed in
            await BrowserPush.Release(js, http).ConfigureAwait(false);
            using var request = Request(path);
            await http.SendAsync(request).ConfigureAwait(false);
        }
        finally
        {
            await OfflineCache.Clear(js).ConfigureAwait(false);
        }

        await users.Refresh().ConfigureAwait(false);
        Go.To(LocalUrl.Sanitize(returnUrl));
    }

    /// <inheritdoc />
    public Task<AuthResult> SendPasswordReset(string email) =>
        ExchangeAsync(
            AuthApi.ForgotPassword,
            new ForgotPasswordRequest(email),
            AuthJsonContext.Default.ForgotPasswordRequest);

    /// <inheritdoc />
    public Task<AuthResult> ResetPassword(string userId, string token, string password) =>
        ExchangeAsync(
            AuthApi.ResetPassword,
            new ResetPasswordRequest(userId, token, password),
            AuthJsonContext.Default.ResetPasswordRequest);

    /// <inheritdoc />
    public Task<AuthResult> ConfirmEmail(string userId, string token) =>
        ExchangeAsync(
            AuthApi.ConfirmEmail,
            new ConfirmEmailRequest(userId, token),
            AuthJsonContext.Default.ConfirmEmailRequest);

    /// <inheritdoc />
    public async Task<AuthResult> AddPasskey(string? name = null)
    {
        // Two requests, not one: the challenge has to reach the authenticator before anything can be signed. It comes
        // back sealed, so the server keeps nothing between them.
        if (await AskAsync(AuthApi.PasskeyRegisterOptions, AuthJsonContext.Default.PasskeyCreationChallenge)
                .ConfigureAwait(false) is not { } challenge)
        {
            return AuthResult.Fail(AuthError.NotAllowed);
        }

        AttestationResult? created;
        try
        {
            created = await webAuthn
                .Create(new PublicKeyCredentialCreationOptions
                {
                    Challenge = challenge.Challenge,
                    Rp = new RelyingParty(challenge.RelyingPartyName, challenge.RelyingPartyId),
                    User = new PublicKeyCredentialUser(challenge.UserId, challenge.UserName, challenge.UserDisplayName),
                    PubKeyCredParams = [new PubKeyCredParam(-7), new PubKeyCredParam(-257)],
                    TimeoutMs = challenge.TimeoutMs,
                    Attestation = "none",
                    AuthenticatorSelection = new AuthenticatorSelection
                    {
                        // Discoverable and verified, always: a passkey that cannot be found without an email is not what
                        // "sign in with a passkey" promises, and one that skips the biometric is a single factor.
                        ResidentKey = "required",
                        UserVerification = "required",
                    },
                    ExcludeCredentials = [.. challenge.ExcludeCredentials.Select(id => new CredentialDescriptor(id))],
                })
                .ConfigureAwait(false);
        }
        catch (CredentialAlreadyRegisteredException)
        {
            return AuthResult.Fail(AuthError.PasskeyAlreadyAdded, RaskStrings.Get(RaskString.PasskeyAlreadyAdded, "This device already has a passkey."));
        }

        if (created is null)
        {
            // The visitor dismissed the dialog, or it timed out. Not an error to throw at them.
            return AuthResult.Fail(AuthError.PasskeyRejected, "No passkey was created.");
        }

        return await ExchangeAsync(
                AuthApi.PasskeyRegister,
                new PasskeyRegistrationRequest(
                    challenge.State,
                    name,
                    created.RawId,
                    created.ClientDataJson,
                    created.AttestationObject,
                    created.Transports),
                AuthJsonContext.Default.PasskeyRegistrationRequest)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<AuthResult> SignInWithPasskey(bool remember = false, string? returnUrl = null)
    {
        if (await AskAsync(AuthApi.PasskeyLoginOptions, AuthJsonContext.Default.PasskeyRequestChallenge)
                .ConfigureAwait(false) is not { } challenge)
        {
            return AuthResult.Fail(AuthError.NotAllowed);
        }

        var assertion = await webAuthn
            .Get(new PublicKeyCredentialRequestOptions
            {
                Challenge = challenge.Challenge,
                RpId = challenge.RelyingPartyId,
                TimeoutMs = challenge.TimeoutMs,

                // No allow-list: the authenticator offers what it holds for this site, so the visitor types nothing.
                UserVerification = "required",
            })
            .ConfigureAwait(false);

        if (assertion is null)
        {
            return AuthResult.Fail(AuthError.InvalidCredentials);
        }

        return await PostAsync(
                AuthApi.PasskeyLogin,
                new PasskeyLoginRequest(
                    challenge.State,
                    assertion.RawId,
                    assertion.ClientDataJson,
                    assertion.AuthenticatorData,
                    assertion.Signature,
                    assertion.UserHandle,
                    remember),
                AuthJsonContext.Default.PasskeyLoginRequest,
                returnUrl)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<AuthResult> RemovePasskey(Guid id) =>
        ExchangeAsync(
            AuthApi.PasskeyRemove,
            new RemovePasskeyRequest(id.ToString()),
            AuthJsonContext.Default.RemovePasskeyRequest);

    /// <inheritdoc />
    public Task<AuthResult> ActInTenant(Guid tenant, string? returnUrl = null) =>
        ChooseTenant(tenant.ToString(), returnUrl);

    /// <inheritdoc />
    public Task<AuthResult> ActInTenant(long tenant, string? returnUrl = null) =>
        ChooseTenant(tenant.ToString(System.Globalization.CultureInfo.InvariantCulture), returnUrl);

    /// <inheritdoc />
    public Task<AuthResult> LeaveTenant(string? returnUrl = null) => ChooseTenant(null, returnUrl);

    // The server keeps the choice on the session the cookie names; the user is read again so what shows the tenant
    // re-renders, and the page lands where it was sent.
    private Task<AuthResult> ChooseTenant(string? tenant, string? returnUrl) =>
        PostAsync(AuthApi.Tenant, new ActInTenantRequest(tenant), AuthJsonContext.Default.ActInTenantRequest, returnUrl);

    /// <summary>A POST with no body whose answer is the thing being asked for.</summary>
    /// <remarks>
    /// POST rather than GET because these mint a challenge, and because the required header is what keeps another
    /// origin from driving them. <see langword="null" /> for every refusal: the only reasons are that passkeys are off
    /// or that nobody is signed in, and neither is something a page can act on differently.
    /// </remarks>
    private async Task<TResult?> AskAsync<TResult>(string route, JsonTypeInfo<TResult> resultType)
        where TResult : class
    {
        using var request = Request(route);

        try
        {
            using var response = await http.SendAsync(request).ConfigureAwait(false);

            return response.IsSuccessStatusCode
                ? await response.Content.ReadFromJsonAsync(resultType).ConfigureAwait(false)
                : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private async Task<AuthResult> PostAsync<TBody>(
        string route, TBody body, JsonTypeInfo<TBody> bodyType, string? returnUrl)
    {
        var result = await ExchangeAsync(route, body, bodyType).ConfigureAwait(false);

        if (!result.Succeeded)
        {
            return result;
        }

        await users.Refresh().ConfigureAwait(false);
        Go.To(LocalUrl.Sanitize(returnUrl));
        return AuthResult.Success;
    }

    /// <summary>
    /// One POST and its answer, with no refresh and no navigation.
    /// </summary>
    /// <remarks>
    /// The three recovery calls stop here. None of them changes who is signed in — a reset link is used
    /// while signed out, and refreshing <see cref="IUserProvider" /> for it would re-render every
    /// component that reads the current user to arrive at the same anonymous answer.
    /// </remarks>
    private async Task<AuthResult> ExchangeAsync<TBody>(
        string route, TBody body, JsonTypeInfo<TBody> bodyType)
    {
        using var request = Request(route);
        request.Content = JsonContent.Create(body, bodyType);

        HttpResponseMessage response;

        try
        {
            response = await http.SendAsync(request).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            // Never reached a server. Reported as a refusal rather than thrown, so a page renders a
            // message instead of an unhandled exception on a form submit.
            return AuthResult.Fail(AuthError.InvalidCredentials);
        }

        using (response)
        {
            // An endpoint the server did not map — registration closed, passkeys off — is a door this app does not
            // have, not a wrong password.
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return AuthResult.Fail(AuthError.NotAllowed);
            }

            if (!response.IsSuccessStatusCode)
            {
                return Translate(
                    await ReadFailureAsync(response).ConfigureAwait(false));
            }
        }

        return AuthResult.Success;
    }

    private static async Task<AuthFailure?> ReadFailureAsync(HttpResponseMessage response)
    {
        try
        {
            return await response.Content
                .ReadFromJsonAsync(AuthJsonContext.Default.AuthFailure)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException)
        {
            // A proxy or a misconfiguration can answer with something that is not this app's problem
            // document. Fall through to the generic refusal rather than failing the render.
            return null;
        }
    }

    /// <summary>Turns the endpoint's error name back into the enum the pages switch on.</summary>
    /// <remarks>
    /// The wire carries the name rather than the number so a value added later cannot silently become a
    /// different one. An unrecognised name lands on <see cref="AuthError.InvalidCredentials" />, which is
    /// the safe direction: it reports a refusal rather than a success.
    /// </remarks>
    private static AuthResult Translate(AuthFailure? failure) =>
        failure is not null && Enum.TryParse<AuthError>(failure.Error, out var error)
            ? AuthResult.Fail(error, failure.Message)
            : AuthResult.Fail(AuthError.InvalidCredentials, failure?.Message);

    private HttpRequestMessage Request(string route)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, options.Prefix + route);

        // Cross-site markup cannot set a custom header, so this is what keeps another origin from
        // driving these endpoints with the visitor's cookie.
        request.Headers.Add(AuthApi.RequestHeader, "1");
        return request;
    }
}
