// What a form field does in the browser, between the reader's key and the page's handler.
//
//   * data-rask-copy="<id>" on a button: a click copies that element's value (or its text) to the clipboard —
//     here, in the click's own call stack, because a clipboard write needs the gesture and a handler that ran
//     a round trip later no longer has it. The button then carries data-copied for 2 s (Flux UI's copyable
//     input, measured), which is what swaps its icon for a tick. With no id it copies the button's own `value`.
//     data-rask-copied="Copied" is what the button is called for as long, and what a screen reader is told.
//   * data-rask-focus="<id>" focuses that element after a click. With no id, on what stands beside a field in one box — a
//     currency, a search icon — it focuses that box's field, and a press on a control in it stays that control's.
//     data-rask-clear="<id>" empties it first and
//     tells the page with a real `input` event. Clearing has to happen HERE for a bound field: the field takes
//     focus, and a render does not overwrite the value of the field the reader is in.
//   * data-rask-mask="(999) 999-9999" re-shapes what is typed — 9 a digit, a a letter, * either, anything else
//     itself — and data-rask-mask-money=".,2" groups a number (decimal mark, thousands mark, decimals). Both
//     run before the page's own input handler, so the page receives the shaped value, and both put the caret
//     back where the reader was typing.
//   * data-rask-view="<id>" on a button: a click shows that password field as text and the next hides it
//     again, with data-viewable-open on the button meanwhile — Flux UI's viewable input. Nothing is sent.
//   * data-rask-clear-keys="Escape" on a field empties it when that key is pressed in it.
//   * Enter toggles a checkbox that is a role="switch"; Shift+Arrow and PageUp/PageDown move a range input by
//     its data-rask-big-step. (A closed data-rask-listbox-button's keys are rask-keys.ts's.)
//
// Delegated to the document throughout. The shaping functions are exported for the script fixture.

import {disown, listen, named, near, own, page} from "./rask-owned.js";

// The field of the box `el` stands in, unless the press was on a control of `el`'s own.
function fieldBeside(el: Element, pressed: EventTarget | null): HTMLElement | null {
    const own = near(pressed, "button, a[href], input, select, textarea, label");
    return own && el.contains(own) ? null : el.parentElement!.querySelector<HTMLElement>("input:not([type=hidden]), textarea");
}

/** How long a button says it copied. Flux UI's input shows its tick for this long. */
export const COPIED_MS = 2000;

const RULES: Record<string, RegExp> = {"9": /[0-9]/, "a": /[a-zA-Z]/, "*": /[a-zA-Z0-9]/};

/**
 * Shapes `text` to `pattern`, dropping what does not fit. A literal is written only once a character
 * follows it, so "(999) 999" shows "(716" after three digits and "(716) 1" after four. `caret` is where the
 * caret sits in `text`; the result says where it belongs in the shaped value.
 */
export function maskPattern(text: string, pattern: string, caret: number = text.length): {value: string; caret: number} {
    let out = "";
    let pending = "";
    let at = -1;
    let i = 0;
    for (let p = 0; p < pattern.length; p++) {
        const rule = RULES[pattern[p]];
        if (!rule) {
            pending += pattern[p];
            if (text[i] === pattern[p]) {
                i++; // the reader typed the literal themselves
            }
            continue;
        }
        while (i < text.length && !rule.test(text[i])) {
            i++;
        }
        if (i >= text.length) {
            break;
        }
        if (at < 0 && i >= caret) {
            at = out.length;
        }
        out += pending + text[i++];
        pending = "";
    }
    return {value: out, caret: at < 0 ? out.length : at};
}

/**
 * An amount as it stands once the reader has left it. `marks` ends with `=` for as many decimals as there may be, 10 000,50, and
 * with `-` for no zero at the end; without either it stays as typed. Never while it is typed: a zero may be on its way to 0,05.
 */
export function settleMoney(text: string, marks: string): string {
    const rule = marks[marks.length - 1];
    const precision = parseInt(marks.slice(2), 10) || 0;
    if ((rule !== "=" && rule !== "-") || !/[0-9]/.test(text)) {
        return text;
    }
    const at = text.indexOf(marks[0]);
    const whole = at < 0 ? text : text.slice(0, at);
    let fraction = at < 0 ? "" : text.slice(at + 1);
    if (rule === "-") {
        fraction = fraction.replace(/0+$/, "");
    } else {
        while (fraction.length < precision) fraction += "0";
    }
    return fraction ? whole + marks[0] + fraction : whole;
}

/**
 * Groups `text` as an amount: digits, one decimal mark, `precision` decimals, a leading minus. `marks` is
 * the decimal mark, the thousands mark and the number of decimals in one string — ".,2" when empty. Where a dot groups no
 * thousands, the one dot of a text without the mark is the mark: a number pad has a dot, and 12.5 is not 125.
 */
export function maskMoney(text: string, marks: string, caret: number = text.length): {value: string; caret: number} {
    const decimal = marks[0] || ".";
    const thousands = marks.length > 1 ? marks[1] : ",";
    const precision = marks.length > 2 ? parseInt(marks.slice(2), 10) || 0 : 2;

    if (decimal !== "." && thousands !== "." && text.indexOf(decimal) < 0 && text.split(".").length === 2) {
        text = text.replace(".", decimal);
    }
    let whole = "";
    let fraction = "";
    let dotted = false;
    let kept = 0;      // the characters before the caret that survive: digits, the mark, the minus
    const negative = text.trim()[0] === "-";
    for (let i = 0; i < text.length; i++) {
        const c = text[i];
        let keep = false;
        if (c >= "0" && c <= "9") {
            if (!dotted) {
                whole += c;
                keep = true;
            } else if (fraction.length < precision) {
                fraction += c;
                keep = true;
            }
        } else if (c === decimal && !dotted) {
            // What stands after it goes where there are no decimals: 12,5 is no 125.
            dotted = true;
            keep = precision > 0;
        } else if (c === "-" && negative && whole === "" && !dotted) {
            keep = true;
        }
        if (keep && i < caret) {
            kept++;
        }
    }
    // Leading zeros stay, as Flux's (Alpine's) $money keeps them: "007" is shown as it was typed.

    let value = negative ? "-" : "";
    for (let i = 0; i < whole.length; i++) {
        if (i > 0 && (whole.length - i) % 3 === 0) {
            value += thousands;
        }
        value += whole[i];
    }
    if (dotted && precision > 0) {
        value += decimal + fraction;
    }

    // The caret goes after as many surviving characters as were before it; the marks this added do not count.
    let at = 0;
    for (; at < value.length && kept > 0; at++) {
        if (value[at] !== thousands) {
            kept--;
        }
    }
    return {value, caret: caret >= text.length ? value.length : at};
}

type Field = HTMLInputElement | HTMLTextAreaElement;

function isField(el: Element | null): el is Field {
    return el instanceof HTMLInputElement || el instanceof HTMLTextAreaElement;
}

// The fields whose text was re-shaped since they last said `change`. The browser counts such a text as the script's, not the
// reader's, and raises no `change` when the field is left: it is raised here, once, where the browser's own would come.
const reshaped = new WeakSet<Element>();

function changed(field: EventTarget | null): void {
    if (field instanceof Element && reshaped.delete(field)) {
        fire(field, "change");
    }
}

function shape(field: Field, deleting: boolean): void {
    const pattern = field.getAttribute("data-rask-mask");
    const money = field.getAttribute("data-rask-mask-money");
    // A character deleted from a pattern is left deleted: re-shaping would pull the next one into its place
    // under the caret, which is how Flux's (Alpine's) mask behaves too. An amount is always regrouped.
    if (pattern === null && money === null || (deleting && pattern !== null)) {
        return;
    }
    let caret = field.value.length;
    try {
        caret = field.selectionStart ?? caret;
    } catch (e) {
        // a type with no selection (number, email)
    }
    const next = pattern !== null ? maskPattern(field.value, pattern, caret) : maskMoney(field.value, money!, caret);
    if (next.value === field.value) {
        return;
    }
    field.value = next.value;
    reshaped.add(field);
    try {
        field.setSelectionRange(next.caret, next.caret);
    } catch (e) {
        // as above
    }
}

function fire(el: Element, type: string): void {
    el.dispatchEvent(new Event(type, {bubbles: true}));
}

const copied = new WeakMap<Element, number>();

// Says `words` to a screen reader, in the live region the runtime has on the page (rask-route-focus.ts), which is asked for and
// not imported: a second copy of that module here would put a second region beside it. Emptied first, as there.
function tell(words: string): void {
    const region = document.querySelector(".rask-route-announcer");
    if (region) {
        region.textContent = "";
        window.setTimeout(function () { region.textContent = words; }, 50);
    }
}

function copy(button: HTMLElement): void {
    const isOwn = button instanceof HTMLButtonElement && button.getAttribute("data-rask-copy") === "";
    const source = isOwn ? button : named(button, "data-rask-copy");
    const clipboard = typeof navigator !== "undefined" ? navigator.clipboard : null;
    if (!source || !clipboard || typeof clipboard.writeText !== "function") {
        return;
    }
    const text = isOwn || isField(source) || source instanceof HTMLSelectElement ? (source as HTMLButtonElement).value : (source.textContent || "");
    clipboard.writeText(text).then(function () {
        own(button, "data-copied");
        button.setAttribute("data-copied", "");
        const words = button.getAttribute("data-rask-copied");
        const called = button.hasAttribute("data-copied-from") ? button.getAttribute("data-copied-from") : button.getAttribute("aria-label");
        if (words) {
            own(button, "aria-label");
            own(button, "data-copied-from");
            button.setAttribute("data-copied-from", called || "");
            button.setAttribute("aria-label", words);
            tell(words);
        }
        window.clearTimeout(copied.get(button));
        copied.set(button, window.setTimeout(function () {
            button.removeAttribute("data-copied");
            disown(button, "data-copied");
            if (words) {
                button.setAttribute("aria-label", called || "");
                button.removeAttribute("data-copied-from");
                disown(button, "aria-label");
                disown(button, "data-copied-from");
            }
        }, COPIED_MS));
    }, function () {
        // refused (no permission, not a secure context): the button simply does not say it copied
    });
}

// A password shown as text and hidden again. Both marks are held against the render while the field shows:
// the page goes on drawing type="password" and a button that says nothing.
function view(button: HTMLElement, field: HTMLInputElement, show: boolean): void {
    if (show) {
        own(field, "type");
        own(button, "data-viewable-open");
        field.type = "text";
        button.setAttribute("data-viewable-open", "");
    } else {
        field.type = "password";
        button.removeAttribute("data-viewable-open");
        disown(field, "type");
        disown(button, "data-viewable-open");
    }
}

if (page) {
    listen("change", function (e) {
        if (e.target instanceof Element) {
            reshaped.delete(e.target);
        }
        // Ahead of what sends it, so that the page and the browser hold one text.
        const marks = isField(e.target as Element) ? (e.target as Field).getAttribute("data-rask-mask-money") : null;
        if (marks !== null) {
            (e.target as Field).value = settleMoney((e.target as Field).value, marks);
        }
    }, true);
    listen("focusout", function (e) { changed(e.target); }, true);
    listen("keydown", function (e) {
        if (e.key === "Enter" && !e.isComposing) {
            changed(e.target); // ahead of the submit
        }
    }, true);

    listen("click", function (e) {
        const copier = near(e.target, "[data-rask-copy]");
        if (copier) {
            copy(copier);
        }
        const clearer = near(e.target, "[data-rask-clear]");
        const cleared = clearer ? named(clearer, "data-rask-clear") : null;
        if (isField(cleared) && cleared.value !== "") {
            cleared.value = "";
            fire(cleared, "input");
            fire(cleared, "change");
        }
        const viewer = near(e.target, "[data-rask-view]");
        const viewed = viewer ? named(viewer, "data-rask-view") : null;
        if (viewer && viewed instanceof HTMLInputElement) {
            view(viewer, viewed, viewed.type === "password");
        }
        const focuser = near(e.target, "[data-rask-focus]");
        const target = cleared || (!focuser ? null : focuser.getAttribute("data-rask-focus") ? named(focuser, "data-rask-focus") : fieldBeside(focuser, e.target));
        if (target) {
            target.focus();
        }
    });

    // data-rask-clear-keys="Escape" on a field: that key empties it, here, at the key. The page hears the key
    // itself and no `input`; emptied from its handler a round trip later, the field lost what was typed since.
    listen("keydown", function (e) {
        const field = e.target as Element;
        const keys = isField(field) ? field.getAttribute("data-rask-clear-keys") : null;
        // Not while a character is being composed: there Escape gives up the composition, not the text.
        if (keys !== null && !e.isComposing && keys.split(" ").indexOf(e.key) >= 0 && (field as Field).value !== "") {
            (field as Field).value = "";
        }
    });

    // Capture phase on the document: ahead of the listener that sends the value to the page (rask-input,
    // on the bubble), so what is sent is what is shown.
    listen("input", function (e) {
        if (isField(e.target as Element) && !(e as InputEvent).isComposing) {
            const kind = (e as InputEvent).inputType || "";
            shape(e.target as Field, kind.indexOf("delete") === 0);
        }
    }, true);

    listen("keydown", function (e) {
        const t = e.target;
        if (!(t instanceof HTMLInputElement) || e.ctrlKey || e.altKey || e.metaKey) {
            return;
        }
        // A switch is pressed with Enter as well as Space (Flux UI's is); a plain checkbox is left alone,
        // where Enter still submits the form around it.
        if (e.key === "Enter" && t.type === "checkbox" && t.getAttribute("role") === "switch" && !e.shiftKey) {
            e.preventDefault();
            t.click();
            return;
        }
        const big = t.type === "range" ? Number(t.getAttribute("data-rask-big-step")) : 0;
        if (!(big > 0)) {
            return;
        }
        const up = e.key === "PageUp" || (e.shiftKey && (e.key === "ArrowRight" || e.key === "ArrowUp"));
        const down = e.key === "PageDown" || (e.shiftKey && (e.key === "ArrowLeft" || e.key === "ArrowDown"));
        if (!up && !down) {
            return;
        }
        e.preventDefault();
        const before = t.value;
        t.valueAsNumber = t.valueAsNumber + (up ? big : -big); // the input clamps to min/max and snaps to step
        if (t.value !== before) {
            fire(t, "input");
            fire(t, "change");
        }
    }, true);
}
