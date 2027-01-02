// The app navigated: the one signal the hooks that tidy up after a navigation listen to.
//
// A client-side navigation replaces the content, not the document, so whatever the reader had open over the page —
// a drawer, a menu, a flyout in the layout — would otherwise stay as it was on the page a link led to. What counts
// as a navigation is the same for all of them:
//
//   * a history entry with ANOTHER PATH. Both hosts make one with pushState (replaceState for a redirect), and Back
//     and Forward arrive as popstate — so those three are the signal, read here rather than threaded through each
//     host's navigation code. A query or a fragment that moved is the same page (a filter, `?edit=5`), and is not;
//   * a plain press on a link in this window to the page the reader is ALREADY on (the same path and query, no
//     fragment). That navigates nowhere, so nothing else would say so, and what was opened to reach the link would
//     stay over the page it was opened to reach.
//
// `heard` is told which: `pressed` for the link, whose click has still to reach its own handler.

import {listen, page, seam} from "./rask-owned.js";

const heard: ((pressed: boolean) => void)[] = [];

function tell(pressed: boolean): void {
    for (const one of heard) {
        try {
            one(pressed);
        } catch (e) {
            // one hook failing must not cost the others their tidy-up
        }
    }
}

function install(): void {
    // The page the reader is on, asked for again. Heard on the way down, since a host that routes the link keeps
    // the click.
    listen("click", function (e) {
        if (e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) {
            return;
        }
        const link = e.target instanceof Element ? e.target.closest("a[href]") : null;
        if (!(link instanceof HTMLAnchorElement) || link.hasAttribute("download") || (link.target && link.target !== "_self")) {
            return;
        }
        if (link.href.indexOf("#") >= 0 || link.origin !== location.origin
            || link.pathname !== location.pathname || link.search !== location.search) {
            return;
        }
        tell(true);
    }, true);

    let path = location.pathname;
    const navigated = function (e?: Event): void {
        if (e && e.cancelBubble) {
            return; // a Back the reader called off (rask-hooks/leave.ts): nothing navigated
        }
        if (location.pathname === path) {
            return; // the query or the fragment moved: the same page
        }
        path = location.pathname;
        tell(false);
    };
    const wrap = function (name: "pushState" | "replaceState"): void {
        const original = history[name];
        history[name] = function (this: History) {
            const result = original.apply(this, arguments as unknown as Parameters<History["pushState"]>);
            navigated();
            return result;
        };
    };
    if (typeof history !== "undefined" && typeof history.pushState === "function") {
        wrap("pushState");
        wrap("replaceState");
        // Ahead of the host's own popstate listener, as it was when the hooks were part of the runtime.
        const place = seam.reserved.popstate;
        if (place) place.push(navigated); else window.addEventListener("popstate", navigated);
    }
}

/** Runs `then` each time the app navigates; `pressed` when it was a press on a link to the page already shown. */
export function onNavigated(then: (pressed: boolean) => void): void {
    if (!page) {
        return;
    }
    if (heard.length === 0) {
        install();
    }
    heard.push(then);
}
