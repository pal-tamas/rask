// A checkbox that is neither ticked nor clear (data-rask-indeterminate): some of what it stands for is.
//
// The browser has no attribute for it, only a property of the element, and it is that property assistive tech reads
// and `:indeterminate` matches. The page says `data-rask-indeterminate="true"` or `"false"`; the property follows.
// A press clears it in the browser at once; once the page has answered, its own word stands.

import {converges, page} from "../rask-owned.js";

const MIXED = "data-rask-indeterminate";

function follow(): void {
    page!.querySelectorAll<HTMLInputElement>("input[" + MIXED + "]").forEach(function (box) {
        const mixed = box.getAttribute(MIXED) === "true";
        if (box.indeterminate !== mixed) box.indeterminate = mixed;
    });
}

if (page) {
    follow();
    converges(follow);
    if (typeof MutationObserver === "function") {
        new MutationObserver(follow).observe(page.documentElement, {subtree: true, childList: true, attributes: true, attributeFilter: [MIXED]});
    }
}
