// Which attributes a patch may take away. A patch removes an attribute only when the server wrote it: one the page
// put on a rendered element itself — a canvas's width and height, set by the script that draws on it — was never
// in a render, and a render that leaves it out says nothing about it. The diff already holds to this (it removes
// only what the last render wrote); the morph reconciles against fresh markup, so it cannot tell, and asks here.
//
// What the server writes reaches the page as the parsed document, as fragments inserted, and as the attribute
// writes of a patch. The first two are no attribute mutation at all, and the third runs between `beginPatch` and
// `endPatch`, whose records are dropped. Any other attribute that appears where there was none is the page's, until
// a render writes it.
//
// On the global, like rask-owned.ts's seam: the runtime and the hooks are separate bundles, and two watches would
// each count the other's patches as the page's.

import {replaceMoved} from "./rask-anew.js";
import {seam} from "./rask-owned.js";

interface Written {
    /** What the page added to each element, by name. */
    added: WeakMap<Element, Set<string>>;
    /** The attribute watch; null where there is no document to watch. */
    watch: MutationObserver | null;
    /** How many patches are running, one inside another. */
    depth: number;
    /** How many have run. */
    done?: number;
}

const scope = globalThis as typeof globalThis & {__raskWritten?: Written};

function heard(records: MutationRecord[]): void {
    for (const record of records) {
        const name = record.attributeName;
        const el = record.target as Element;
        if (name !== null && record.oldValue === null && el.hasAttribute(name)) {
            let names = written.added.get(el);
            if (!names) {
                written.added.set(el, names = new Set());
            }
            names.add(name);
        }
    }
}

function watchPage(): MutationObserver | null {
    if (typeof MutationObserver === "undefined" || typeof document === "undefined") {
        return null;
    }
    const watch = new MutationObserver(heard);
    watch.observe(document, {attributes: true, attributeOldValue: true, subtree: true});
    return watch;
}

const written: Written = scope.__raskWritten
    || (scope.__raskWritten = {added: new WeakMap<Element, Set<string>>(), watch: watchPage(), depth: 0});

// What stands elsewhere goes home for a patch, and away again after it. Neither may stop the page: a patch begun and never ended would leave every
// later one inside it, and one that throws as it ends takes the rest of its frame with it.
function move(way: "home" | "away"): void {
    try {
        seam.lent?.[way]();
    } catch (e) {
        console.error(e);
    }
}

/** A patch begins: what the page wrote up to now is the page's, and what the patch writes is the server's. */
export function beginPatch(): void {
    if (written.depth++ === 0) {
        if (written.watch) heard(written.watch.takeRecords());
        move("home");
    }
}

/** How many renders the page has taken: what changed since the last one is a script's doing. */
export function patches(): number {
    return written.done || 0;
}

/** The patch is done: the attributes it wrote were the server's. */
export function endPatch(): void {
    if (--written.depth === 0) {
        replaceMoved();
        written.done = patches() + 1;
        written.watch?.takeRecords();
        move("away");
    }
}

/** A render wrote attribute `name` of `el`: from now on it is the server's to take away. */
export function serverWrote(el: Element, name: string): void {
    const names = written.added.get(el);
    if (names) {
        names.delete(name);
    }
}

/** Whether attribute `name` of `el` is one the page added and no render has written since. */
export function pageAdded(el: Element, name: string): boolean {
    const names = written.added.get(el);
    return names !== undefined && names.has(name);
}

/** Notes, outside any watch, that the page added attribute `name` to `el` — what the watch does, for a test. */
export function notePageAdded(el: Element, name: string): void {
    heard([{attributeName: name, oldValue: null, target: el} as unknown as MutationRecord]);
}
