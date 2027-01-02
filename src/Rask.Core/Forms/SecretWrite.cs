namespace Rask.Core.Forms;

/// <summary>What a password field writes with: the handler tells of itself that what it takes is a secret, so its text is kept nowhere on the way (<see cref="HeardValues" />).</summary>
internal sealed class SecretWrite(Func<string, Task> inner) : IHandlerAdapter
{
    public Delegate Inner => inner;

    /// <summary><paramref name="write" />, marked when its field holds a secret.</summary>
    internal static Func<string, Task> For(Func<string, Task> write, bool secret) => secret ? new SecretWrite(write).Run : write;

    private Task Run(string typed) => inner(typed);
}
