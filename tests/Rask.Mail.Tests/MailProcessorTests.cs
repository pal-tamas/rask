using Microsoft.EntityFrameworkCore;
using Rask.Data;

namespace Rask.Mailing.Tests;

public sealed partial class MailProcessorTests : global::Rask.Core.RaskMarkup
{
    private static Mail.Message SampleEmail() =>
        Mail.Message.To("ada@example.com", "Ada").Subject("Welcome").Html("<p>hi</p>");

    [Fact]
    public async Task Send_delivers_the_email_and_marks_it_processed()
    {
        await using var harness = new MailHarness();
        await harness.Processor.StartAsync(CancellationToken.None);
        try
        {
            await harness.Queue.Send(SampleEmail(), TestContext.Current.CancellationToken);
            // Wait for the ROW, not for the send. The processor marks the row after the sender returns, so
            // waiting on Sent.Count leaves the ProcessedAt assertion below racing that write — which is
            // exactly how this failed under a full-suite load while passing every time in isolation.
            await harness.WaitUntilAsync(async () => (await harness.SingleMailAsync()).ProcessedAt is not null);

            var sent = Assert.Single(harness.Sender.Sent);
            Assert.Equal("Welcome", sent.Subject);
            Assert.Equal("ada@example.com", Assert.Single(sent.To).Address);
            var row = await harness.SingleMailAsync();
            Assert.NotNull(row.ProcessedAt);
            Assert.Null(row.Error);
            Assert.Equal(1, row.Attempts); // attempts *started* — one claim, no failure (see QueuedMail.Attempts)
        }
        finally
        {
            await harness.Processor.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Sends_either_side_of_the_autumn_hour_are_stored_and_taken_as_the_utc_instants_they_are()
    {
        // In Budapest both are due at 02:30 on the wall: only their instants tell them apart, and the claim at 01:00Z
        // takes the first alone.
        using var zone = AmbientClock.UseZone(TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest"));
        await using var harness = new MailHarness();
        harness.Clock.Advance(new DateTimeOffset(2026, 10, 25, 1, 0, 0, TimeSpan.Zero) - harness.Clock.GetUtcNow());
        var first = new DateTimeOffset(2026, 10, 25, 0, 30, 0, TimeSpan.Zero);
        var second = new DateTimeOffset(2026, 10, 25, 1, 30, 0, TimeSpan.Zero);
        await harness.Queue.Add(SampleEmail().Subject("later"), second, null, TestContext.Current.CancellationToken);
        await harness.Queue.Add(SampleEmail().Subject("earlier"), first, null, TestContext.Current.CancellationToken);

        await using var db = harness.NewContext();
        var processor = (MailProcessor<MailDbContext>)harness.Processor;
        var claimed = await processor.ClaimAsync(db, harness.Clock.GetUtcNow().UtcDateTime, TestContext.Current.CancellationToken);

        var taken = Assert.Single(claimed);
        Assert.Equal("earlier", taken.Subject);
        Assert.Equal(first, taken.RunAt.Utc);
        Assert.Equal(new DateTime(2026, 10, 25, 2, 30, 0), taken.RunAt.WallIn(Clock.Zone));
        Assert.True(taken.ClaimedUntil!.Utc > harness.Clock.GetUtcNow());
        var stored = await db.Database
            .SqlQueryRaw<string>("SELECT \"RunAt\" AS \"Value\" FROM \"QueuedMail\" ORDER BY \"RunAt\"")
            .ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["2026-10-25 00:30:00", "2026-10-25 01:30:00"], stored);
    }

    [Fact]
    public async Task A_queued_email_records_the_user_it_was_sent_for()
    {
        var alice = Guid.NewGuid();
        await using var harness = new MailHarness();

        using (Current.UseUser(alice))
        {
            await harness.Queue.Send(SampleEmail(), TestContext.Current.CancellationToken);
        }

        Assert.Equal(alice, (await harness.SingleMailAsync()).UserId);
    }

    [Fact]
    public async Task Send_defaults_the_sender_from_options_and_renders_a_component_body()
    {
        await using var harness = new MailHarness();
        await harness.Processor.StartAsync(CancellationToken.None);
        try
        {
            await harness.Queue.Send(Mail.Message.To("ada@example.com").Subject("Hi").Body(GreetingEmail.Name("Ada")), TestContext.Current.CancellationToken);
            await harness.WaitUntilAsync(async () => harness.Sender.Sent.Count == 1);

            var sent = Assert.Single(harness.Sender.Sent);
            Assert.Equal("noreply@example.com", sent.From.Address);
            Assert.Equal("Example", sent.From.Name);
            Assert.Contains("Hello, Ada!", sent.HtmlBody);
        }
        finally
        {
            await harness.Processor.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task A_batch_of_emails_is_each_delivered_and_marked()
    {
        await using var harness = new MailHarness();
        await harness.Processor.StartAsync(CancellationToken.None);
        try
        {
            for (var i = 0; i < 5; i++)
            {
                await harness.Queue.Send(Mail.Message.To($"user{i}@example.com").Subject($"#{i}").Html("<p>hi</p>"), TestContext.Current.CancellationToken);
            }

            // Wait for the ROWS, not for the sends: the processor marks a row after its sender returns, so waiting
            // on Sent.Count left the last row's write racing the count below. It lost under a loaded full gate.
            await harness.WaitUntilAsync(async () =>
            {
                await using var db = harness.NewContext();
                return await db.Set<QueuedMail>().CountAsync(m => m.ProcessedAt != null) == 5;
            });

            Assert.Equal(5, harness.Sender.Sent.Count);
        }
        finally
        {
            await harness.Processor.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Scheduled_email_is_not_delivered_before_its_run_time()
    {
        await using var harness = new MailHarness();
        await harness.Processor.StartAsync(CancellationToken.None);
        try
        {
            await harness.Queue.Send(SampleEmail(), TestContext.Current.CancellationToken).In(TimeSpan.FromHours(1));

            // The clock is not advanced, so the message stays in the future — give the poll loop time to prove it.
            await Task.Delay(200, TestContext.Current.CancellationToken);
            Assert.Empty(harness.Sender.Sent);

            harness.Clock.Advance(TimeSpan.FromHours(1));
            await harness.WaitUntilAsync(async () => harness.Sender.Sent.Count == 1);
        }
        finally
        {
            await harness.Processor.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Failing_send_is_retried_with_backoff_then_delivered()
    {
        var sender = new RecordingMailSender { FailFirst = 2 };
        await using var harness = new MailHarness(o => o.BaseRetryDelay = TimeSpan.FromSeconds(1), sender);
        await harness.Processor.StartAsync(CancellationToken.None);
        try
        {
            await harness.Queue.Send(SampleEmail(), TestContext.Current.CancellationToken);
            // Wait for the ROW to be marked processed, not merely for the send to have happened. The
            // processor writes ProcessedAt after handing the mail to the sender, so waiting on
            // `Sent.Count == 1` can return in the window between the two and leave ProcessedAt null —
            // a flake that fails this assertion on a loaded machine while passing in isolation.
            await harness.WaitUntilAsync(
                async () => (await harness.SingleMailAsync()).ProcessedAt is not null,
                advanceClock: true);

            Assert.Equal(3, sender.Attempts); // two failures then success
            var row = await harness.SingleMailAsync();
            Assert.NotNull(row.ProcessedAt);
            Assert.Equal(3, row.Attempts); // three attempts started: two failed, the third delivered
        }
        finally
        {
            await harness.Processor.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Permanently_failing_email_dead_letters_after_max_attempts()
    {
        var sender = new RecordingMailSender { AlwaysFail = true };
        await using var harness = new MailHarness(o =>
        {
            o.MaxAttempts = 3;
            o.BaseRetryDelay = TimeSpan.FromSeconds(1);
        }, sender);
        await harness.Processor.StartAsync(CancellationToken.None);
        try
        {
            await harness.Queue.Send(SampleEmail(), TestContext.Current.CancellationToken);
            // Wait for attempt 3 to *finish*, not just to start: the claim increments Attempts before the
            // send runs, so `Attempts == 3` is already true while the third send is still in flight — and
            // the snapshot of sender.Attempts below would then be taken mid-attempt. An unclaimed row is
            // the signal that nothing is in flight.
            await harness.WaitUntilAsync(
                async () =>
                {
                    var row = await harness.SingleMailAsync();
                    return row.Attempts == 3 && row.ClaimToken is null;
                },
                advanceClock: true);

            // Once at MaxAttempts the message is a dead letter — no longer claimed, never delivered.
            var attemptsAtDeadLetter = sender.Attempts;
            harness.Clock.Advance(TimeSpan.FromHours(2));
            await Task.Delay(200, TestContext.Current.CancellationToken);

            Assert.Equal(attemptsAtDeadLetter, sender.Attempts);
            Assert.Empty(sender.Sent);
            var row = await harness.SingleMailAsync();
            Assert.Null(row.ProcessedAt);
            Assert.Equal(3, row.Attempts);
            Assert.Equal("smtp boom", row.Error);
        }
        finally
        {
            await harness.Processor.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Sent_email_is_purged_after_the_retention_period()
    {
        await using var harness = new MailHarness(o => o.Retention = TimeSpan.FromMinutes(1));
        await harness.Processor.StartAsync(CancellationToken.None);
        try
        {
            await harness.Queue.Send(SampleEmail(), TestContext.Current.CancellationToken);
            await harness.WaitUntilAsync(async () => harness.Sender.Sent.Count == 1);

            // Advance past retention + the 1h purge throttle so the next purge tick removes the sent row.
            harness.Clock.Advance(TimeSpan.FromHours(2));
            await harness.WaitUntilAsync(async () => await harness.CountMailAsync() == 0);
        }
        finally
        {
            await harness.Processor.StopAsync(CancellationToken.None);
        }
    }
}
