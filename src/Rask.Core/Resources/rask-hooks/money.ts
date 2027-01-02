// What a field with an amount does to its text as it is typed (data-rask-mask-money=".,2": the decimal mark, the thousands mark, the
// decimals): digits in groups of three, as many decimals as there may be. Before the page's own input handler, so the page
// receives the shaped value, and the caret goes back where the reader was typing. The functions are exported for the script fixture.
//
// AN AMOUNT TYPED IS SHAPED, ONE BROUGHT IS READ. A key the amount has no use for does not appear, and the reader sees that.
// A text that comes at once (a paste, a drop, autofill, a script) is shaped only where nothing of it is lost: 12,34 in a field
// whose mark is a dot was saved as 1234. Any other text stays as it came, for the page to read or to refuse (MoneyMarks.Read).

import {listen, page} from "../rask-owned.js";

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
    // A text that stands as it was brought is the page's to read. A mark with nothing behind it was typed.
    if (!readsAsMoney(text.slice(-1) === marks[0] ? text.slice(0, -1) : text, marks)) {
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

/** Whether the whole of `text` is one amount as `marks` write it, groups of three or none, with no more decimals than they have: shaping it loses nothing. */
export function readsAsMoney(text: string, marks: string): boolean {
    const decimal = marks[0] || ".";
    const thousands = marks[1] || ",";
    if (decimal !== "." && thousands !== "." && text.indexOf(decimal) < 0 && text.split(".").length === 2) {
        text = text.replace(".", decimal);
    }
    // Every mark by what it is, so that one pattern reads all languages: d the decimals', g a group's, x anything else. A dot still there where it is
    // not the mark groups, as a German writes it: 1.234,56.
    const plain = text.trim().replace(/[^0-9-]/g, function (c) {
        return c === decimal ? "d" : c === thousands || c === "." || (/\s/.test(c) && /\s/.test(thousands)) ? "g" : "x";
    });
    const places = marks.length > 2 ? parseInt(marks.slice(2), 10) || 0 : 2;
    return /\d/.test(plain) && /^-?(\d*|\d{1,3}(g\d{3})+)(d\d+)?$/.test(plain) && (plain.split("d")[1] || "").length <= places;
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

// The fields whose text came at once and could not be shaped without losing some of it. It stands as it came, whatever is typed
// into it, until it reads as an amount or is gone.
const brought = new WeakSet<Element>();

function shape(field: Field, marks: string, atOnce: boolean): void {
    if (atOnce || brought.has(field)) {
        if (field.value !== "" && !readsAsMoney(field.value, marks)) {
            brought.add(field);
            return;
        }
        brought.delete(field);
    }
    let caret = field.value.length;
    try {
        caret = field.selectionStart ?? caret;
    } catch (e) {
        // a type with no selection (number, email)
    }
    const next = maskMoney(field.value, marks, caret);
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

function marksOf(target: EventTarget | null): string | null {
    return isField(target as Element) ? (target as Field).getAttribute("data-rask-mask-money") : null;
}

if (page) {
    listen("change", function (e) {
        if (e.target instanceof Element) {
            reshaped.delete(e.target);
        }
        // Ahead of what sends it, so that the page and the browser hold one text.
        const marks = marksOf(e.target);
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
        const marks = marksOf(e.target);
        const {inputType, data, isComposing} = e as InputEvent;
        if (marks !== null && !isComposing) {
            shape(e.target as Field, marks, !/^delete/.test(inputType) && data?.length !== 1);
        }
    }, true);
}
