// Where focus goes when a render takes away the row that holds it: a deleted row, one another reader deleted. The
// browser puts it on <body>, and a keyboard reader starts again from the top of the page.
//
//   * It goes to the same control of the NEXT row, else of the PREVIOUS one, else to the list (what holds the rows, or
//     what is left around it when that went too), which takes focus only for as long as it holds it.
//   * A ROW is a keyed element among its siblings (`data-rask-key`), of any list: a table's, a chip box's. "The same
//     control" is the one at the same place in the row, by tag.
//   * A DIALOG OR A MENU IN BETWEEN. The confirm dialog holds focus as the row goes, and what opened it went with the
//     row: the place it was opened from (rask-row-focus.ts keeps it) counts once the layer has closed.
//   * Only a focus lost to the page is moved, never one the reader or a component put somewhere; nothing on a page
//     that was navigated to (rask-route-focus.ts); and in a virtual list only beside a row on screen, since scrolling
//     takes rows away as well.
//
// Enter held down deletes one row, not the one focus arrives on as well.

import {listen, page, seam, unasked, type Rows} from "../rask-owned.js";

const KEY = "data-rask-key";

/** Where a lost place was: its row's neighbours, the list, and the way from the row to the control, as a selector. */
interface Home {
    rows: (Node | null)[];
    list: Node | undefined;
    way: string;
}

// The control focus was given to, for a key that is still down.
let arrived: Element | null = null;
const homes = new WeakMap<Element, Home>();

// The children of one key, as Fragment.Key writes them, are one row: `k`, `k~1`, …
function keyOf(node: Node): string {
    return (node instanceof Element && node.getAttribute(KEY) || "").replace(/~\d+$/, "");
}

function heard(rows: Rows): void {
    const records = rows.gone.splice(0);
    const took = new Map<Node, MutationRecord>();
    const added = new Set<Node | null>();
    for (const record of records) {
        record.removedNodes.forEach(function (node) { took.set(node, record); });
        record.addedNodes.forEach(function (node) { added.add(node); });
    }
    for (const place of rows.places()) {
        if (place.isConnected || homes.has(place)) continue;
        const row = place.getRootNode();
        const record = took.get(row);
        // A notice whose time is up, or that was pressed away, is no row: where focus goes from it is the toasts' own matter.
        if (!record || !place.closest("[" + KEY + "]") || place.closest("[data-rask-dismiss-after]")
            || (record.target as Element).closest("[data-rask-toaster]")) continue;

        const key = keyOf(row);
        const beside = function (side: "nextSibling" | "previousSibling"): Node | null {
            let at = key ? record[side] : null;
            while (at && !(at.isConnected && keyOf(at) && keyOf(at) !== key)) at = (at.isConnected ? at : took.get(at) || at)[side];
            return at;
        };
        const both = [beside("nextSibling"), beside("previousSibling")];
        // No row that went: one drawn again as another element, under its own key; a panel that made way for the next.
        // A list whose one row went and whose page was filled anew is still that list; a month's weeks that made way for the next month's are not.
        const alone = (row as Element).matches("li,tr") && !records.some(function (r) {
            return r.target === record.target && Array.from(r.removedNodes).some(function (node) { return keyOf(node) && keyOf(node) !== key; });
        });
        const replaced = !alone && both.every(function (at) { return !at || added.has(at); });
        if (key && Array.from(record.target.childNodes).some(function (node) {
            return keyOf(node) === key || (replaced && keyOf(node) && added.has(node));
        })) continue;

        let list: Node | undefined = record.target;
        while (list && !list.isConnected) list = took.get(list.getRootNode())?.target;
        let way = "";
        for (let at = place; at !== row; at = at.parentElement!) {
            let nth = 1;
            for (let before = at.previousElementSibling; before; before = before.previousElementSibling) if (before.localName === at.localName) nth++;
            way = ">" + at.localName + ":nth-of-type(" + nth + ")" + way;
        }
        homes.set(place, {rows: both, list, way});
    }
    settleSoon(rows);
}

function onScreen(row: Element): boolean {
    const box = row.getBoundingClientRect();
    return row.contains(document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2));
}

// In the next task: what closes a dialog, or focuses a field of its own, has done so by then.
function settleSoon(rows: Rows): void {
    setTimeout(function () { settle(rows); }, 0);
}

function settle(rows: Rows): void {
    const active = document.activeElement;
    // What a closed dialog hides holds focus until the browser's next frame.
    if (active && active !== document.body && active !== document.documentElement && active.getClientRects().length) return;
    let list: Node | undefined;
    if (rows.on === location.pathname) {
        for (const place of rows.places()) {
            const home = homes.get(place);
            if (place.isConnected) {
                if (!place.getClientRects().length) continue;
                rows.last = place; // still there: its row may go once the answer is in
                return;
            }
            if (!home) continue;
            const virtual = home.list instanceof Element && home.list.querySelector(":scope>[data-rask-virtual]");
            for (const row of home.rows as (Element | null)[]) {
                const control = row && row.isConnected && (!virtual || onScreen(row)) && (home.way ? row.querySelector<HTMLElement>(":scope" + home.way) : row as HTMLElement);
                if (!control) continue;
                unasked(function () { control.focus({preventScroll: true}); });
                if (document.activeElement === control) {
                    arrived = control;
                    return;
                }
            }
            if (!virtual) list = home.list;
        }
    }
    rows.last = null;
    const target = (list && list.nodeName === "TBODY" ? list.parentNode : list) as HTMLElement | undefined;
    if (target && target.isConnected && target !== document.body) unasked(function () { focusInto(target); });
}

// Focusable for as long as it holds focus, as rask-route-focus.ts makes a page's <main>.
function focusInto(target: HTMLElement): void {
    const added = !target.hasAttribute("tabindex");
    if (added) target.setAttribute("tabindex", "-1");
    target.focus({preventScroll: true});
    if (!added) return;
    if (document.activeElement === target) target.addEventListener("blur", function () { target.removeAttribute("tabindex"); }, {once: true});
    else target.removeAttribute("tabindex");
}

if (page && seam.rows) {
    const rows = seam.rows;
    rows.heard = function () { heard(rows); };
    // The layer that held focus has closed: a row may have gone while it was open.
    listen("close", function () { settleSoon(rows); }, true);
    listen("keydown", function (e) {
        if ((e as KeyboardEvent).repeat && (e as KeyboardEvent).key === "Enter" && e.target === arrived) e.preventDefault();
    }, true);
    heard(rows);
}
