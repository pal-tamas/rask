namespace Rask.Server.DataMode;

/// <summary>One call the data channel can run: its name, how it runs, and the code that runs it.</summary>
/// <param name="Op">The name a page sends (a frozen call site's content-hashed id).</param>
/// <param name="Kind">Whether it is a read or a write.</param>
/// <param name="Handler">The code that runs it.</param>
internal sealed record DataCallRegistration(string Op, DataCallKind Kind, DataCallHandler Handler);
