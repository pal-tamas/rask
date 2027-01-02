namespace Rask.Site.Kit;

/// <summary>A chat that is written down: each send shows the reader's next message, waits, and writes the answer a few words at a time, as a model would.</summary>
internal sealed class ChatScript(params ChatLine[] script)
{
    private readonly List<ChatLine> _messages = [];

    public IReadOnlyList<ChatLine> Messages => _messages;

    /// <summary>What the reader sends next.</summary>
    public ChatLine? Next => _messages.Count < script.Length ? script[_messages.Count] : null;

    public bool IsBusy { get; private set; }

    public void Reset() => _messages.Clear();

    /// <summary>Goes on once for each change there is to draw.</summary>
    public async IAsyncEnumerable<ChatLine> Send(int wait = 1000)
    {
        if (IsBusy || Next is not { } asked)
        {
            yield break;
        }

        IsBusy = true;
        _messages.Add(asked);
        yield return asked;
        await Task.Delay(wait);
        if (Next is { IsUser: false } answer)
        {
            _messages.Add(answer with { Text = "" });
            for (var length = 0; length < answer.Text.Length;)
            {
                length = Math.Min(answer.Text.Length, length + 12);
                _messages[^1] = answer with { Text = answer.Text[..length] };
                IsBusy = length < answer.Text.Length;
                yield return _messages[^1];
                await Task.Delay(50);
            }
        }

        IsBusy = false;
    }
}
