using Microsoft.Playwright;

namespace Rask.Flux.Preparations;

/// <summary>
///     The shown toasts as an app has them, for <c>parity-toast</c> (which runs <c>flux parity toast-shown --prepare
///     toast-stacked</c>): with the runtime's hooks, because a group is laid out from what <c>data-rask-stack</c>
///     measures (rask-toast.ts), as Flux's group is from what its script measures. Flux's side is raised and measured by
///     <c>parity-toast</c> itself and never prepared here.
/// </summary>
[ParityPreparation("toast-stacked")]
public sealed class ToastStacked : IParityPreparation
{
    /// <inheritdoc />
    public string Flux(string slug) => "toast";

    /// <inheritdoc />
    public IReadOnlyList<string> Runtime => ["rask-dom.ts", "rask-hooks.ts"];

    /// <inheritdoc />
    public Task Prepare(IPage page, string scheme, string side) => side == "rask" ? Settle(page) : Task.CompletedTask;

    /// <summary>Every stack measured, and each glide the measurement started run to its end.</summary>
    public static async Task Settle(IPage page)
    {
        await page.WaitForFunctionAsync("""
            () => [...document.querySelectorAll('[data-rask-stack]')]
              .every(stack => [...stack.children].every(child => child.style.getPropertyValue('--rask-stack-front') !== ''))
            """);
        await page.Run("() => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(done)))");
        await page.Run("() => document.getAnimations().filter(a => a instanceof CSSTransition).forEach(a => a.finish())");
    }
}
