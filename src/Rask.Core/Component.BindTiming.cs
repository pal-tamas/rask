using System.Text;
using Rask.Core.Forms;
using Rask.Core.Live;
using Rask.Core.Routing;

namespace Rask.Core;

public abstract partial class Component
{
    // A bound field that is typed into, wired for when it speaks (BindTiming). Unset it waits for the next
    // action — in a form over an operation it is sent as it is left, so the dry run answers then — and `.Blur()`
    // for the field to be left: both render ONE handler on `change`, and
    // `data-rask-bind-on` tells the runtime which of the two sends it. `.Live()` and `.Debounce(…)` render that
    // handler on `input`, held back in the browser for `data-rask-debounce` milliseconds. While a message
    // shows, `data-rask-on-edit` asks to hear the first keystroke, which is all C# hears of the typing: the
    // message is about a value already being corrected.
    private protected static void WriteTypedBind(
        StringBuilder sb, LiveRenderContext ctx, BindTiming timing, ExpressionAccessor.Accessor acc,
        EditContext? bindCtx, Func<Task>? afterBind, bool text, IFieldNumbers? money = null,
        bool secret = false)
    {
        timing = timing.Under(bindCtx, acc);
        if (timing.AtEveryKey && text)
        {
            WriteKeystrokeBind(sb, ctx, acc, bindCtx, afterBind, money, secret);
            return;
        }

        var commit = ctx.RegisterHandler(
            SecretWrite.For(BoundFieldHandlers.TouchAndValidateHandler(acc, bindCtx, acc.Field, true, afterBind, money), secret));
        if (timing.Pause > 0)
        {
            AppendAttr(sb, "data-rask-on-input", commit);
            AppendAttr(sb, "data-rask-debounce", timing.Pause);
        }
        else if (timing.AtEveryKey)
        {
            AppendAttr(sb, "data-rask-on-input", commit);
        }
        else
        {
            AppendAttr(sb, "data-rask-on-change", commit);
            AppendAttr(sb, "data-rask-bind-on", timing.WaitsForAction ? "action" : "blur");

            // The render that answers what the field was sent with says what that was: a field that still holds it
            // takes the value rendered here, focused or not — a submit that empties it empties it (HeardValues).
            // Not while what it was sent could not be read: the model still holds the value before, and the field
            // keeps what was typed for the reader to correct (UnreadValue).
            if (bindCtx?.IsUnread(acc.Field) is not true && ctx.Handle?.HeardValues?.Told(ctx.Root, commit, secret) is { } heard)
            {
                AppendAttr(sb, "data-rask-heard", heard);
            }
        }

        if (BoundFieldHandlers.ClearOnEditHandler(bindCtx, acc.Field) is { } clear)
        {
            AppendAttr(sb, "data-rask-on-edit", ctx.RegisterHandler(clear));
        }
    }

    // Text sent at every key (`.Debounce(TimeSpan.Zero)`): the model is written on `input`, and the field is
    // touched and its rules run on `change`, as it is left. Once touched, each key runs them again.
    private protected static void WriteKeystrokeBind(
        StringBuilder sb, LiveRenderContext ctx, ExpressionAccessor.Accessor acc, EditContext? bindCtx,
        Func<Task>? afterBind, IFieldNumbers? money = null, bool secret = false)
    {
        AppendAttr(sb, "data-rask-on-input",
            ctx.RegisterHandler(SecretWrite.For(BoundFieldHandlers.StringSetHandler(acc, bindCtx, acc.Field, false, afterBind, money), secret)));
        AppendAttr(sb, "data-rask-on-change",
            ctx.RegisterHandler(SecretWrite.For(BoundFieldHandlers.TouchAndValidateHandler(acc, bindCtx, acc.Field, false, null, money), secret)));
    }

    // A bound control that is CHOSEN rather than typed into — a checkbox, a radio, a select, a range: one
    // handler on `change`. Unset it waits for the next action like any bound control, and the runtime keeps
    // the choice until then; `.Live()` sends it as it is made, and so does a member that is the address. A message under one that waits goes when the
    // reader chooses again, as it does under a field at the first keystroke.
    private protected static void WriteChosenBind(
        StringBuilder sb, LiveRenderContext ctx, bool live, Delegate commit, EditContext? bindCtx, ExpressionAccessor.Accessor acc)
    {
        AppendAttr(sb, "data-rask-on-change", ctx.RegisterHandler(commit));
        if (AddressMember.Drawn(acc) || live)
        {
            return;
        }

        AppendAttr(sb, "data-rask-bind-on", "action");
        if (BoundFieldHandlers.ClearOnEditHandler(bindCtx, acc.Field) is { } clear)
        {
            AppendAttr(sb, "data-rask-on-edit", ctx.RegisterHandler(clear));
        }
    }
}
