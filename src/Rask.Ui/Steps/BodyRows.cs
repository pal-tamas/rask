namespace Rask;

/// <summary>What the rows of a query come to: skeleton, a failure, nothing, or the rows. Drawn where the table's columns are known.</summary>
internal sealed partial class BodyRows : Component
{
    /// <summary>Which of the four it is.</summary>
    internal enum Cases
    {
        /// <summary>The first read has not landed.</summary>
        Skeleton,

        /// <summary>The read failed and no row is held.</summary>
        Failure,

        /// <summary>Rows, or none.</summary>
        Present,
    }

    private const int Skeletons = 10;

    /// <summary>Which of the three it is.</summary>
    public Cases? Showing { get; set; }

    /// <summary>The rows, each as the page drew it.</summary>
    public Component?[]? Held { get; set; }

    /// <summary>What stands in a list with no row and no filter.</summary>
    public string? Empty { get; set; }

    /// <summary>The button that reads again after a failure.</summary>
    public Component? Offer { get; set; }

    /// <summary>Whether the address holds a filter.</summary>
    public bool? Filtered { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var columns = Math.Max(1, Context.Get<TableColumns>()?.Count ?? 1);
        return Showing switch
        {
            Cases.Skeleton => Fragment[Enumerable.Range(0, Skeletons).Select(row => Ui.TableRow.Key(row)[
                Enumerable.Range(0, columns).Select(column => Ui.TableCell.Key(column)[Ui.Skeleton.Class("ui-table-skeleton"), Markup.Span.Class("ui-sr-only")[column == 0 ? RaskStrings.Get(RaskString.TableReading, "Loading…") : null]])])],
            Cases.Failure => Note(columns, "alert", RaskStrings.Get(RaskString.TableFailed, "The list could not be read."), Offer),
            _ when Held is not { Length: > 0 } => Note(columns, null, Filtered == true ? RaskStrings.Get(RaskString.TableNoMatch, "Nothing matches the filters.") : Empty ?? RaskStrings.Get(RaskString.TableEmpty, "No results."), null),
            _ => Fragment[Held],
        };
    }

    private static Component Note(int columns, string? role, string words, Component? more) =>
        Ui.TableRow[Ui.TableCell.ColSpan(columns).Role(role).Class("ui-table-note")[words, more]];
}
