using Rask.Outbox.Tests.@event;

namespace Rask.Outbox.Tests;

/// <summary>The durable handler of <see cref="KeywordEvent" />; the event, not its handler, is what lives under the keyword.</summary>
public static class KeywordEventHandler
{
    private static Task On(KeywordEvent notification, KeywordRecorder recorder)
    {
        recorder.Add(notification);
        return Task.CompletedTask;
    }
}
