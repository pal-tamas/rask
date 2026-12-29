namespace Rask;

/// <summary>
///     Work that computes for seconds, such as reading a large workbook, would hold the page. Marked with this, a static method runs
///     beside it, and the call stays as it was.
/// </summary>
/// <remarks>
///     <para>
///         In the browser it runs in a worker, on the server on another thread. Await it as before. Its arguments and its result are
///         carried over, so they are data: text, numbers, bytes, records and lists of them.
///     </para>
///     <para>
///         The worker has nothing of the app but its arguments and an <c>HttpClient</c>: no database, no user, no page. Hand it what it
///         needs. A cancelled token stops it, and an exception comes back as itself.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Marking a call that waits, on the network or on the database. Waiting holds nothing; only computing does. Work that must go on
///         when the page is closed is a <see href="https://rask.sh/docs/guides/jobs/">job</see>.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed record Totals(int Lines, long Sum);
///
/// public static class Report
/// {
///     [OffThread]
///     public static Task<Totals> Add(string csv)
///     {
///         var numbers = csv.Split('\n').Select(line => long.TryParse(line, out var n) ? n : 0).ToList();
///         return Task.FromResult(new Totals(numbers.Count, numbers.Sum()));
///     }
/// }
///
/// public sealed partial class ReportPage : Component
/// {
///     private Totals? _totals;
///
///     protected override Component? Render() =>
///         [Button.OnClick(async () => { _totals = await Report.Add("1\n2\n3"); })["Add up"], P[$"{_totals?.Sum}"]];
/// }
///     ]]></code>
/// </example>
/// <page address="off-thread" title="Work beside the page" group="Frontend" order="12" description="Reading a large workbook would hold the page while it computes. Mark the static method and it runs beside the page; the call at the page stays the same." steps="none" search="Run heavy C# work off the UI thread, in a web worker" />
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class OffThreadAttribute : Attribute;
