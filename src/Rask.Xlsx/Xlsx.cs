using System.IO.Compression;

namespace Rask.Xlsx;

/// <summary>
///     An Excel workbook from headings and rows, and rows from a workbook. Numbers, amounts and dates arrive as such, with the headings
///     fixed and a filter on every column.
/// </summary>
/// <remarks>
///     <para>The package is <c>Rask.Xlsx</c>: <c>dotnet add package Rask.Xlsx</c>.</para>
///     <list type="table">
///         <listheader><term>A cell</term><description>In Excel</description></listheader>
///         <item><term>a text</term><description>a text, also when it begins with <c>=</c></description></item>
///         <item><term>a <c>decimal</c></term><description>an amount; other numbers are plain numbers</description></item>
///         <item><term>a <c>DateOnly</c>, a <c>DateTime</c></term><description>a date, with the time when it has one</description></item>
///         <item><term><c>Xlsx.Strong(value)</c></term><description>the same in bold</description></item>
///         <item><term><c>Xlsx.Sum</c>, in the total row</term><description>the sum of what the filter shows</description></item>
///         <item><term><c>new Xlsx.Folded(row)</c></term><description>a row folded under the one above</description></item>
///     </list>
///     <para>
///         Several sheets are <c>Xlsx.Write(new Xlsx.Sheet(…), …)</c>. A row that was read is found by its heading, in any case, and a cell
///         converts to the type you name.
///     </para>
///     <para>
///         When a title stands above the table, say which rows hold the headings: <c>Xlsx.Read(file).HeadingsOn(3, 4)</c>. A file that is
///         no workbook throws an <c>InvalidDataException</c>; so does one larger than <c>ReadLimits</c> allows.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Reading a large upload in a page's handler. It computes and does not wait, so the page stands still: read it in an
///         <see href="https://rask.sh/docs/guides/off-thread/">[OffThread]</see> method.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using Rask.Xlsx;
///
/// public sealed record Invoice(string Number, DateOnly Issued, decimal Amount);
///
/// public static class InvoiceSheet
/// {
///     public static byte[] Write(IEnumerable<Invoice> invoices) =>
///         Xlsx.Write(
///             "Invoices",
///             ["Number", "Day", "Amount"],
///             invoices.Select(i => (IReadOnlyList<object?>)[i.Number, i.Issued, i.Amount]),
///             total: [new Xlsx.Strong("Total"), null, new Xlsx.Sum()]);
///
///     public static decimal Total(byte[] file) =>
///         Xlsx.Read(file).Rows.Sum(row => (decimal?)row["Amount"] ?? 0);
/// }
///     ]]></code>
///     <para>On a page, <c>Download.File</c> hands it to the reader:</para>
///     <code><![CDATA[
/// var file = InvoiceSheet.Write([new("2030/1", new DateOnly(2030, 5, 2), 1250.50m)]);
/// Download.File("invoices.xlsx", file, Rask.Xlsx.Xlsx.ContentType);
///     ]]></code>
/// </example>
/// <page address="xlsx" members="Xlsx Sheet.HeadingsOn" title="Excel" group="Backend services" order="8" description="Write an Excel workbook from headings and rows, with real numbers, dates, a filter and a total, and read one back with every cell found by its heading." steps="none" members="Xlsx" search="Read and write Excel files in C#, no dependency" />
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "MA0049:Type name should not match containing namespace", Justification = "The namespace is the package's name and the type its front door (owner, 2026-12-03); a call site imports one and calls the other.")]
public static partial class Xlsx
{
    /// <summary>The media type of an .xlsx file, for a download's <c>Content-Type</c>.</summary>
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    /// <summary>A workbook of one sheet.</summary>
    public static byte[] Write(string sheet, IReadOnlyList<string> headings, IEnumerable<IReadOnlyList<object?>> rows, IReadOnlyList<object?>? total = null) =>
        Write(new Sheet(sheet, headings, rows, total));

    /// <summary>A workbook of the sheets, in the order given.</summary>
    public static byte[] Write(params Sheet[] sheets)
    {
        ArgumentNullException.ThrowIfNull(sheets);
        SheetNames.Check(sheets);

        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            WorkbookParts.Write(zip, sheets);
        }

        return buffer.ToArray();
    }
}
