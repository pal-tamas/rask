// What a field with a pattern or an amount does to its text as it is typed.
//
//   * data-rask-mask="(999) 999-9999" re-shapes what is typed: 9 a digit, a a letter, * either, anything else itself.
//   * data-rask-mask-money=".,2" groups a number (decimal mark, thousands mark, decimals).
//
// Both run before the page's own input handler, so the page receives the shaped value, and both put the caret back where the
// reader was typing. The shaping functions are exported for the script fixture.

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

    // Capture phase on the document: ahead of the listener that sends the value to the page (rask-input,
    // on the bubble), so what is sent is what is shown.
    listen("input", function (e) {
        if (isField(e.target as Element) && !(e as InputEvent).isComposing) {
            const kind = (e as InputEvent).inputType || "";
            shape(e.target as Field, kind.indexOf("delete") === 0);
        }
    }, true);
}
