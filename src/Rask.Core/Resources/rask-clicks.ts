// Which document clicks are the app's to take, the same on both hosts.
//
// Both hosts delegate `click` from `document`. What they do with a click they take differs — the
// Server host starts a navigation's progress bar and tracks loading by handler seq, the WASM host
// awaits its dispatch — but which clicks they take, and when they cancel the browser's own action,
// must not: these used to be two hand-kept copies of each guard, and the way that fails is one drifting.
//
// No DOM access at import: everything here runs per click.

import { confirmed } from "./rask-confirm.js";
import { inRoot } from "./rask-host.js";
import { isVisiblyLoading, loadingTarget } from "./rask-loading.js";
import { closestFrom } from "./rask-morph.js";

/**
 * The same-origin URL a plain left click on an `a[data-rask-nav]` navigates to, with the browser's own
 * navigation cancelled — or null, untouched, for a click the browser should handle (a modified or
 * non-primary click, `target="_blank"`, a cross-origin or unparsable href, one already cancelled, or a
 * link to a #section of the page on show — the browser's own fragment move, rask-fragment.ts, which asks
 * the host for nothing and scrolls as the page's CSS `scroll-behavior` says).
 */
export function navLinkClick(e: MouseEvent): URL | null {
    if (e.defaultPrevented) return null;
    if (!linkConfirmed(e)) return null;
    if (e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) return null;
    const a = closestFrom(e.target, "a[data-rask-nav]");
    if (!a) return null;
    if (a.getAttribute("target") === "_blank") return null;
    const href = a.getAttribute("href");
    const url = href ? inAppUrl(href) : null;
    if (!url || sectionOfShownPage(url)) return null;
    e.preventDefault();
    return url;
}

function sectionOfShownPage(url: URL): boolean {
    return url.hash.length > 1 && url.pathname === location.pathname && url.search === location.search;
}

// A link that asks first and runs no handler — `Ui.MenuItem.Href(…).Confirm("…")`, a sign-out — is asked before the
// browser or the host follows it (rask-confirm.ts). Said no to, it goes nowhere; a yes presses it again, and that
// press is followed as any other: by the browser, a page load, for a string href, and by the host for an in-app one.
// A link that runs a handler is asked by handlerClick, before the handler is sent.
function linkConfirmed(e: MouseEvent): boolean {
    const a = closestFrom(e.target, "a[href][data-rask-confirm]");
    if (!a || !inRoot(a) || a.hasAttribute("data-rask-on-click")) return true;
    if (confirmed(a)) return true;
    e.preventDefault();
    return false;
}

/**
 * `href` resolved against the page, or null unless it is a URL of this app's own origin — the only
 * kind an in-app navigation can take, from a link or from front-end code (`__raskHost.navigate`).
 */
export function inAppUrl(href: string): URL | null {
    let url;
    try {
        url = new URL(href, location.href);
    } catch {
        return null;
    }
    return url.origin === location.origin ? url : null;
}

/**
 * The `[data-rask-on-click]` element a click dispatches to, with the click's default cancelled where
 * that is safe — or null when the click is not to be dispatched.
 */
export function handlerClick(e: MouseEvent): Element | null {
    const t = closestFrom(e.target, "[data-rask-on-click]");
    if (!t || !inRoot(t)) return null;
    // A submit/reset button is driven by native form submission (handled by the dedicated submit
    // listener). Don't let an ANCESTOR click handler (e.g. a modal's .modal-dialog shield) hijack it
    // and cancel the default — that would break the form submit. A handler on the button itself
    // still runs: note `button.type` defaults to "submit" for a bare <button>, so gating on the
    // ancestor (t !== btn) is what keeps a plain Button(OnClick:) working here.
    const btn = closestFrom(e.target, "button, input") as HTMLButtonElement | HTMLInputElement | null;
    if (btn && btn !== t && (btn.type === "submit" || btn.type === "reset")) return null;
    // A POPOVER INVOKER is the same case as a submit button, and for the same reason: opening the
    // popover IS the button's default action, so cancelling it leaves an element that says
    // `popovertarget` in the markup and does nothing when pressed. The C# handler still runs — this
    // only declines to cancel — so a control can have both a C# state and the browser's top layer,
    // which is exactly what a listbox or a menu built on [popover] needs. Handled here rather than
    // at the call site because nothing at the call site can reach this listener.
    //
    // An INVOKER COMMAND (`command` + `commandfor`, the HTML invoker API) is the same case again: its
    // default action is the command, so a C# handler on a button that also shows a modal must not
    // cancel the showing.
    //
    // A handler INSIDE the invoker is a control of its own on it — a picker's ×, written in its trigger as Flux
    // writes it — and its press is not the invoker's: the popover stays shut.
    const outer = closestFrom(e.target, "[popovertarget], [commandfor]");
    const invoker = outer && (outer === t || !outer.contains(t)) ? outer : null;
    // A second press on a control still visibly waiting on its first is the double submit a spinner
    // exists to prevent (rask-loading.ts). Before the spinner shows — a fast double-click on a fast
    // handler — it goes through, which keeps a rapid stepper working.
    if (isVisiblyLoading(loadingTarget(t))) {
        if (!invoker) { e.preventDefault(); }
        return null;
    }
    // A list's create row while its search is out (rask-hooks/list.ts): greyed, it takes no pointer, and the keys step over
    // it — and a click that reaches it anyway (assistive tech, a script) makes nothing of a search about to change.
    if (t.hasAttribute("data-rask-list-create") && t.getAttribute("aria-disabled") === "true") {
        e.preventDefault();
        return null;
    }
    // Asked last, of a click that would otherwise go (rask-confirm.ts). Said no to, the click does nothing at
    // all: not the handler, and not the popover or the command it would have opened.
    if (!confirmed(t)) {
        e.preventDefault();
        return null;
    }
    if (!invoker) { e.preventDefault(); }
    return t;
}
