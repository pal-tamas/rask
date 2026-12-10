using Rask.Batteries;
using Rask.Core;

namespace Rask.Mailing.Tests;

/// <summary>A receipt with every optional part a mail can carry: a plain-text alternative and an attachment.</summary>
public sealed partial class ReceiptMail(string name) : Mail
{
    protected override string Subject => $"Receipt for {name}";

    protected override Component Body() => GreetingEmail.Name(name);

    protected override string? PlainText => $"Thanks, {name}.";

    protected override IReadOnlyList<EmailAttachment> Attachments =>
        [new EmailAttachment("receipt.txt", "text/plain", "paid"u8.ToArray())];
}

/// <summary>
///     A mail is a class deriving <see cref="Mail" />, sent with <c>Mail.To(address).Send(mail)</c>: the envelope says who,
///     the mail says what, and its body is rendered as it is queued.
/// </summary>
public sealed class MailBaseTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_mail_goes_to_the_envelope_s_address_with_its_subject_and_rendered_body()
    {
        using var mail = Mail.Fake();

        await Mail.To("ann@x.io").Send(new GreetingMail("Ann"), Ct);

        var sent = mail.Sent().To("ann@x.io").WithSubject("Hi").Only();
        Assert.Contains("Hello, Ann!", sent.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Each_send_renders_its_own_mail()
    {
        using var mail = Mail.Fake();

        await Mail.To("ann@x.io").Send(new GreetingMail("Ann"), Ct);
        await Mail.To("bo@x.io").Send(new GreetingMail("Bo"), Ct);

        Assert.Contains("Hello, Bo!", mail.Sent().To("bo@x.io").Only().Html, StringComparison.Ordinal);
        Assert.DoesNotContain("Ann", mail.Sent().To("bo@x.io").Only().Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_mail_is_timed_as_a_message_is()
    {
        using var mail = Mail.Fake();

        await Mail.To("ann@x.io").Send(new GreetingMail("Ann"), Ct).In(2.Hours);

        mail.Sent().To("ann@x.io").In(2.Hours).Once();
    }

    [Fact]
    public async Task Every_recipient_on_the_envelope_and_every_part_of_the_mail_reach_the_sender()
    {
        await using var harness = new MailHarness();
        await harness.Processor.StartAsync(CancellationToken.None);
        try
        {
            await harness.Queue.Send(
                Mail.To("ada@example.com", "Ada").AndTo("bo@example.com").Cc("cy@example.com").Bcc("di@example.com")
                    .ReplyTo("help@example.com").From("shop@example.com", "Shop"),
                new ReceiptMail("Ada"),
                Ct);
            await harness.WaitUntilAsync(async () => harness.Sender.Sent.Count == 1);

            var sent = Assert.Single(harness.Sender.Sent);
            Assert.Equal(["ada@example.com", "bo@example.com"], sent.To.Select(a => a.Address));
            Assert.Equal("Ada", sent.To[0].Name);
            Assert.Equal("cy@example.com", Assert.Single(sent.Cc).Address);
            Assert.Equal("di@example.com", Assert.Single(sent.Bcc).Address);
            Assert.Equal("help@example.com", sent.ReplyTo?.Address);
            Assert.Equal("shop@example.com", sent.From.Address);
            Assert.Equal("Receipt for Ada", sent.Subject);
            Assert.Contains("Hello, Ada!", sent.HtmlBody, StringComparison.Ordinal);
            Assert.Equal("Thanks, Ada.", sent.TextBody);
            var attachment = Assert.Single(sent.Attachments);
            Assert.Equal(("receipt.txt", "text/plain"), (attachment.FileName, attachment.ContentType));
            Assert.Equal("paid"u8.ToArray(), attachment.Content);
        }
        finally
        {
            await harness.Processor.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task A_mail_with_no_plain_text_or_attachments_sends_html_alone()
    {
        await using var harness = new MailHarness();
        await harness.Processor.StartAsync(CancellationToken.None);
        try
        {
            await harness.Queue.Send(Mail.To("ada@example.com"), new GreetingMail("Ada"), Ct);
            await harness.WaitUntilAsync(async () => harness.Sender.Sent.Count == 1);

            var sent = Assert.Single(harness.Sender.Sent);
            Assert.Null(sent.TextBody);
            Assert.Empty(sent.Attachments);
        }
        finally
        {
            await harness.Processor.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public void A_malformed_address_is_refused_where_the_envelope_is_written()
    {
        Assert.Throws<ArgumentException>(() => Mail.To("not an address"));
        Assert.Throws<ArgumentException>(() => Mail.To("ann@x.io").Cc("also bad"));
    }

    [Fact]
    public void Sending_no_mail_is_refused()
    {
        using var mail = Mail.Fake();

        Assert.Throws<ArgumentNullException>(() => Mail.To("ann@x.io").Send(null!, Ct));
        mail.Sent().None();
    }
}
