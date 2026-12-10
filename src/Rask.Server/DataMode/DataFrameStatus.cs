namespace Rask.Server.DataMode;

/// <summary>What one frame on a data channel came to.</summary>
internal enum DataFrameStatus
{
    /// <summary>Taken (or ignored). Keep reading.</summary>
    Handled,

    /// <summary>A cap tripped: the connection ends, and the page reconnects and sends its calls again.</summary>
    Refused,
}
