namespace Rask;

/// <summary>One page of rows, how many the search finds in all, and the rows of the answers held.</summary>
internal sealed record OfferedPage(PickRow[] Rows, int Total, PickRow[] Held);
