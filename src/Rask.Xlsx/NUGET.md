<!-- Written by scripts/docs/readme.cs from the guide of this package, the /// comment of its source. Edit that, not this file. -->
# Rask.Xlsx

Writes an Excel workbook (.xlsx) from headings and rows with nothing but System.IO.Compression: bold frozen headings with a sort-and-filter button, fitted columns, amounts with thousands, days and moments (an instant written in the app's Clock.Zone, as the reader's clock shows it), rows folded under the one before them, and a total row that follows the filter. Xlsx.Write(sheet, headings, rows) returns the file's bytes; Xlsx.Read(file) reads a sheet back with a cell by its heading (row["Litres"]), dates from their number format and merged multi-row headings with HeadingsOn(3, 4). No dependency beyond Rask.Wire; runs on the server and in the browser.

An Excel workbook from headings and rows, and rows from a workbook. Numbers, amounts and dates arrive as such, with the headings fixed and a filter on every column.

```csharp
using Rask.Xlsx;

public sealed record Invoice(string Number, DateOnly Issued, decimal Amount);

public static class InvoiceSheet
{
    public static byte[] Write(IEnumerable<Invoice> invoices) =>
        Xlsx.Write(
            "Invoices",
            ["Number", "Day", "Amount"],
            invoices.Select(i => (IReadOnlyList<object?>)[i.Number, i.Issued, i.Amount]),
            total: [new Xlsx.Strong("Total"), null, new Xlsx.Sum()]);

    public static decimal Total(byte[] file) =>
        Xlsx.Read(file).Rows.Sum(row => (decimal?)row["Amount"] ?? 0);
}
```

On a page, `Download.File` hands it to the reader:

```csharp
var file = InvoiceSheet.Write([new("2030/1", new DateOnly(2030, 5, 2), 1250.50m)]);
Download.File("invoices.xlsx", file, Rask.Xlsx.Xlsx.ContentType);
```

The package is `Rask.Xlsx`: `dotnet add package Rask.Xlsx`.

| A cell | In Excel |
|---|---|
| a text | a text, also when it begins with `=` |
| a `decimal` | an amount; other numbers are plain numbers |
| a `DateOnly`, a `DateTime` | a date, with the time when it has one |
| `Xlsx.Strong(value)` | the same in bold |
| `Xlsx.Sum`, in the total row | the sum of what the filter shows |
| `new Xlsx.Folded(row)` | a row folded under the one above |

Several sheets are `Xlsx.Write(new Xlsx.Sheet(…), …)`. A row that was read is found by its heading, in any case, and a cell converts to the type you name.

When a title stands above the table, say which rows hold the headings: `Xlsx.Read(file).HeadingsOn(3, 4)`. A file that is no workbook throws an `InvalidDataException`; so does one larger than `ReadLimits` allows.

## The common mistake

Reading a large upload in a page's handler. It computes and does not wait, so the page stands still: read it in an [[OffThread]](https://rask.sh/docs/off-thread/) method.

## `Xlsx`

| | |
|---|---|
| `Xlsx.Read(byte[] file)` | The first sheet of a workbook, its headings on row 1 and its rows below them. A cell comes back as the writer's own types: a text as a `string`, a number as a `decimal`, `TRUE`/`FALSE` as a `bool`, a number shown as a date as a `Day` (or a `Moment` when it shows a time), an empty cell as `null`, a formula as what Excel last worked it out to. |
| `Xlsx.Read(byte[] file, string sheet)` | The sheet of that name - compared as Excel compares them, without regard to case - with its headings on row 1. A name the workbook has no sheet of throws an `ArgumentException` that lists the ones it has. |
| `Xlsx.Read(byte[] file, ReadLimits limits)` | The first sheet, read within `limits` instead of `Default`. |
| `Xlsx.Read(byte[] file, string sheet, ReadLimits limits)` | The sheet of that name, read within `limits` instead of `Default`. |
| `Xlsx.Write(string sheet, IReadOnlyList<string> headings, IEnumerable<IReadOnlyList<object?>> rows, IReadOnlyList<object?>? total)` | A workbook of one sheet. |
| `Xlsx.Write(Sheet[] sheets)` | A workbook of the sheets, in the order given. |

## `Sheet.HeadingsOn`

| | |
|---|---|
| `.HeadingsOn(int[] rows)` | The sheet read again with its headings on those rows (1-based, as Excel numbers them) and its rows from the one after the last of them: `Xlsx.Read(file).HeadingsOn(3, 4)`. A merged heading cell stands over every column it spans, and a column's heading is its parts from top to bottom joined by a space - each trimmed, an empty one left out, a cell merged down over several of the rows taken once - so a group "Parcels" over "Weight" is `"Parcels Weight"`. |

## Install

```sh
dotnet add package Rask.Xlsx
```

The whole guide: https://rask.sh/docs/xlsx/
