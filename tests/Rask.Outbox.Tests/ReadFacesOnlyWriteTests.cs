namespace Rask.Outbox.Tests;

/// <summary>
/// Rask.Outbox maps its own table and is given read faces only, so Rask.Data's generic <c>x.Save()</c> — which reaches
/// every aggregate — refuses its row instead of writing it through the app's model.
/// </summary>
public sealed class ReadFacesOnlyWriteTests
{
    [Fact]
    public void The_outbox_assembly_is_marked_read_faces_only()
    {
        var assembly = typeof(OutboxMessage).Assembly;

        var marked = assembly.IsDefined(typeof(ReadFacesOnlyAttribute), inherit: false);

        Assert.True(marked);
    }

    [Fact]
    public async Task Saving_an_outbox_row_is_refused_naming_its_package()
    {
        var message = OutboxMessage.For("Some.Event", "{}", "Some.Handler:Some.Event", Timestamp.Now);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => message.Save(cancellationToken: TestContext.Current.CancellationToken));

        Assert.Contains("OutboxMessage.Save()", refused.Message, StringComparison.Ordinal);
        Assert.Contains("Rask.Outbox", refused.Message, StringComparison.Ordinal);
    }
}
