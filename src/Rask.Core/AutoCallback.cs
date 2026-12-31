using Rask.Core.Live;

namespace Rask.Core;

/// <summary>
///     Framework-internal wrappers that make a parent-supplied plain delegate prop re-render the
///     parent after a child invokes it — even when the child wraps the delegate in its own lambda
///     or fires it off the DOM-event path. Emitted by <c>ComponentFactoryGenerator</c> around every
///     qualifying event-callback prop (a <see cref="System.Action" />/<see cref="System.Func{Task}" />
///     -shaped delegate on a non-<see cref="Element" /> component), so plain delegates "just work"
///     with no ceremony — the implicit replacement for the old <c>Action</c> struct.
/// </summary>
/// <remarks>
///     <para>
///         Each <c>Wrap</c> returns a delegate of the <em>same type</em> as the input, so it drops
///         straight into the child's prop. The returned delegate runs the original and then calls
///         <see cref="Component.StateHasChanged()" /> on the component that <em>owns</em> the original
///         (its <c>Target</c>), after awaiting any returned <see cref="System.Threading.Tasks.Task" />.
///     </para>
///     <para>
///         The original is its owner's code, so it runs under its owner's lifetime
///         (<see cref="CallbackOwnerScope" />): the calls it makes that take no token are cancelled when
///         the owner leaves the page, and not when the component that invoked it does.
///     </para>
///     <para>
///         The receiver is captured once at wrap time by the same rule the DOM handler-owner resolution
///         uses (<see cref="DelegateOwner" />): the component the delegate's target is or captures, else —
///         for a lambda closing over <em>only</em> locals, which holds no component at all — the component
///         whose Render is running as the chain step is set, which is the one that wrote it. With neither
///         (a static method, or a delegate set outside any render), <c>Wrap</c> returns the original
///         delegate unchanged: no extra allocation, and no re-render fires.
///     </para>
///     <para>
///         HTML element handlers (<c>Button.OnClick</c>, …) are <em>not</em> wrapped: those are
///         forwarded straight to the DOM, where the existing handler-owner resolution already
///         re-renders the parent for free. The generator restricts wrapping to non-<see cref="Element" />
///         components for exactly this reason (and to keep the render hot path allocation-free).
///     </para>
/// </remarks>
public static class AutoCallback
{
    /// <summary>Wrap a no-arg sync callback so it re-renders its owner after running.</summary>
    public static Action? Wrap(Action? d)
    {
        if (d is null)
        {
            return null;
        }

        d = Authorization.HandlerGuard.Guard(d);
        if (DelegateOwner.ResolveWhileRendering(d) is not { } r)
        {
            return HandlerRecord.Untold(d);
        }

        return () =>
        {
            Forms.PendingBinds.Precede(r);
            using (CallbackOwnerScope.Enter(r, d))
            {
                d();
            }

            r.StateHasChanged();
        };
    }

    /// <summary>Wrap a one-arg sync callback so it re-renders its owner after running.</summary>
    public static Action<T>? Wrap<T>(Action<T>? d)
    {
        if (d is null)
        {
            return null;
        }

        d = Authorization.HandlerGuard<T>.Guard(d);
        if (DelegateOwner.ResolveWhileRendering(d) is not { } r)
        {
            return HandlerRecord.Untold(d);
        }

        return arg =>
        {
            Forms.PendingBinds.Precede(r);
            using (CallbackOwnerScope.Enter(r, d))
            {
                d(arg);
            }

            r.StateHasChanged();
        };
    }

    /// <summary>Wrap a no-arg async callback so it awaits, then re-renders its owner.</summary>
    public static Func<Task>? Wrap(Func<Task>? d)
    {
        if (d is null)
        {
            return null;
        }

        d = Authorization.HandlerGuard.Guard(d);
        if (DelegateOwner.ResolveWhileRendering(d) is not { } r)
        {
            return HandlerRecord.Untold(d);
        }

        return async () =>
        {
            r.MarkDirtyForAsyncHandler();
            Forms.PendingBinds.Precede(r);
            using (CallbackOwnerScope.Enter(r, d))
            {
                await d().ConfigureAwait(false);
            }

            r.StateHasChanged();
        };
    }

    /// <summary>Wrap a one-arg async callback so it awaits, then re-renders its owner.</summary>
    public static Func<T, Task>? Wrap<T>(Func<T, Task>? d)
    {
        if (d is null)
        {
            return null;
        }

        d = Authorization.HandlerGuard<T>.Guard(d);
        if (DelegateOwner.ResolveWhileRendering(d) is not { } r)
        {
            return HandlerRecord.Untold(d);
        }

        return async arg =>
        {
            r.MarkDirtyForAsyncHandler();
            Forms.PendingBinds.Precede(r);
            using (CallbackOwnerScope.Enter(r, d))
            {
                await d(arg).ConfigureAwait(false);
            }

            r.StateHasChanged();
        };
    }

    /// <summary>Wrap a no-arg <see cref="ValueTask" /> callback so it awaits, then re-renders its owner.</summary>
    public static Func<ValueTask>? Wrap(Func<ValueTask>? d)
    {
        if (d is null)
        {
            return null;
        }

        d = Authorization.HandlerGuard.Guard(d);
        if (DelegateOwner.ResolveWhileRendering(d) is not { } r)
        {
            return HandlerRecord.Untold(d);
        }

        return async () =>
        {
            r.MarkDirtyForAsyncHandler();
            Forms.PendingBinds.Precede(r);
            using (CallbackOwnerScope.Enter(r, d))
            {
                await d().ConfigureAwait(false);
            }

            r.StateHasChanged();
        };
    }

    /// <summary>Wrap a one-arg <see cref="ValueTask" /> callback so it awaits, then re-renders its owner.</summary>
    public static Func<T, ValueTask>? Wrap<T>(Func<T, ValueTask>? d)
    {
        if (d is null)
        {
            return null;
        }

        d = Authorization.HandlerGuard<T>.Guard(d);
        if (DelegateOwner.ResolveWhileRendering(d) is not { } r)
        {
            return HandlerRecord.Untold(d);
        }

        return async arg =>
        {
            r.MarkDirtyForAsyncHandler();
            Forms.PendingBinds.Precede(r);
            using (CallbackOwnerScope.Enter(r, d))
            {
                await d(arg).ConfigureAwait(false);
            }

            r.StateHasChanged();
        };
    }

    /// <summary>Wrap a two-arg callback so it re-renders its owner after running.</summary>
    /// <remarks>
    ///     Typed rather than left to the <see cref="Delegate" /> fallback, and that is not tidiness. The
    ///     fallback returns an <see cref="Action{T}" /> over <see cref="object" />, which no arity-typed
    ///     carrier's shape test matches — so a two-argument handler wrapped through it would be stored,
    ///     never recognised at dispatch, and silently never fire. A missing arity has to be a COMPILE
    ///     error, which it is once the fallback is not a candidate.
    /// </remarks>
    public static Action<T1, T2>? Wrap<T1, T2>(Action<T1, T2>? d)
    {
        if (d is null)
        {
            return null;
        }

        d = Authorization.HandlerGuard<T1, T2>.Guard(d);
        if (DelegateOwner.ResolveWhileRendering(d) is not { } r)
        {
            return HandlerRecord.Untold(d);
        }

        return (arg1, arg2) =>
        {
            Forms.PendingBinds.Precede(r);
            using (CallbackOwnerScope.Enter(r, d))
            {
                d(arg1, arg2);
            }

            r.StateHasChanged();
        };
    }

    /// <inheritdoc cref="Wrap{T1, T2}(Action{T1, T2}?)" />
    public static Func<T1, T2, Task>? Wrap<T1, T2>(Func<T1, T2, Task>? d)
    {
        if (d is null)
        {
            return null;
        }

        d = Authorization.HandlerGuard<T1, T2>.Guard(d);
        if (DelegateOwner.ResolveWhileRendering(d) is not { } r)
        {
            return HandlerRecord.Untold(d);
        }

        return async (arg1, arg2) =>
        {
            r.MarkDirtyForAsyncHandler();
            Forms.PendingBinds.Precede(r);
            using (CallbackOwnerScope.Enter(r, d))
            {
                await d(arg1, arg2).ConfigureAwait(false);
            }

            r.StateHasChanged();
        };
    }

    /// <inheritdoc cref="Wrap{T1, T2}(Action{T1, T2}?)" />
    public static Func<T1, T2, ValueTask>? Wrap<T1, T2>(Func<T1, T2, ValueTask>? d)
    {
        if (d is null)
        {
            return null;
        }

        d = Authorization.HandlerGuard<T1, T2>.Guard(d);
        if (DelegateOwner.ResolveWhileRendering(d) is not { } r)
        {
            return HandlerRecord.Untold(d);
        }

        return async (arg1, arg2) =>
        {
            r.MarkDirtyForAsyncHandler();
            Forms.PendingBinds.Precede(r);
            using (CallbackOwnerScope.Enter(r, d))
            {
                await d(arg1, arg2).ConfigureAwait(false);
            }

            r.StateHasChanged();
        };
    }

    /// <summary>
    ///     Wrap a one-argument callback whose delegate type is only known at run time, so it re-renders its
    ///     owner after running — awaiting first when it is asynchronous.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         For the properties that <em>fold</em> a typed callback into a bare <see cref="Delegate" />.
    ///         <c>Form.OnSubmit</c> is the case: its generic factory takes
    ///         <c>Action&lt;TModel&gt;</c> and <c>Func&lt;TModel, Task&gt;</c>, wraps whichever it was
    ///         given, and stores the result untyped — and <c>Form</c> calls it back with
    ///         <c>DynamicInvoke(model)</c>. A builder chain reaches the same property through a setter that
    ///         has only the property's own type to work with, so without this the wrap silently did not
    ///         happen and the component that owns the handler was never repainted.
    ///     </para>
    ///     <para>
    ///         Sync stays sync: an <see cref="Action{T}" /> wrapper for a void-returning delegate, a
    ///         <see cref="Func{T, TResult}" /> returning <see cref="Task" /> for a task-returning one, so a
    ///         synchronous submit does not acquire an asynchronous hop it did not have. Both are shaped to
    ///         take one argument, which is what the folded call site invokes them with.
    ///     </para>
    ///     <para>
    ///         This is the one <c>Wrap</c> that costs a <c>DynamicInvoke</c> per call, because the typed
    ///         overloads above have a delegate type to invoke directly and this one does not. It is
    ///         confined to folded properties, which are submit-shaped — one invocation per user action, not
    ///         a render hot path — and the call it replaces was already a <c>DynamicInvoke</c>.
    ///     </para>
    /// </remarks>
    public static Delegate? Wrap(Delegate? d)
    {
        if (d is null)
        {
            return null;
        }

        // A folded handler is called with DynamicInvoke below, so its [Authorize] is asked here rather than adapted.
        var rule = Authorization.HandlerRules.Entering(d);
        var name = rule is null ? string.Empty : Authorization.HandlerRules.Name(d);
        if (DelegateOwner.ResolveWhileRendering(d) is not { } r)
        {
            return rule is null ? HandlerRecord.Untold(d) : Guarded(HandlerRecord.Untold(d), rule, name);
        }

        if (typeof(Task).IsAssignableFrom(d.Method.ReturnType))
        {
            return new Func<object?, Task>(async arg =>
            {
                if (rule is not null)
                {
                    await Authorization.HandlerAccess.Demand(rule, name);
                }

                r.MarkDirtyForAsyncHandler();
                Forms.PendingBinds.Precede(r);
                using (CallbackOwnerScope.Enter(r, d))
                {
                    if (d.DynamicInvoke(arg) is Task t)
                    {
                        await t.ConfigureAwait(false);
                    }
                }

                r.StateHasChanged();
            });
        }

        return new Action<object?>(arg =>
        {
            if (rule is not null)
            {
                Authorization.HandlerAccess.DemandNow(rule, name);
            }

            Forms.PendingBinds.Precede(r);
            using (CallbackOwnerScope.Enter(r, d))
            {
                d.DynamicInvoke(arg);
            }

            r.StateHasChanged();
        });
    }

    // A guarded folded handler with no component to re-render: a static method.
    private static Delegate Guarded(Delegate d, Microsoft.AspNetCore.Authorization.IAuthorizeData[] rule, string name)
    {
        if (typeof(Task).IsAssignableFrom(d.Method.ReturnType))
        {
            return new Func<object?, Task>(async arg =>
            {
                await Authorization.HandlerAccess.Demand(rule, name);
                if (d.DynamicInvoke(arg) is Task t)
                {
                    await t.ConfigureAwait(false);
                }
            });
        }

        return new Action<object?>(arg =>
        {
            Authorization.HandlerAccess.DemandNow(rule, name);
            d.DynamicInvoke(arg);
        });
    }
}
