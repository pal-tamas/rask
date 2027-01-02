// rAF-coalesced input & scroll dispatch, shared by every client runtime.
//
// Imported by the Server runtime (rask.ts) and the WASM runtime (rask.wasm.ts) so the two clients can
// never drift. Its dependencies used to be three symbols "every host defines in the surrounding
// scope"; they are now imports, which is the difference between a convention and a contract.
//
// The ordering constraint the old splice carried in a comment — "MUST be spliced BEFORE
// rask-events.js, whose keyboard handler calls flushInputsNow()" — is gone. rask-events imports
// flushInputsNow from here, so the bundler orders them, and getting it wrong is a resolution error
// rather than a runtime one.

import { inRoot, send } from "./rask-host.js";
import {
    raskChangeFrameValue,
    raskChangeFrameValues,
    raskHoldUnsent,
    raskNoteDirtyField,
    raskNotePendingFormState,
} from "./rask-morph.js";
import { raskTargetState } from "./rask-dom-payload.js";
import { virtualReport } from "./rask-virtual-report.js";
import { isHandlerEvent } from "./rask-batch.js";
import { busy, busyWhile } from "./rask-busy.js";
import { nextTask } from "./rask-press.js";
import { draws, isUnasked, seam, unasked } from "./rask-owned.js";

/** Any element this module reads a `value` off. */
type ValueElement = HTMLInputElement | HTMLTextAreaElement | HTMLSelectElement;

// Input events fire per keystroke — on fast typing that's 5–10 messages over the
// transport per second per input. Coalesce per-element with rAF: the same element typed into
// multiple times within one frame produces a single outgoing message carrying the latest value
// at flush time. The element itself is the de-duping key — multiple inputs in the same frame
// each get one message. Whatever a host sends next goes AFTER them (sendTypedFirst, below), so the
// host always processes what was typed before the action that depends on it — without this, a
// change event triggered immediately after typing reaches the host BEFORE the coalesced input,
// and any validator the change kicks off reads the stale model value.
const inputPending = new Set<ValueElement>();
let inputRaf = 0;

// TYPING FASTER THAN .NET ANSWERS. Every value sent is a handler and a render, one after the other, and on
// a heavy page that is slower than a key: eight letters typed at once used to be eight renders queued behind
// each other, the field's answer seconds behind the reader, each stale one written into a field already
// left. So while .NET still owes an element the answer to a value, what is typed into it is HELD, and only
// the latest value goes — when the answer arrives, or at once before any event that has to come after it
// (flushInputsNow). Only for a host that says when it has answered (rask-host.ts); the Server's socket
// does not, and every value is sent as before.
const unanswered = new Map<ValueElement, number>();
// What each held field said when it was last typed into. Kept, not read back when it is sent: the answer to
// an older value may have been written into a field already left, and that is not what was typed.
const held = new Map<ValueElement, string>();

function answered(el: ValueElement): void {
    const left = (unanswered.get(el) || 1) - 1;
    if (left > 0) {
        unanswered.set(el, left);
        return;
    }
    unanswered.delete(el);
    const value = held.get(el);
    if (value !== undefined) {
        held.delete(el);
        sendFor(el, function () { dispatchInput(el, value); });
    }
}

// TEXT THE BROWSER WILL NOT HAND OVER. A number, date or time input holding text it cannot read — a lone
// minus, an exponent with no digits, a date half typed — reports its value as "" and says why only in its
// validity. Sent as it is, that is an empty field, and a required one answers "required" to a reader who did
// type something. So the frame that carries the value says what held it back: `bad`, the input's type. The
// page then leaves the model alone and says under the field what it could not read (UnreadValue.cs).
const HOLDS_BACK = /^(number|date|datetime-local|month|week|time)$/;

/**
 * The kind of text a field holds and reports as "", or null for a field whose value is its value: the type of
 * an input the browser calls bad, or what a group of parts left half filled wrote on its one bound field
 * (`data-rask-unread`, rask-hooks/segments.ts).
 */
function unread(el: Element): string | null {
    const input = el as HTMLInputElement;
    const parts = el.getAttribute("data-rask-unread");
    if (parts) return parts;
    return input.validity && input.validity.badInput && HOLDS_BACK.test(input.type) ? input.type : null;
}

function dispatchInput(el: ValueElement, value: string): void {
    if (!el.isConnected) return;
    const id = el.getAttribute("data-rask-on-input");
    if (!id) return;
    const frame: Record<string, unknown> = { id, type: "input", value };
    const bad = value === "" ? unread(el) : null;
    if (bad) frame.bad = bad;
    const answer = send(frame);
    if (answer instanceof Promise) {
        unanswered.set(el, (unanswered.get(el) || 0) + 1);
        const done = () => answered(el);
        answer.then(done, done);
    }
}

function sendInput(el: ValueElement): void {
    if (unanswered.has(el)) held.set(el, el.value);
    else dispatchInput(el, el.value);
}

// A BOUND CONTROL SAYS NOTHING UNTIL THE NEXT ACTION. That is `data-rask-bind-on="action"` beside
// data-rask-on-change, and it is what a plain `.Bind(…)` renders: typing into
// it, choosing in it and leaving it send nothing. The control is remembered here instead, and the next thing a
// host sends for the READER — a click, a submit, a key a handler hears, another control's change, a
// navigation, what a behaviour hook dispatches for a key or a press — is preceded by the change of every
// control remembered, in the order they were last touched (sendTypedFirst). What the runtime does by itself
// is no action and carries nothing (`unasked`, rask-owned.ts). `.Blur()` renders data-rask-bind-on="blur": remembered the same way, and
// sent by the `change` the browser fires on leaving it, whichever comes first. `.Live()` and `.Debounce(…)`
// render data-rask-debounce="<ms>" beside data-rask-on-input: what is typed is sent once typing has paused
// that long, or ahead of whatever follows.
//
// `data-rask-on-pause` beside data-rask-debounce is a HANDLER that hears the pause, where the two above are a
// bound value sent at one: a search field that asks a store. It hears what the field says once typing has
// paused that long, and nothing else sends it — no handler reads a search before it runs, and sent ahead of
// the press on a result it would redraw the list under that press. A data-rask-on-input beside it hears every
// key, as if no pause were counted: a list the page hides rows of while the store is not asked.
const PAUSE = "data-rask-debounce";
const ON_PAUSE = "data-rask-on-pause";
const BIND_ON = "data-rask-bind-on";
// A paused field and its timer — 0 while a character is being composed, when no pause is counted.
const paused = new Map<ValueElement, number>();
// A field whose pause a handler hears, and its timer — 0 while a character is being composed.
const asking = new Map<ValueElement, number>();
// Controls that wait (for an action, or to be left) and have been changed since they last spoke.
const unsent = new Set<ValueElement>();
// What a field bound on blur was sent as, ahead of the `change` the browser has still to fire for it.
const committed = new WeakMap<Element, string>();

// What was typed and is on its way out — a live field's next frame, a pause being counted — keeps the page busy
// (rask-busy.ts), so a test that types and waits sees the answer to what it typed. A pause held for a character
// being composed (0) counts nothing, and a field that waits for an action is not on its way at all.
const typing = busyWhile();

function counting(timers: Map<ValueElement, number>): boolean {
    for (const timer of timers.values()) {
        if (timer) return true;
    }
    return false;
}

function noteTyping(): void {
    typing(inputRaf !== 0 || counting(paused) || counting(asking));
}

/** Whether a control's own `change` is not sent: it waits for the next action. */
export function waitsForAction(el: Element | null): boolean {
    return !!el && el.getAttribute(BIND_ON) === "action";
}

// Remembered last, whatever it was before: a radio pressed again after its neighbour is the group's answer.
// What the server had rendered is noted the first time (rask-morph.ts), so a render that knows nothing newer —
// a push, the reply to another event — does not write it back over what the reader chose.
/** Notes a control that waits as changed: its value goes ahead of the next thing sent. */
export function remember(el: ValueElement): void {
    raskNoteDirtyField(el);
    if (!unsent.delete(el)) raskNotePendingFormState(el);
    unsent.add(el);
    raskHoldUnsent(el, true);
}

/** The frame a control's `change` travels as. Both hosts send this one, and so does a control that waited. */
export function changeFrame(el: Element): Record<string, unknown> {
    const field = el as ValueElement;
    // What a lagging render would have to carry to be stale, recorded before the echo rewrites it.
    raskNoteDirtyField(field);
    raskNotePendingFormState(field);
    const frame: Record<string, unknown> = {
        id: field.getAttribute("data-rask-on-change"), type: "change", value: raskChangeFrameValue(field),
    };
    // Only a <select multiple> has more than one value, and its `.value` is the first of them.
    const values = raskChangeFrameValues(field);
    if (values !== null) frame.values = values;
    const bad = unread(field);
    if (bad) frame.bad = bad;
    return frame;
}

function commit(el: ValueElement): void {
    if (!el.isConnected || !el.hasAttribute("data-rask-on-change")) return;
    // A radio that was pressed and then left for another one has nothing to say: the one now checked does.
    if ((el as HTMLInputElement).type === "radio" && !(el as HTMLInputElement).checked) return;
    committed.set(el, el.value);
    send(changeFrame(el));
}

function commitUnsent(): void {
    if (unsent.size === 0) return;
    const waiting = Array.from(unsent);
    unsent.clear();
    waiting.forEach(function (el) { raskHoldUnsent(el, false); });
    waiting.forEach(commit);
}

// A FIELD LEFT BY A PRESS SPEAKS WITH THE PRESS. The browser takes the focus away as the button goes down and makes
// the click as it comes up, and the field's own answer — a refusal drawn under it — would land between the two: what
// was pressed moves from under the pointer, and the browser makes no click at all. So the field waits while the button
// is held. The click's own message carries the value ahead of it, in one batch — a submit then asks the rules once, not
// once for the field and once more — and a press on nothing sends it as the button comes up.
let pressing = false;
const leftByPress = new Set<Element>();

function heldByPress(el: ValueElement): boolean {
    // Already sent, ahead of something else: its `change` is no news, whoever made the field lose the focus.
    if (!pressing || el.getAttribute(BIND_ON) !== "blur" || !inRoot(el) || committed.get(el) === el.value) return false;
    remember(el);
    leftByPress.add(el);
    return true;
}

function released(): void {
    if (!pressing) return;
    pressing = false;
    if (leftByPress.size === 0) return;
    // A task later, once the click has had its say.
    setTimeout(function () {
        const waits = Array.from(leftByPress).some(function (el) { return unsent.has(el as ValueElement); });
        leftByPress.clear();
        if (waits) flushInputsNow();
    }, 0);
}

document.addEventListener("mousedown", function () { pressing = true; }, true);
// A press that ends in a drag or in the browser's own menu has no mouseup of its own.
["mouseup", "dragend", "contextmenu"].forEach(function (end) { document.addEventListener(end, released, true); });

/** Whether this field's value already went, or waits for the press that left it, as its `change` is now being heard. */
export function changeSent(el: Element): boolean {
    if (leftByPress.has(el)) return true;
    const sent = committed.get(el) === (el as ValueElement).value;
    committed.delete(el);
    return sent;
}

// Every send below passes through the host, which asks for what waits to go first (sendTypedFirst). While
// this module is itself sending, that has been seen to already: nothing is flushed from inside a flush.
let sending = false;

function sendOwn(run: () => void): void {
    if (sending || isUnasked()) {
        run();
        return;
    }
    sending = true;
    try {
        commitUnsent();
        run();
    } finally {
        sending = false;
    }
}

// A field whose `input` only draws its control — a list's search, with nobody of the page's listening
// (`data-rask-draws`, rask-owned.ts) — is no action: it goes alone, and what waits goes on waiting.
function sendFor(el: ValueElement, run: () => void): void {
    if (draws(el, "input")) unasked(run); else sendOwn(run);
}

function pause(el: ValueElement): void {
    clearTimeout(paused.get(el));
    paused.set(el, window.setTimeout(function () {
        paused.delete(el);
        sendOwn(function () { sendInput(el); });
        noteTyping();
    }, Number(el.getAttribute(PAUSE))));
    noteTyping();
}

function ask(el: ValueElement, composing: boolean): void {
    clearTimeout(asking.get(el));
    asking.set(el, composing ? 0 : window.setTimeout(function () {
        asking.delete(el);
        const id = el.getAttribute(ON_PAUSE);
        if (id && el.isConnected) {
            // Kept for whoever rewrites the field later (rask-hooks/list.ts): it tells the page only what the page does not know.
            seam.told!.set(el, el.value);
            sendOwn(function () { send({ id, type: "input", value: el.value }); });
        }
        noteTyping();
    }, Number(el.getAttribute(PAUSE))));
    noteTyping();
}

// A field the runtime itself rewrote (rask-hooks/list.ts): the pause it was counting ends, and its handler hears
// what it says now — or nothing, when what was typed is simply gone.
seam.hear = function (el: Element, now: boolean): void {
    const field = el as ValueElement;
    clearTimeout(asking.get(field));
    asking.delete(field);
    const id = field.getAttribute(ON_PAUSE);
    if (now && id && field.isConnected) {
        seam.told!.set(field, field.value);
        sendOwn(function () { send({ id, type: "input", value: field.value }); });
    }
    noteTyping();
};

function flushInputs(): void {
    inputRaf = 0;
    const typed = Array.from(inputPending);
    inputPending.clear();
    typed.forEach(function (el) { sendFor(el, function () { sendInput(el); }); });
    noteTyping();
}

/** Whether something the reader typed or chose is still to be sent: a value waiting for an action, a pause, a frame. */
export function holdsUnsent(): boolean {
    return unsent.size > 0 || inputPending.size > 0 || held.size > 0 || counting(paused) || counting(asking);
}

export function flushInputsNow(): void {
    if (sending) return;
    if (inputRaf) {
        cancelAnimationFrame(inputRaf);
        inputRaf = 0;
    }
    sendOwn(function () {
        inputPending.forEach(sendInput);
        inputPending.clear();
        paused.forEach(function (timer, el) {
            clearTimeout(timer);
            sendInput(el);
        });
        paused.clear();
        if (held.size > 0) {
            // What follows — a key, a click, the change — must find the page knowing what was typed.
            const waiting = Array.from(held);
            held.clear();
            waiting.forEach(function (entry) { dispatchInput(entry[0], entry[1]); });
        }
    });
    noteTyping();
}

/**
 * What a host calls with everything it is about to send, before it sends it: what the reader typed or chose
 * and has not been sent goes first, so no handler runs against a model that has not heard it.
 *
 * THE ONE RULE: only what the reader did carries it. What the runtime does by itself (`unasked`,
 * rask-owned.ts) — a toast's time running out, a measured box, the reply to an interop call — carries nothing
 * ahead of it, and an event of it says so to the page (`unasked`), which then writes nothing either.
 */
export function sendTypedFirst(payload: unknown): void {
    if (isUnasked()) {
        if (isHandlerEvent(payload)) (payload as { unasked?: boolean }).unasked = true;
        return;
    }
    flushInputsNow();
}

function queueInput(el: ValueElement): void {
    inputPending.add(el);
    if (!inputRaf) inputRaf = requestAnimationFrame(flushInputs);
    noteTyping();
}

document.addEventListener("input", (e) => {
    // `e.target` is EventTarget on the base Event, and only an Element has closest(). The guard is
    // what makes that narrowing true rather than assumed — a composed event from inside a shadow
    // root can retarget to something that is not an Element at all.
    const target = e.target;
    if (!(target instanceof Element)) return;

    // data-rask-on-edit: a field that waits is showing a message about a value the reader has just begun to
    // change. The page hears that once — the attribute goes with it — and takes the message away.
    const edited = target.closest("[data-rask-on-edit]");
    if (edited && inRoot(edited)) {
        // Sent alone: it says a message is stale, and carries no value ahead of it.
        const id = edited.getAttribute("data-rask-on-edit");
        edited.removeAttribute("data-rask-on-edit");
        sending = true;
        try {
            send({ id, type: "edit" });
        } finally {
            sending = false;
        }
    }

    const asks = target.closest<ValueElement>("[" + ON_PAUSE + "]");
    if (asks && inRoot(asks)) ask(asks, (e as InputEvent).isComposing);

    const waiting = target.closest<ValueElement>("[" + BIND_ON + "]");
    if (waiting && inRoot(waiting)) {
        committed.delete(waiting);
        remember(waiting);
        return;
    }

    const t = target.closest<ValueElement>("[data-rask-on-input]");
    if (!t || !inRoot(t)) return;

    // Mark the field user-edited and capture what the server had rendered for it, BEFORE the dispatch
    // below causes an echo that rewrites the `value` attribute. Only the Server runtime reads this
    // (its redeploy reload re-applies edited fields); it costs one WeakMap probe everywhere else.
    raskNoteDirtyField(t);

    // Inputs paired with data-rask-on-change need to dispatch SYNCHRONOUSLY: the change
    // event typically fires in the same task (Playwright fill, browser commit on blur),
    // and a downstream validator triggered by change reads the model state set by the
    // matching input. Coalescing the input would put the change event ahead of it on
    // the .NET dispatcher and the validator would observe stale state. Only standalone
    // input handlers (no change wired) get the rAF coalescing win.
    // Tested first: a field that waits for a pause is not sent at the keystroke, change handler or not. Nor
    // is a pause counted while a character is being composed — `compositionend` starts it.
    if (t.hasAttribute(PAUSE) && t !== asks) {
        if ((e as InputEvent).isComposing) {
            clearTimeout(paused.get(t));
            paused.set(t, 0);
            noteTyping();
        } else {
            pause(t);
        }
        return;
    }

    if (t.hasAttribute("data-rask-on-change")) {
        sendFor(t, function () { sendInput(t); });
        return;
    }

    queueInput(t);
});

document.addEventListener("compositionend", (e) => {
    const t = e.target as ValueElement;
    if (paused.get(t) === 0) pause(t);
    if (asking.get(t) === 0) ask(t, false);
});

// Ahead of the hosts' own `change` listeners. A control that waits for an action is remembered and not sent —
// a checkbox, a select and a date say `change` where a text field says `input`. A field bound on blur is the
// hosts' to send, as any change is. A paused field has no change handler, so leaving it sends what the pause
// was still holding — and the frame that was already on its way is told what it must not write back
// (rask-morph.ts).
document.addEventListener("change", (e) => {
    const t = e.target as ValueElement;
    if (waitsForAction(t)) {
        if (inRoot(t)) remember(t);
        return;
    }
    if (heldByPress(t)) return;
    if (unsent.delete(t) || !paused.has(t)) return;
    raskNotePendingFormState(t);
    flushInputsNow();
}, true);

// A field bound on blur that holds text back fires no `change` as it is left — its value was "" and still
// is, and a date half typed fires no `input` either — so leaving it is what sends it.
document.addEventListener("focusout", (e) => {
    const t = e.target as ValueElement;
    if (!t.getAttribute || t.getAttribute(BIND_ON) !== "blur" || !unread(t)) return;
    if (heldByPress(t)) return;
    unsent.delete(t);
    sendOwn(function () { commit(t); });
});

// THE BROWSER REFUSES A SUBMIT over a field it calls invalid, in its own words and language, and the page hears
// nothing. Where all that is wrong is text a bound field cannot read — held back (unread), or a fraction in a
// number field with no `step` of its own — or a limit the framework wrote from the field's own rule, marked as its own
// (`data-rask-pattern`, `data-rask-step`, `data-rask-min`, `data-rask-max`, `data-rask-minlength`), the page has a sentence
// for it. So the browser's bubble is called off and the submit
// goes, for the page to refuse with that sentence under the field. A form with anything else wrong — a
// `required`, a `pattern` or a `min` the app wrote — stays the browser's to refuse, and only what could not be
// read is sent. So does a form whose handler takes what was posted whatever the rules say,
// or that has no model to have rules (`data-rask-unvalidated`): the browser's refusal is all that stops it.
const refusing = new WeakSet<HTMLFormElement>();

function pageSpeaksFor(el: Element): boolean {
    const v = (el as HTMLInputElement).validity;
    if (!el.hasAttribute(BIND_ON) && !el.hasAttribute(PAUSE)) return false;
    const theirs = (limit: string) => !el.hasAttribute("data-rask-" + limit);
    const stepped = v.stepMismatch && !v.badInput;
    if (v.valueMissing || v.typeMismatch || v.tooLong || v.customError
        || (v.patternMismatch && theirs("pattern")) || (v.tooShort && theirs("minlength"))
        || (v.rangeUnderflow && theirs("min")) || (v.rangeOverflow && theirs("max"))
        || (stepped && el.hasAttribute("step") && theirs("step"))) return false;
    return unread(el) !== null || v.patternMismatch || v.tooShort || v.rangeUnderflow || v.rangeOverflow || stepped;
}

function browserSpeaksFor(el: Element): boolean {
    const field = el as HTMLInputElement;
    return field.willValidate && !field.validity.valid && !pageSpeaksFor(field);
}

document.addEventListener("invalid", (e) => {
    const field = e.target as HTMLInputElement;
    const form = field.form;
    if (!form || !form.hasAttribute("data-rask-on-submit") || form.hasAttribute("data-rask-unvalidated")
        || !inRoot(form) || !pageSpeaksFor(field)) return;
    e.preventDefault();
    // A date half typed has fired no `input`: it is noted here, so that its frame goes ahead of the submit.
    if (field.hasAttribute(BIND_ON)) remember(field);
    else paused.set(field, 0);
    if (refusing.has(form)) return;
    refusing.add(form);
    // Pressed and not sent yet: a test that presses and waits (rask-busy.ts) waits for this submit too.
    const raised = busy();
    const pressed = document.activeElement as HTMLButtonElement | null;
    // A task, not a microtask: the browser tells every invalid field of the form before this runs once. The task a page that
    // waits for the press counts too, so what was pressed is submitted before it is drawn (rask-press.ts).
    nextTask(function () {
        try {
            refusing.delete(form);
            if (Array.from(form.elements).some(browserSpeaksFor)) {
                flushInputsNow();
                return;
            }
            const submitter = pressed && pressed.form === form && pressed.type === "submit" ? pressed : null;
            form.dispatchEvent(new SubmitEvent("submit", { bubbles: true, cancelable: true, submitter }));
        } finally {
            raised();
        }
    });
}, true);

// scroll events don't bubble — listen in capture phase at the document level so we
// observe scroll on any descendant with [data-rask-on-scroll]. Coalesce bursts via
// rAF: one outgoing message per frame per element, even if scroll fires 5–10x.
const scrollPending = new Set<Element>();
let scrollRaf = 0;

function flushScroll(): void {
    scrollRaf = 0;
    scrollPending.forEach((el) => {
        if (!el.isConnected) return;
        const id = el.getAttribute("data-rask-on-scroll");
        if (!id) return;
        // The scroll box travels as e.Target, the way MDN's JavaScript reads it (e.target.scrollTop). A box
        // scrolls under the reader's wheel and under the runtime's own hand alike — a carousel playing, a
        // pager's scroll-to, a tree following its cursor — and the event does not say which: nobody's action.
        // A box that scrolls a measured virtual list says, beside, where its rows stand (rask-virtual-report.ts).
        const target = raskTargetState(el, 1);
        const virtual = target && virtualReport(el);
        if (target && virtual) target.raskVirtual = virtual;
        unasked(function () { send({ id, type: "scroll", target }); });
    });
    scrollPending.clear();
}

document.addEventListener("scroll", (e) => {
    const t = e.target;
    if (!(t instanceof Element)) return;
    if (!t.hasAttribute("data-rask-on-scroll")) return;
    if (!inRoot(t)) return;

    scrollPending.add(t);
    if (!scrollRaf) scrollRaf = requestAnimationFrame(flushScroll);
}, true);
