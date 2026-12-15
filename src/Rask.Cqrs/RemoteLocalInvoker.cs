namespace Rask.Cqrs;

/// <summary>
///     Runs a received <c>[OffThread]</c> call in the worker and hands back the result as
///     <see cref="object" />.
/// </summary>
/// <param name="provider">The worker's service scope for the call.</param>
/// <param name="message">The decoded arguments.</param>
/// <param name="cancellationToken">Cancels the method; the page cancels it when its caller stops waiting.</param>
/// <returns>The method's result, or null for a method that answers nothing.</returns>
public delegate Task<object?> RemoteLocalInvoker(
    IServiceProvider provider,
    object message,
    CancellationToken cancellationToken);
