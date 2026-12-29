namespace Rask.Jobs;

/// <summary>
///     A job is work done after the answer: a mail, a report, a slow call. The app's own database keeps it, so a restart loses
///     none, and a failed one is tried again.
/// </summary>
/// <remarks>
///     <para>
///         A record says what to do and one <see cref="IJobHandler{TJob}" /> does it. The build finds both, and there is no service
///         to run beside the app. The job runs as the user who enqueued it.
///     </para>
///     <para><b>When it runs</b></para>
///     <list type="table">
///         <listheader><term>Write</term><description>It runs</description></listheader>
///         <item><term><c>Jobs.Enqueue(job)</c></term><description>as soon as a worker is free</description></item>
///         <item><term><c>.In(24.Hours)</c>, <c>.At(moment)</c></term><description>later</description></item>
///         <item><term><c>.InLane(order.Id)</c></term><description>one at a time with every other job of that lane, in order</description></item>
///         <item><term><c>.UnlessWaiting()</c></term><description>not at all when the same job waits already</description></item>
///         <item><term><c>.Shown("Import of prices")</c></term><description>and tells the person who started it how it goes</description></item>
///         <item><term><c>c.Jobs.Run&lt;Digest&gt;().Daily.At(6, 0)</c></term><description>every day, from <c>app.Configure(c => …)</c></description></item>
///         <item><term><c>await Jobs.Run(job)</c></term><description>now, and hands back the answer of an <see cref="IJob{TResult}" /></description></item>
///     </list>
///     <para><b>When it fails</b></para>
///     <para>
///         An exception puts it back, with a longer wait each time, 25 times unless <c>Rask:Jobs:MaxAttempts</c> says otherwise. Then
///         it stays on the dashboard for you to look at. A <see href="https://rask.sh/docs/guides/refusals/">refusal</see> is an
///         answer and is not tried again.
///     </para>
///     <para>
///         Enqueued inside <c>Db.Transaction</c>, a job is saved with the rest: it runs when the transaction commits, and never if it
///         does not.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Counting on one run. A job runs at least once, and again after a crash in the middle. Let its handler look at what is
///         already done, as the one above does, or let the aggregate refuse the second time.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial class Order : Aggregate<OrderId>
/// {
///     public bool ReceiptSent { get; private set; }
///
///     public void MarkReceiptSent() => ReceiptSent = true;
/// }
///
/// public sealed partial class ReceiptMail : Mail
/// {
///     protected override string Subject => "Your receipt";
///
///     protected override Component Body() => P["Thank you for your order."];
/// }
///
/// public sealed record SendReceipt(OrderId Order) : IJob;
///
/// public sealed class SendReceiptHandler : IJobHandler<SendReceipt>
/// {
///     public async Task Handle(SendReceipt job)
///     {
///         var order = await Order.Find(job.Order);
///         if (order.ReceiptSent)
///         {
///             return;
///         }
///
///         await Mail.To("ada@example.com").Send(new ReceiptMail());
///         await Order.MarkReceiptSent(order);
///     }
/// }
///     ]]></code>
///     <para>From a page, an endpoint or another job:</para>
///     <code><![CDATA[
/// var orderId = OrderId.Create();
/// await Jobs.Enqueue(new SendReceipt(orderId));
/// await Jobs.Enqueue(new SendReceipt(orderId)).In(24.Hours);
///     ]]></code>
/// </example>
/// <page address="jobs" title="Background jobs" group="Backend services" order="1" search="Background jobs in .NET kept in your own database" />
public interface IJob;
