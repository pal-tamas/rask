namespace Rask.Data;

/// <summary>How <c>X.Import</c> loads its rows: <see cref="BatchSize" /> and <see cref="OnInvalid" />.</summary>
public sealed class ImportOptions
{
    internal ImportOptions()
    {
    }

    /// <summary>
    ///     How many rows one transaction saves — 500 unless set; 1 to 10 000. A larger batch is fewer round trips and a
    ///     longer lock; each batch starts from an empty change tracker, so memory stays flat however many rows there are.
    /// </summary>
    public int BatchSize { get; set; } = 500;

    /// <summary>What a refused row does: <see cref="ImportFailure.Stop" /> the import (unless set), or <see cref="ImportFailure.Collect" /> it.</summary>
    public ImportFailure OnInvalid { get; set; } = ImportFailure.Stop;
}
