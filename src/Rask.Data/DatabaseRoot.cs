namespace Rask.Data;

/// <summary>Tells when the container a database was configured from is disposed: nothing can be opened from it any more.</summary>
/// <remarks>A singleton <c>AddRaskData&lt;TContext&gt;()</c> registers, so the container ends it with itself.</remarks>
internal sealed class DatabaseRoot : IDisposable
{
    private readonly Lock _gate = new();
    private List<Action>? _after = [];

    /// <summary>Runs <paramref name="forget" /> once the container is disposed, or now if it is.</summary>
    public void OnGone(Action forget)
    {
        lock (_gate)
        {
            if (_after is not null)
            {
                _after.Add(forget);
                return;
            }
        }

        forget();
    }

    public void Dispose()
    {
        List<Action>? after;
        lock (_gate)
        {
            (after, _after) = (_after, null);
        }

        after?.ForEach(static forget => forget());
    }
}
