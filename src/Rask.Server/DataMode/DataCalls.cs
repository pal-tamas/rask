using System.Collections.Frozen;
using System.Security.Cryptography;
using System.Text;

namespace Rask.Server.DataMode;

/// <summary>One call the data channel can run: its name, how it runs, and the code that runs it.</summary>
/// <param name="Op">The name a page sends (a frozen call site's content-hashed id).</param>
/// <param name="Kind">Whether it is a read or a write.</param>
/// <param name="Handler">The code that runs it.</param>
internal sealed record DataCallRegistration(string Op, DataCallKind Kind, DataCallHandler Handler);

/// <summary>
///     Every call this host's data channel answers, and the contract a page has to have been built against to send
///     them.
/// </summary>
/// <remarks>
///     <para>
///         The seam the frozen call sites register into: each is one <see cref="DataCallRegistration" /> in the
///         container (<see cref="DataCallSites.Register" /> for the generated code, <see cref="DataChannelServices.AddDataCall" />
///         inside Rask), read once, when the channel is first used. An app never names a call.
///     </para>
///     <para>
///         The contract is a hash over every op and its kind. A page built against the same app sends the same
///         one in its hello; another number is a page from before (or after) a deploy, which is told to
///         <c>rebuild</c> rather than sending calls this host may answer differently.
///     </para>
/// </remarks>
internal sealed class DataCalls
{
    private readonly FrozenDictionary<string, DataCallRegistration> _calls;

    public DataCalls(IEnumerable<DataCallRegistration> registrations)
    {
        var calls = new Dictionary<string, DataCallRegistration>(StringComparer.Ordinal);
        foreach (var registration in registrations)
        {
            if (!calls.TryAdd(registration.Op, registration))
            {
                throw new InvalidOperationException($"The data call '{registration.Op}' is registered twice.");
            }
        }

        _calls = calls.ToFrozenDictionary(StringComparer.Ordinal);
        Contract = ContractOf(_calls.Values);
    }

    /// <summary>The hash a page built against this app sends in its hello.</summary>
    public string Contract { get; }

    /// <summary>The call named <paramref name="op" />, or null.</summary>
    public DataCallRegistration? Find(string op) => _calls.GetValueOrDefault(op);

    private static string ContractOf(IEnumerable<DataCallRegistration> calls)
    {
        var text = new StringBuilder();
        foreach (var call in calls.OrderBy(static c => c.Op, StringComparer.Ordinal))
        {
            text.Append(call.Op).Append('\t').Append(call.Kind == DataCallKind.Write ? 'w' : 'r').Append('\n');
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString()));
        return Convert.ToHexStringLower(hash.AsSpan(0, 8));
    }
}
