using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Rask.UiTests.Components;

/// <summary>A page's runtime whose reader says yes: <c>Ui.Confirm.Ask</c> is answered yes, anything else nothing.</summary>
internal sealed class SayingYes : IJSRuntime
{
    /// <summary>The services of a page read by one.</summary>
    /// <returns>The services, the test's to dispose.</returns>
    public static ServiceProvider Services() =>
        new ServiceCollection().AddSingleton<IJSRuntime>(new SayingYes()).BuildServiceProvider();

    /// <inheritdoc />
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
        InvokeAsync<TValue>(identifier, CancellationToken.None, args);

    /// <inheritdoc />
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
        ValueTask.FromResult(string.Equals(identifier, "__raskConfirm.ask", StringComparison.Ordinal) ? (TValue)(object)(bool?)true : default!);
}
