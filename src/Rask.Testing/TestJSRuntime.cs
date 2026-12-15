using Microsoft.JSInterop;

namespace Rask.Testing;

/// <summary>
///     An <see cref="IJSRuntime" /> for tests: it records every call and returns whatever you configure,
///     so a component that injects <c>IJSRuntime</c> can be unit-tested without a browser. Register it in
///     the provider you pass to <see cref="Rendered.Render{T}(T, IServiceProvider)" />, drive the component,
///     then assert on the calls it made.
/// </summary>
/// <remarks>
///     Records and replays — nothing more. An unconfigured call returns <c>default</c> for its return type,
///     which matches a real absent value (a missing storage key reads back as <c>null</c>) and a void call.
///     Safe to call from multiple threads; <see cref="Calls" /> keeps invocation order.
/// </remarks>
public sealed class TestJSRuntime : IJSRuntime
{
    private readonly List<JSCall> _calls = [];
    private readonly Dictionary<string, Exception> _exceptions = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();
    private readonly Dictionary<string, object?> _responses = new(StringComparer.Ordinal);

    /// <summary>Every call made so far, in invocation order.</summary>
    public IReadOnlyList<JSCall> Calls
    {
        get
        {
            lock (_gate)
            {
                return _calls.ToArray();
            }
        }
    }

    /// <inheritdoc />
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(identifier);

        Exception? failure;
        object? canned;
        bool hasCanned;
        lock (_gate)
        {
            _calls.Add(new JSCall(identifier, args));
            _exceptions.TryGetValue(identifier, out failure);
            hasCanned = _responses.TryGetValue(identifier, out canned);
        }

        if (failure is not null)
        {
            return ValueTask.FromException<TValue>(failure);
        }

        if (!hasCanned)
        {
            // Unconfigured returns default. Deliberate and documented: most calls in a component are
            // fire-and-forget, and making every one of them require a canned response would be noise.
            return ValueTask.FromResult<TValue>(default!);
        }

        if (canned is TValue typed)
        {
            return ValueTask.FromResult(typed);
        }

        // A configured null is the browser answering "nothing" (an absent key), which any reference or
        // nullable type can hold — `null is TValue` is false, so it needs saying apart from a mismatch.
        if (canned is null && default(TValue) is null)
        {
            return ValueTask.FromResult<TValue>(default!);
        }

        // Configured, but not with a TValue. This used to fall into the same `default!` path as
        // unconfigured, which made the two indistinguishable — SetResponse("getCount", 1) against a
        // component calling InvokeAsync<long> returned 0, and the test read as "the component ignored
        // the value" rather than "the harness dropped it". A boxed int is not a long, and nothing in the
        // signature says so, so say it here.
        return ValueTask.FromException<TValue>(new InvalidOperationException(
            $"The response configured for '{identifier}' is a {Describe(canned)}, but the component asked "
            + $"for {typeof(TValue).Name}. SetResponse stores the value as-is and hands it back only when "
            + "the types match exactly — a boxed int is not a long, and 1 is not 1.0. Configure it as the "
            + $"type the component reads: SetResponse(\"{identifier}\", ({typeof(TValue).Name})…)."));
    }

    /// <inheritdoc />
    public ValueTask<TValue> InvokeAsync<TValue>(
        string identifier, CancellationToken cancellationToken, object?[]? args) =>
        InvokeAsync<TValue>(identifier, args);

    private static string Describe(object? value) =>
        value is null ? "null" : value.GetType().Name;

    /// <summary>Makes every call to <paramref name="identifier" /> return <paramref name="response" />.</summary>
    public void SetResponse(string identifier, object? response)
    {
        ArgumentNullException.ThrowIfNull(identifier);
        lock (_gate)
        {
            _responses[identifier] = response;
        }
    }

    /// <summary>Makes every call to <paramref name="identifier" /> fault with <paramref name="ex" />.</summary>
    public void SetException(string identifier, Exception ex)
    {
        ArgumentNullException.ThrowIfNull(identifier);
        ArgumentNullException.ThrowIfNull(ex);
        lock (_gate)
        {
            _exceptions[identifier] = ex;
        }
    }

    /// <summary>
    ///     The arguments of the one call to <paramref name="identifier" />. Throws if it was not called
    ///     exactly once — when several calls are expected, read <see cref="Calls" /> instead.
    /// </summary>
    public object?[]? ArgsFor(string identifier)
    {
        ArgumentNullException.ThrowIfNull(identifier);

        var matches = Calls.Where(c => string.Equals(c.Identifier, identifier, StringComparison.Ordinal)).ToArray();
        return matches.Length == 1
            ? matches[0].Args
            : throw new InvalidOperationException(
                $"Expected exactly one call to '{identifier}', but there were {matches.Length}. "
                + "Read Calls to assert against several.");
    }

    /// <summary>How many times <paramref name="identifier" /> was called.</summary>
    public int CallCount(string identifier)
    {
        ArgumentNullException.ThrowIfNull(identifier);
        return Calls.Count(c => string.Equals(c.Identifier, identifier, StringComparison.Ordinal));
    }
}
