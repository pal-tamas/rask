// A pick that leaves at once, shown before the page has answered it: a list that says `sent` (rask-list.ts).
//
// The page hears the press on the row, and what the control says is the page's to draw. On a slow link that is a list
// that shuts over the old words. Here the new ones stand the moment the row is pressed, until the page has answered
// every event it was sent; from then on the page's own word stands, whatever it is. A pick it refused is gone with the
// answer, for nothing here is kept past it. An answer to an earlier press may come while a later one waits: what it drew
// of an older word is put right before it is seen, and what it drew of the reader's own takes the copy's place (`restate`).
//
// What the page rendered is never written over, but for the words of a button, which are said beside it as well:
//   data-rask-list-words    on what holds a button's words: the words as rendered;
//   data-rask-list-sent     a <template> of a list of several answers: the tick of a row, and a blank chip. A copy of the
//                           chip stands at the end of `data-rask-list-chips`, a copy of the tick in its row;
//   data-rask-list-coming   written here, on what stands until the answer: `on` a copy, or a row about to be chosen,
//                           `off` a row or a chip about to go. The kit's sheet hides what is going.

import {isAwaiting} from "../../rask-owned.js";

const COMING = "data-rask-list-coming";
const WORDS = "data-rask-list-words";
const REMOVE = "[data-rask-list-remove]";

// What the reader has said of a list the page has not answered yet: the words of a button, and the chips by theirs, there or gone.
interface Said {
    words: string | null;
    chips: Map<string, boolean>;
}

const lists = new Map<Element, Said>();

const renders = typeof MutationObserver === "function" ? new MutationObserver(function () {
    lists.forEach(function (said, root) { restate(root, said); });
    renders!.takeRecords();
}) : null;

function saidOf(root: Element): Said {
    let said = lists.get(root);
    if (!said) {
        lists.set(root, said = {words: null, chips: new Map<string, boolean>()});
        renders?.observe(root, {subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: [WORDS, "aria-selected"]});
    }
    return said;
}

// The page has drawn: what it says of an earlier press is not what stands.
function restate(root: Element, said: Said): void {
    const holder = said.words === null ? null : root.querySelector("[" + WORDS + "]");
    if (holder) {
        write(holder, said.words!);
    }
    root.querySelectorAll("[role=option][aria-selected=true] [" + COMING + "=on]").forEach(function (copied) { copied.remove(); });
    said.chips.forEach(function (on, words) {
        const same = chips(root).filter(function (each) { return wordsOf(each) === words; });
        const drawn = same.filter(function (each) { return each.getAttribute(COMING) !== "on"; });
        if (!on) {
            drawn.forEach(function (each) { each.setAttribute(COMING, "off"); });
        } else if (drawn.length) {
            same.filter(function (each) { return each.getAttribute(COMING) === "on"; }).forEach(function (each) { each.remove(); });
        }
    });
}

// The buttons whose placeholder look was taken off, to be put back when the page still says the same.
const plain = new Map<Element, string>();

function write(holder: Element, words: string): void {
    const text = holder.firstChild;
    if (text && text.nodeType === Node.TEXT_NODE) {
        if ((text as Text).data !== words) {
            (text as Text).data = words;
        }
    } else {
        holder.textContent = words;
    }
}

function copy(root: Element, part: string): Element | null {
    const kept = root.querySelector<HTMLTemplateElement>("template[data-rask-list-sent]");
    const found = kept && kept.content.querySelector("[" + part + "]");
    if (!found) {
        return null;
    }
    const made = found.cloneNode(true) as Element;
    made.setAttribute(COMING, "on");
    return made;
}

function wordsOf(el: Element): string {
    return (el.textContent || "").replace(/\s+/g, " ").trim();
}

function chips(root: Element): Element[] {
    return Array.prototype.map.call(root.querySelectorAll(REMOVE), function (cross: Element) { return cross.parentElement; }) as Element[];
}

function tick(root: Element, row: Element, on: boolean): void {
    const rendered = row.getAttribute("aria-selected") === "true";
    const mine = row.querySelector("[" + COMING + "=on]");
    if (mine) {
        mine.remove();
    }
    if (rendered === on) {
        row.removeAttribute(COMING);
        return;
    }
    row.setAttribute(COMING, on ? "on" : "off");
    const mark = on ? copy(root, "data-rask-list-tick") : null;
    if (mark) {
        row.appendChild(mark);
    }
}

// The chip of `words` comes, or goes: a chip not answered yet is taken out, one the page drew is hidden.
function chip(root: Element, words: string, on: boolean): void {
    saidOf(root).chips.set(words, on);
    const same = chips(root).filter(function (each) { return wordsOf(each) === words; });
    if (!on) {
        const mine = same.filter(function (each) { return each.getAttribute(COMING) === "on"; })[0];
        const drawn = same.filter(function (each) { return !each.hasAttribute(COMING); })[0];
        if (mine) {
            mine.remove();
        } else if (drawn) {
            drawn.setAttribute(COMING, "off");
        }
        return;
    }
    const gone = same.filter(function (each) { return each.getAttribute(COMING) === "off"; })[0];
    if (gone) {
        gone.removeAttribute(COMING);
        return;
    }
    const box = root.querySelector("[data-rask-list-chips]");
    const made = box && copy(root, "data-rask-list-chip");
    if (box && made) {
        made.insertBefore(document.createTextNode(words), made.firstChild);
        box.appendChild(made);
    }
}

/** Whether `row` is chosen as the reader has it: by their last press, and by the page's word where none is waiting. */
export function isChosen(row: Element): boolean {
    const coming = row.getAttribute(COMING);
    return coming === null ? row.getAttribute("aria-selected") === "true" : coming === "on";
}

/** A row was pressed: what the control says of it stands now. `words` are what it is called. */
export function pickSent(root: Element, row: Element, words: string, several: boolean): void {
    const said = saidOf(root);
    if (several) {
        const on = !isChosen(row);
        tick(root, row, on);
        chip(root, words, on);
        return;
    }
    // The row is the chosen one from now, and the one before is not: a list opened again before the answer starts on it.
    root.querySelectorAll("[role=option][" + COMING + "],[role=option][aria-selected=true]").forEach(function (each) { each.setAttribute(COMING, "off"); });
    row.setAttribute(COMING, "on");
    const holder = root.querySelector("[" + WORDS + "]");
    if (!holder) {
        return;
    }
    said.words = words;
    write(holder, words);
    const button = holder.closest("[data-placeholder]");
    if (button) {
        plain.set(button, holder.getAttribute(WORDS)!);
        button.removeAttribute("data-placeholder");
    }
}

/** The cross of a chip was pressed: the chip goes now, and its row loses its tick. */
export function removeSent(root: Element, cross: Element, rows: readonly Element[], labelOf: (row: Element) => string): void {
    const gone = cross.parentElement!;
    const words = wordsOf(gone);
    saidOf(root).chips.set(words, false);
    gone.setAttribute(COMING, "off");
    for (const row of rows) {
        if (labelOf(row) === words) {
            tick(root, row, false);
        }
    }
}

/** The last chip the reader still sees, for Backspace: its cross. */
export function lastCross(root: Element): HTMLElement | null {
    const crosses = Array.prototype.filter.call(root.querySelectorAll(REMOVE), function (cross: Element) { return !going(cross); }) as HTMLElement[];
    return crosses[crosses.length - 1] || null;
}

/** Whether the chip of `cross` is about to go already. */
export function going(cross: Element): boolean {
    return cross.parentElement!.getAttribute(COMING) === "off";
}

/** The words of the chip of `cross` when the page has not drawn it yet, or null: its cross is nobody's, its row takes it off. */
export function notDrawn(cross: Element): string | null {
    return cross.parentElement!.getAttribute(COMING) === "on" ? wordsOf(cross.parentElement!) : null;
}

/** Marks `root` as holding a word of the reader's without drawing any: its text input says it (rask-list.ts). */
export function saidSent(root: Element): void {
    saidOf(root).words = null;
}

/** The page has answered everything it was sent: only what it drew stands. `each` is told every list that was waiting. */
export function answeredSent(each: (root: Element) => void): void {
    if (lists.size === 0 || isAwaiting()) {
        return;
    }
    const waiting = Array.from(lists.keys());
    lists.clear();
    renders?.disconnect();
    for (const root of waiting) {
        root.querySelectorAll("[" + COMING + "]").forEach(function (el) {
            if (el.getAttribute(COMING) === "on" && !el.matches("[role=option]")) {
                el.remove();
            } else {
                el.removeAttribute(COMING);
            }
        });
        const holder = root.querySelector("[" + WORDS + "]");
        if (holder) {
            write(holder, holder.getAttribute(WORDS)!);
            const button = holder.closest("button");
            if (button && plain.get(button) === holder.getAttribute(WORDS)) {
                button.setAttribute("data-placeholder", "");
            }
            if (button) {
                plain.delete(button);
            }
        }
        each(root);
    }
}
