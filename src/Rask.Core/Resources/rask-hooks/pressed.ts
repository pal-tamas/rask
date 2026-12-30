// A button that stays pressed (data-rask-pressed): it says so before the page has answered.
//
// The state is the page's: `aria-pressed` is what it renders, and `data-rask-pressed` says the same for this module to
// go back to. A press shows at once; once the page has answered everything it was sent, the rendered word stands, so a
// press it refused is taken back. In a group of which one is pressed (`data-rask-pressed-one` on the element around
// them) a press lets go of the others.

import {isAwaiting, listen, near, page, whenQuiet} from "../rask-owned.js";

const PRESSED = "data-rask-pressed";
const pending = new Set<Element>();

function show(button: Element, pressed: boolean): void {
    button.setAttribute("aria-pressed", pressed ? "true" : "false");
    pending.add(button);
}

function settle(): void {
    if (isAwaiting()) {
        return;
    }
    pending.forEach(function (button) {
        button.setAttribute("aria-pressed", button.getAttribute(PRESSED) || "false");
    });
    pending.clear();
}

if (page) {
    listen("click", function (e) {
        const button = near(e.target, "[" + PRESSED + "]");
        if (!button || button.matches(":disabled,[aria-disabled=true]")) {
            return;
        }
        const pressed = button.getAttribute("aria-pressed") !== "true";
        const group = button.closest("[data-rask-pressed-one]");
        if (group && pressed) {
            group.querySelectorAll("[" + PRESSED + "][aria-pressed=true]").forEach(function (other) { show(other, false); });
        }
        show(button, pressed);
        // One the page listens to nothing of is let go again; asked once this click has reached the host.
        setTimeout(settle, 0);
    });
    whenQuiet(settle);
}
