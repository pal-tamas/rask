using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.Playwright;
using Rask.Wire;

namespace Rask.Testing;

/// <summary>
///     What an app answers a sign-in about who it is, read without a page: the question a cached sign-in is asked before
///     it is handed out again, so one a test signed out (its session gone on the server) is not.
/// </summary>
/// <remarks>
///     <para>
///         Two questions, the first that answers it: Rask.Auth's <c>/api/auth/me</c> (<c>200</c> signed in, <c>204</c>
///         nobody) where the app maps it — a WebAssembly app's host — and otherwise the sign-in page, unfollowed, which
///         sends a signed-in reader on (<c>[Guest]</c> on the page <c>rask new</c> writes) and shows a visitor the form.
///     </para>
///     <para>
///         The answer is compared with the one the same sign-in had when it was new rather than read as yes or no: an app
///         that answers neither question differently (its own sign-in, a sign-in page for everyone) answers the same
///         both times, and its sign-in is kept as it was.
///     </para>
/// </remarks>
internal static class SignInProbe
{
    private static readonly string Me = AuthApi.DefaultPrefix + AuthApi.Me;

    /// <summary>What the app answers <paramref name="storageState" /> about who it is.</summary>
    /// <param name="requests">Playwright's request API, which needs no browser.</param>
    /// <param name="address">The app.</param>
    /// <param name="storageState">The sign-in's cookies and storage, as Playwright's <c>StorageStateAsync()</c> writes them.</param>
    /// <param name="signInPage">The page the app sends a visitor to sign in.</param>
    /// <returns>The question and its status, <c>"/api/auth/me 200"</c>: equal for the same sign-in while it holds.</returns>
    public static async Task<string> Answer(IAPIRequest requests, Uri address, string storageState, string signInPage)
    {
        var (state, proof) = OwnPage(address, storageState);
        var context = await requests.NewContextAsync(new APIRequestNewContextOptions
        {
            BaseURL = address.ToString(),
            StorageState = state,
        }).ConfigureAwait(false);
        try
        {
            var me = await Status(context, Me, proof).ConfigureAwait(false);
            return me is 200 or 204
                ? Said(Me, me)
                : Said(signInPage, await Status(context, signInPage, proof: null).ConfigureAwait(false));
        }
        finally
        {
            await context.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    ///     <paramref name="storageState" /> holding the page cookie a page of <paramref name="address" /> hands the browser,
    ///     and the value a request echoes in the <c>rask-page</c> header: what an inside API (<c>/api/…</c>) asks of a
    ///     caller before it answers rather than 404.
    /// </summary>
    /// <param name="address">The app.</param>
    /// <param name="storageState">Playwright's storage state, as <c>StorageStateAsync()</c> writes it.</param>
    /// <returns>The storage state with the cookie, and the value to echo.</returns>
    internal static (string State, string Proof) OwnPage(Uri address, string storageState)
    {
        var proof = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        var state = JsonNode.Parse(storageState)?.AsObject() ?? [];
        if (state["cookies"] is not JsonArray cookies)
        {
            cookies = [];
            state["cookies"] = cookies;
        }

        var secure = string.Equals(address.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal);
        cookies.Add(new JsonObject
        {
            ["name"] = secure ? "__Host-rask-page" : "rask-page",
            ["value"] = proof,
            ["domain"] = address.Host,
            ["path"] = "/",
            ["expires"] = -1,
            ["httpOnly"] = false,
            ["secure"] = secure,
            ["sameSite"] = "Strict",
        });
        return (state.ToJsonString(), proof);
    }

    private static async Task<int> Status(IAPIRequestContext context, string path, string? proof)
    {
        var options = new APIRequestContextOptions { MaxRedirects = 0 };
        if (proof is not null)
        {
            options.Headers = new Dictionary<string, string>(StringComparer.Ordinal) { ["rask-page"] = proof };
        }

        var answer = await context.GetAsync(path, options).ConfigureAwait(false);
        try
        {
            return answer.Status;
        }
        finally
        {
            await answer.DisposeAsync().ConfigureAwait(false);
        }
    }

    private static string Said(string path, int status) => path + " " + status.ToString(CultureInfo.InvariantCulture);
}
