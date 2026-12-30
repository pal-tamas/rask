using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Rask.OldTests.Components;

/// <summary>A page's runtime whose reader answers every <c>Ui.Confirm.Ask</c> and <c>Require</c> the same, anything else nothing.</summary>
internal sealed class Answering(bool yes) : IJSRuntime
{
    /// <summary>The services of a page read by one.</summary>
    /// <param name="yes">What the reader answers.</param>
    /// <returns>The services, the test's to dispose.</returns>
    public static ServiceProvider Services(bool yes) =>
        new ServiceCollection().AddSingleton<IJSRuntime>(new Answering(yes)).BuildServiceProvider();

    /// <inheritdoc />
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
        InvokeAsync<TValue>(identifier, CancellationToken.None, args);

    /// <inheritdoc />
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
        ValueTask.FromResult(string.Equals(identifier, "__raskConfirm.ask", StringComparison.Ordinal) ? (TValue)(object)(bool?)yes : default!);
}
