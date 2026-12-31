// What the reader had open over the page closes when the app navigates.
//
// A menu, a popover, a dropdown of a navbar or a profile, a flyout or a modal of the layout: a client-side
// navigation replaces the content, not the document, so one a layout draws — which the new page leaves as it was —
// stayed open over the page its link had led to (the bell's flyout over the products page its
// "Besorolás" link opened). Flux UI's do not: a menu closes on the item that is picked, and a `wire:navigate` swaps
// the page out from under everything else. So each one closes by itself, and the app says nothing:
//
//   * WHEN is a navigation (rask-navigated.ts): another path, Back and Forward, or a press on a link to the page
//     already shown. A query that moved is the same page — a filter set from a popover, `?edit=5` opening an editor
//     dialog — and closes nothing; nor does a fragment.
//   * WHAT is every open auto popover (Ui.Dropdown's menus and popovers, a select's list, a picker) and hint
//     popover, and every open modal dialog (Ui.Modal and its flyout, a command palette in one). A manual popover
//     is not the reader's to dismiss — a toast outlives the page that raised it — and stays. So does what the new page
//     itself has open: its frame is on the page before the entry is written, and may have made its dialog out of the
//     one the old page had open, which the id it carries now tells. Back and Forward come before the frame, and close
//     whatever is open.
//   * HOW is the way the reader would close it, not the runtime's: the page hears `toggle` and OnClose, so a
//     controlled one (`Open(_open).OnClose(...)`) is told and its state follows. Before anything else the
//     navigation does with focus: this runs as the entry is written, ahead of the host moving focus into the page.
//     A press on a link waits for the click to reach the link's own handler first, as a menu's pick does
//     (rask-menu-keys.ts).

import {onNavigated} from "./rask-navigated.js";
import {isShown, listen, openedAs, page} from "./rask-owned.js";

type Popover = Element & { hidePopover?: () => void };

function dismissible(panel: Element): boolean {
    const kind = panel.getAttribute("popover");
    return kind !== "manual" && isShown(panel);
}

// Made into the new page's own by the frame that came with the navigation. It is the open one from here on.
function isTheNewPages(el: Element): boolean {
    const was = openedAs.get(el);
    openedAs.set(el, el.id);
    return was !== undefined && was !== el.id;
}

/** Closes every popover and modal dialog the reader may dismiss that is open on `doc`. */
export function closeOverlays(doc: Document): void {
    // In document order an outer popover comes before the ones nested in it, and closing it closes them too: each
    // is asked again as it is reached.
    const panels = doc.querySelectorAll("[popover]");
    for (let i = 0; i < panels.length; i++) {
        const panel = panels[i] as Popover;
        if (dismissible(panel) && !isTheNewPages(panel) && typeof panel.hidePopover === "function") {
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
            if (dialog.matches(":modal") && !isTheNewPages(dialog)) {
                dialog.close();
            }
        } catch (e) {
            // the browser would not close it now
        }
    }
}

if (page) {
    const doc = page;
    listen("toggle", function (e) {
        if (e.target instanceof Element && e.target.hasAttribute("popover") && (e as ToggleEvent).newState === "open") {
            openedAs.set(e.target, e.target.id);
        }
    }, true);
    onNavigated(function (pressed) {
        if (pressed) setTimeout(function () { closeOverlays(doc); }, 0);
        else closeOverlays(doc);
    });
}
