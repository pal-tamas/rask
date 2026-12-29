namespace Rask.Core.Forms;

public sealed partial class EditContext
{
    /// <summary>
    ///     Validates the whole form, running every rule — synchronous and asynchronous — and reports whether
    ///     it passed. Clears the existing messages first, so the messages afterwards are exactly this run's.
    /// </summary>
    /// <param name="cancellationToken">Cancels the in-flight validators.</param>
    /// <returns><see langword="true" /> when no field produced a message.</returns>
    public async ValueTask<bool> Validate(CancellationToken cancellationToken = default)
    {
        // With no token of its own a submit stops with the work it runs in: the form going away, a timeout.
        cancellationToken = Ambient.Or(cancellationToken);

        // Supersede every in-flight per-field run before we re-validate from scratch.
        CancelFieldRuns();

        // A row removed since the last render, in the same batch as this submit, is asked nothing.
        ForgetRemoved();
        ClearAllMessages();
        SayUnread();

        // Inline per-field delegates first: sync invoked, async awaited. Each one isolates
        // its own exception so one bad delegate doesn't kill the whole submit pipeline.
        foreach (var pair in FieldRules())
        {
            // A rule is not asked about a value the field never read.
            if (IsUnread(pair.Key))
            {
                continue;
            }

            await InvokeFieldDelegateAsync(pair.Key, pair.Value, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
        }

        // Form-level inline delegate runs next so cross-field rules (e.g. "passwords match")
        // can observe the per-field messages just produced above.
        if (_formDelegate is not null)
        {
            await InvokeFormDelegateAsync(_formDelegate, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
        }

        // Registered validators (a store's rules, the model's own Rules()) follow,
        // in registration order — sync first, then async. First-error-wins gates each
        // validator so a field that's already flagged stays tied to the earliest rule.
        foreach (var v in Registered(_validators))
        {
            var pre = SnapshotMessageCounts();
            v.Validate(this);
            TrimGatedMessages(pre);
        }

        await RunAsyncValidatorsAsync(cancellationToken).ConfigureAwait(false);

        ValidationStateChanged?.Invoke(this, EventArgs.Empty);
        return !HasValidationMessages();
    }

    private void CancelFieldRuns()
    {
        using var turn = Writing();
        foreach (var s in _states.Values)
        {
            s.Cts?.Cancel();
        }
    }

    // As they stand now: a repaint made while a check awaits registers the fields it draws, and may draw one more.
    private KeyValuePair<FieldIdentifier, DelegateRegistration>[] FieldRules()
    {
        using var turn = Writing();
        return [.. _fieldDelegates];
    }

    private T[] Registered<T>(List<T> validators)
    {
        using var turn = Writing();
        return [.. validators];
    }

    private async ValueTask RunAsyncValidatorsAsync(CancellationToken cancellationToken)
    {
        foreach (var v in Registered(_asyncValidators))
        {
            var pre = SnapshotMessageCounts();
            try
            {
                await v.Validate(this, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                AddValidationMessage(FormField, CouldNotValidate);
            }

            TrimGatedMessages(pre);
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    /// <summary>
    ///     Validates one field, awaiting any asynchronous rule, and reports whether it passed. While it
    ///     runs, <see cref="IsValidating" /> reports the field as in flight, which is what a pending
    ///     indicator watches.
    /// </summary>
    /// <param name="field">The field to validate.</param>
    /// <param name="cancellationToken">Cancels the in-flight validator.</param>
    /// <returns><see langword="true" /> when the field produced no message.</returns>
    public async ValueTask<bool> ValidateField(FieldIdentifier field,
        CancellationToken cancellationToken = default)
    {
        return CheckedAtOnce(field, cancellationToken, out var run) is { } answer
            ? answer
            : await ValidateFieldPendingAsync(
                field, run.State, run.Rule, run.HasRule, run.RuleIsAsync, run.Committed, run.Cts).ConfigureAwait(false);
    }

    // What a check that awaits goes on with.
    private readonly record struct FieldRun(
        FieldState State, DelegateRegistration Rule, bool HasRule, bool RuleIsAsync, bool Committed, CancellationTokenSource Cts);

    // Everything of a field's check up to its first await, in one turn of the page: whether it passed, or null with what
    // the rest of it needs when something of it awaits.
    private bool? CheckedAtOnce(FieldIdentifier field, CancellationToken cancellationToken, out FieldRun run)
    {
        run = default;
        using var turn = Writing();
        var state = GetOrCreate(field);

        // A value the reader has committed — a change, a blur, the pause of a debounced field — unless a
        // live field said it is still being typed. A store's rules are asked about a committed value only.
        var committed = !IsTypedInto(field) && !SubmitFollows;

        // Latest-wins: cancel any prior in-flight run for this field.
        // Note on the CTS lifecycle (looks racy, isn't): the live transports serialize handler
        // execution end to end — the Server WS dispatcher and the WASM session each hold their
        // lock across the whole awaited handler (which is where validation runs), so two
        // ValidateField calls for the same field never overlap. By the time a later call
        // reaches here, the earlier one has already nulled state.Cts (sync + finally paths), so
        // these Cancel/Dispose calls only ever touch a still-owned CTS — no double-dispose, no
        // ObjectDisposedException. Keep validation off background threads to preserve this.
#pragma warning disable S6966 // cancel synchronously: a superseded run must see it before this call returns
        state.Cts?.Cancel();
#pragma warning restore S6966
        state.Cts?.Dispose();
        state.Cts = null;

        ClearRuleMessages(field);
        if (SayUnread(field))
        {
            ValidationStateChanged?.Invoke(this, EventArgs.Empty);
            return false;
        }

        // Linked to the work this runs in when the caller hands no token: a handler's is its control's
        // lifetime, so a check in flight stops when the field goes away.
        var cts = CancellationTokenSource.CreateLinkedTokenSource(Ambient.Or(cancellationToken));
        state.Cts = cts;

        var hasFieldDelegate = _fieldDelegates.TryGetValue(field, out var fieldReg);
        var fieldDelegateIsAsync = hasFieldDelegate && DelegateValidator.IsAsync(fieldReg.Validate);

        // Fast sync path: nothing async to await. Inline first, then attribute-driven, and
        // first-error-wins short-circuits as soon as any stage flags the field.
        if (!fieldDelegateIsAsync && !AwaitsValidators(field, committed))
        {
            if (hasFieldDelegate)
            {
                InvokeSyncFieldDelegate(field, fieldReg);
            }

            RunSyncFieldValidators(field, state);
            ValidationStateChanged?.Invoke(this, EventArgs.Empty);
            if (ReferenceEquals(state.Cts, cts))
            {
                state.Cts = null;
            }

            cts.Dispose();
            return state.Messages.Length == 0;
        }

        run = new FieldRun(state, fieldReg, hasFieldDelegate, fieldDelegateIsAsync, committed, cts);
        return null;
    }

    // Whether checking this field awaits a registered validator. A value still being typed is not put to the store, nor
    // to the model's own Rules() (which may ask it), and a validator scoped to other fields (an async attribute elsewhere on the model) is not asked, so a keystroke
    // with nothing else to await stays synchronous.
    private bool AwaitsValidators(FieldIdentifier field, bool committed)
    {
#pragma warning disable S3267 // per keystroke: no enumerator/closure allocation
        foreach (var v in _asyncValidators)
#pragma warning restore S3267
        {
            if (Asks(v, field, committed))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Asks(IAsyncFieldValidator validator, FieldIdentifier field, bool committed) => validator switch
    {
        StoreRuleValidator or RulesFieldValidator => committed,
        IFieldScopedValidator scoped => scoped.Covers(field),
        _ => true,
    };

    private async ValueTask<bool> ValidateFieldPendingAsync(
        FieldIdentifier field, FieldState state, DelegateRegistration fieldReg, bool hasFieldDelegate,
        bool fieldDelegateIsAsync, bool committed, CancellationTokenSource cts)
    {
        // Async path. Enter the pending bookkeeping up front so the inline delegate (async
        // or sync) runs ahead of the attribute-driven validators — same order as the sync
        // path above.
        Pending(state);

        try
        {
            if (fieldDelegateIsAsync)
            {
                if (!await RunAsyncFieldDelegateAsync(field, fieldReg, cts).ConfigureAwait(false))
                {
                    return false;
                }
            }
            else if (hasFieldDelegate)
            {
                InvokeSyncFieldDelegate(field, fieldReg);
            }

            RunSyncFieldValidators(field, state);
            if (state.Messages.Length == 0 && !await RunAsyncFieldValidatorsAsync(field, state, committed, cts).ConfigureAwait(false))
            {
                return false;
            }

            return state.Messages.Length == 0;
        }
        finally
        {
            // This run's token source is disposed below, so the field lets go of it now, whether or not an older run is
            // still pending: kept, the next commit cancelled a disposed source and threw.
            Ended(field, state, cts);
            cts.Dispose();
        }
    }

    private void Pending(FieldState state)
    {
        using var turn = Writing();
        if (++state.PendingCount == 1)
        {
            ValidationStateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Ended(FieldIdentifier field, FieldState state, CancellationTokenSource cts)
    {
        using var turn = Writing();
        if (ReferenceEquals(state.Cts, cts))
        {
            state.Cts = null;
        }

        if (--state.PendingCount == 0)
        {
            ArmStickyDismissal(field, state);
            ValidationStateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    // False when the run was superseded or cancelled; a validator that throws is reported as a message instead.
    private async ValueTask<bool> RunAsyncFieldDelegateAsync(
        FieldIdentifier field, DelegateRegistration fieldReg, CancellationTokenSource cts)
    {
        try
        {
            var msgs = await DelegateValidator.InvokeAsync(
                fieldReg.Validate, fieldReg.ValueGetter(), cts.Token).ConfigureAwait(false);
            foreach (var m in msgs)
            {
                AddValidationMessage(field, m);
            }
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception)
        {
            AddValidationMessage(field, CouldNotValidate);
        }

        return !cts.IsCancellationRequested;
    }

    // As RunAsyncFieldDelegateAsync, over the registered async validators, stopping at the first message.
    private async ValueTask<bool> RunAsyncFieldValidatorsAsync(
        FieldIdentifier field, FieldState state, bool committed, CancellationTokenSource cts)
    {
        foreach (var v in Registered(_asyncValidators))
        {
            if (!Asks(v, field, committed))
            {
                continue;
            }

            try
            {
                await v.ValidateField(this, field, cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            catch (Exception)
            {
                AddValidationMessage(field, CouldNotValidate);
            }

            if (cts.IsCancellationRequested)
            {
                return false;
            }

            if (state.Messages.Length > 0)
            {
                break;
            }
        }

        return true;
    }
}
