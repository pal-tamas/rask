// A select nobody listens to (data-rask-list-own="<value>"): what the reader picks is the browser's, and the page is told nothing.
//
// shadcn's own word for it is uncontrolled: it has a default, holds what was picked, and a form reads it by its name. The list around it opens, moves and
// closes as any other (rask-hooks/list.ts); here a picked row is drawn as the page would have drawn it, the button says its words, and the field it posts by
// holds its value (`data-rask-list-value` on the row).
//
// The attribute is the page's word. A render that says the same one again leaves the pick alone, and is put right where it drew over it; one that says another
// value has chosen for the reader, and wins.

import {listen, near, page} from "../rask-owned.js";

const OWN = "data-rask-list-own";
const VALUE = "data-rask-list-value";
const WORDS = "data-rask-list-words";

interface Pick { over: string; row: string; words: string }

const picks = new WeakMap<Element, Pick>();

function draw(root: Element, pick: Pick): void {
    root.querySelectorAll("[" + VALUE + "]").forEach(function (row) {
        const on = row.getAttribute(VALUE) === pick.row;
        if (row.getAttribute("aria-selected") !== String(on)) row.setAttribute("aria-selected", String(on));
        row.toggleAttribute("data-selected", on);
    });
    const holder = root.querySelector("[" + WORDS + "]");
    if (holder) {
        if (holder.textContent !== pick.words) holder.textContent = pick.words;
        holder.closest("[data-placeholder]")?.removeAttribute("data-placeholder");
    }
    const posted = root.querySelector<HTMLInputElement>("input[type=hidden][name]");
    if (posted && posted.value !== pick.row) posted.value = pick.row;
}

function keep(): void {
    page!.querySelectorAll("[" + OWN + "]").forEach(function (root) {
        const pick = picks.get(root);
        if (!pick) return;
        const now = root.getAttribute(OWN)!;
        if (pick.over === now) {
            draw(root, pick);
            return;
        }
        // The page's own choice. It put right the rows it knew of, not the one the reader had picked.
        picks.delete(root);
        const holder = root.querySelector("[" + WORDS + "]");
        draw(root, {over: now, row: now, words: holder?.getAttribute(WORDS) || ""});
        if (!now) holder?.closest("button")?.setAttribute("data-placeholder", "");
    });
}

if (page) {
    // Put right in the task that drew over it, and not a frame later: a form sent before the app was up is sent right after the app's first frame, if it holds
    // what it held (EarlySubmit.cs). Its words never change without its rows' marks, which are attributes.
    const watch = new MutationObserver(keep);
    listen("click", function (e) {
        const row = near(e.target, "[" + OWN + "] [" + VALUE + "]");
        const root = row && row.closest("[" + OWN + "]");
        if (!row || !root || row.getAttribute("aria-disabled") === "true") return;
        const pick = {over: root.getAttribute(OWN)!, row: row.getAttribute(VALUE)!, words: row.getAttribute("data-rask-list-text") || ""};
        picks.set(root, pick);
        draw(root, pick);
        watch.observe(root, {attributes: true, subtree: true});
    });
}
