// What a field with a pattern does to its text as it is typed (data-rask-mask="(999) 999-9999"): 9 a digit, a a letter, * either,
// anything else itself. Before the page's own input handler, so the page receives the shaped value, and the caret goes back where
// the reader was typing. The shaping function is exported for the script fixture. An amount is money.ts's.

import {listen, page} from "../rask-owned.js";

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

type Field = HTMLInputElement | HTMLTextAreaElement;

function isField(el: Element | null): el is Field {
    return el instanceof HTMLInputElement || el instanceof HTMLTextAreaElement;
}

function fire(el: Element, type: string): void {
    el.dispatchEvent(new Event(type, {bubbles: true}));
}

// The fields whose text was re-shaped since they last said `change`. The browser counts such a text as the script's, not the
// reader's, and raises no `change` when the field is left: it is raised here, once, where the browser's own would come.
const reshaped = new WeakSet<Element>();

function changed(field: EventTarget | null): void {
    if (field instanceof Element && reshaped.delete(field)) {
        fire(field, "change");
    }
}

function shape(field: Field, pattern: string): void {
    let caret = field.value.length;
    try {
        caret = field.selectionStart ?? caret;
    } catch (e) {
        // a type with no selection (number, email)
    }
    const next = maskPattern(field.value, pattern, caret);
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

if (page) {
    listen("change", function (e) {
        if (e.target instanceof Element) {
            reshaped.delete(e.target);
        }
    }, true);
    listen("focusout", function (e) { changed(e.target); }, true);
    listen("keydown", function (e) {
        if (e.key === "Enter" && !e.isComposing) {
            changed(e.target); // ahead of the submit
        }
    }, true);

    // Capture phase on the document: ahead of the listener that sends the value to the page (rask-input,
    // on the bubble), so what is sent is what is shown.
    listen("input", function (e) {
        const pattern = isField(e.target as Element) ? (e.target as Field).getAttribute("data-rask-mask") : null;
        // A character deleted from a pattern is left deleted: re-shaping would pull the next one into its place
        // under the caret, which is how Flux's (Alpine's) mask behaves too.
        if (pattern !== null && !(e as InputEvent).isComposing && !/^delete/.test((e as InputEvent).inputType)) {
            shape(e.target as Field, pattern);
        }
    }, true);
}
