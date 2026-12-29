using System.Diagnostics;

namespace Rask.Values;

/// <summary>
///     A secret the app keeps on a row, such as a partner's API key: stored encrypted, never shown, and read only where it is sent. The
///     app's own passwords come from the environment.
/// </summary>
/// <remarks>
///     <para>
///         <c>ToString()</c>, the debugger, JSON and a log line say <c>••••</c>; a read face leaves it out. A form over a method that
///         takes one shows an empty password field, and leaving it empty keeps the stored value. The keys that encrypt it are the host's:
///         keep them as long as the data.
///     </para>
///     <para><b>The app's own passwords</b></para>
///     <para>
///         A mail login or a database password is a setting that is in no file of the repository. On your machine it is a user secret; on
///         the server it is given to the deploy:
///     </para>
///     <code lang="bash">
/// rask deploy --env "Rask:Mail:Smtp:Password=…"
/// rask deploy --env-file .env.production
///     </code>
///     <para>
///         Keep <c>.env.production</c> out of git; it never leaves your machine. The names of what was set, never the values, go into
///         <c>.rask/deploy.json</c>, and a deploy that lacks one of them is refused, on CI too: hand the value over in its deploy step.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Thinking the environment a vault. Whoever may use Docker on the server can read it. A value that must be changed is changed at
///         whoever gave it out, then deployed again.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial record CarrierKey(string Value) : Secret;
///
/// public sealed partial class Carrier : Aggregate<CarrierId>
/// {
///     public CarrierKey? Key { get; private set; }
///
///     public void SetKey(CarrierKey key) => Key = key;
///
///     public HttpRequestMessage Ask(string address)
///     {
///         var request = new HttpRequestMessage(HttpMethod.Get, address);
///         request.Headers.Add("X-Api-Key", Key?.Reveal());
///         return request;
///     }
/// }
///     ]]></code>
/// </example>
/// <page address="secrets" title="Secrets" group="Deploy &amp; operate" order="5" steps="none" search="Secrets in a deployed ASP.NET Core app and database" />
[DebuggerDisplay("••••")]
[DebuggerTypeProxy(typeof(SecretView))]
public abstract record Secret
{
    /// <summary>What a secret shows in place of what it holds.</summary>
    internal const string Masked = "••••";

    /// <summary>What it holds: the derived record's own positional <c>Value</c>. Read it through <see cref="Reveal" />.</summary>
    public abstract string Value { get; init; }

    /// <summary>What it holds, for the one place that uses it.</summary>
    /// <returns>The plain value.</returns>
    public string Reveal() => Value;

    /// <summary>The mask, never what it holds — so a log line or an interpolation does not leak it.</summary>
    /// <returns><c>"••••"</c>.</returns>
    public sealed override string ToString() => Masked;

    // What the debugger expands a secret into: the mask, never the text.
    private sealed class SecretView(Secret secret)
    {
        public string Value { get; } = secret is null ? "" : Masked;
    }
}
