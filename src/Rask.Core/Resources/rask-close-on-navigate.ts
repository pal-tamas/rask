// What the reader had open over the page closes when the app navigates.
//
// A menu, a popover, a dropdown of a navbar or a profile, a flyout or a modal of the layout: a client-side
// navigation replaces the content, not the document, so one a layout draws — which the new page leaves as it was —
// stayed open over the page its link had led to (eszaf, 2026-12-02: the bell's flyout over the products page its
// "Besorolás" link opened). Flux UI's do not: a menu closes on the item that is picked, and a `wire:navigate` swaps
// the page out from under everything else. So each one closes by itself, and the app says nothing:
//
//   * WHEN is a navigation (rask-navigated.ts): another path, Back and Forward, or a press on a link to the page
//     already shown. A query that moved is the same page — a filter set from a popover, `?edit=5` opening an editor
//     dialog — and closes nothing; nor does a fragment.
//   * WHAT is every open auto popover (Ui.Dropdown's menus and popovers, a select's list, a picker) and hint
//     popover, and every open modal dialog (Ui.Modal and its flyout, a command palette in one). A manual popover
//     is not the reader's to dismiss — a toast outlives the page that raised it — and stays.
//   * HOW is the way the reader would close it, not the runtime's: the page hears `toggle` and OnClose, so a
//     controlled one (`Open(_open).OnClose(...)`) is told and its state follows. Before anything else the
//     navigation does with focus: this runs as the entry is written, ahead of the host moving focus into the page.
//     A press on a link waits for the click to reach the link's own handler first, as a menu's pick does
//     (rask-menu-keys.ts).

import {onNavigated} from "./rask-navigated.js";
import {isShown, page} from "./rask-owned.js";

type Popover = Element & { hidePopover?: () => void };

function dismissible(panel: Element): boolean {
    const kind = panel.getAttribute("popover");
    return kind !== "manual" && isShown(panel);
}

/** Closes every popover and modal dialog the reader may dismiss that is open on `doc`. */
export function closeOverlays(doc: Document): void {
    // In document order an outer popover comes before the ones nested in it, and closing it closes them too: each
    // is asked again as it is reached.
    const panels = doc.querySelectorAll("[popover]");
    for (let i = 0; i < panels.length; i++) {
        const panel = panels[i] as Popover;
        if (dismissible(panel) && typeof panel.hidePopover === "function") {
            try {
                panel.hidePopover();
            } catch (e) {
                // mid-transition, or gone: nothing left over the page to close
            }
        }
    }
    const dialogs = doc.querySelectorAll<HTMLDialogElement>("dialog[open]");
    for (let i = 0; i < dialogs.length; i++) {
        const dialog = dialogs[i];
        try {
            if (dialog.matches(":modal")) {
                dialog.close();
            }
        } catch (e) {
            // the browser would not close it now
        }
    }
}

if (page) {
    const doc = page;
    onNavigated(function (pressed) {
        if (pressed) setTimeout(function () { closeOverlays(doc); }, 0);
        else closeOverlays(doc);
    });
}
