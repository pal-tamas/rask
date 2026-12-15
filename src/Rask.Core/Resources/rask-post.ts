// A press that POSTs: `data-rask-post="/kilepes"` on a button, the way the frame's sign-out goes (Ui.AppFrame.SignOut).
//
// A sign-out is a POST, not a link: a GET that signs out is one any page can make the browser follow, an image or a
// prefetch included. So the press builds a plain form — method post, the address, and the page's proof — and submits
// it the browser's own way, the same on both hosts: a page load, the endpoint's answer clears its cookie, and the
// browser follows its redirect. Nothing goes over the socket, which cannot write a Set-Cookie.
//
// The proof is the one Rask's own inside endpoints take (rask-page-proof.ts, OwnPage on the server): the page cookie
// echoed in a `rask-page` field. Only script running on this origin can read the cookie, so another site's form cannot
// say it; the browser adds Origin and Sec-Fetch-Site on its own.
//
// It asks first when it says so (`data-rask-confirm`, rask-confirm.ts): said no to, nothing is posted; a yes presses
// the button again, and that press posts.
//
// No DOM access at import but the listener, installed once however many bundles import it.

import {confirmed} from "./rask-confirm.js";
import {inRoot} from "./rask-host.js";
import {closestFrom} from "./rask-morph.js";
import {pageCookie} from "./rask-page-proof.js";

export const POST = "data-rask-post";
export const PROOF = "rask-page";

/**
 * The address a plain left press on a `[data-rask-post]` posts to, with the press's default cancelled — or null, for a
 * press that posts nothing: another element, a modified or non-primary press, one already taken, one said no to, or
 * an address that is not this app's.
 */
export function postPress(e: MouseEvent): URL | null {
    if (e.defaultPrevented || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) return null;
    const el = closestFrom(e.target, "[" + POST + "]");
    if (!el || !inRoot(el) || el.hasAttribute("disabled")) return null;
    e.preventDefault();
    if (!confirmed(el)) return null;
    let url: URL;
    try {
        url = new URL(el.getAttribute(POST) || "", location.href);
    } catch {
        return null;
    }

    // Never another origin: the proof is this page's, and goes nowhere else.
    return url.origin === location.origin ? url : null;
}

/** Posts the proof to `url` as a plain form the browser submits: a page load, as a form without the runtime makes. */
export function post(doc: Document, url: URL, proof: string | null): void {
    const form = doc.createElement("form");
    form.method = "post";
    form.action = url.href;
    form.hidden = true;
    const field = doc.createElement("input");
    field.type = "hidden";
    field.name = PROOF;
    field.value = proof ?? "";
    form.appendChild(field);
    doc.body.appendChild(form);
    form.submit();
}

const postWindow = globalThis as typeof globalThis & { __raskPost?: boolean };

if (typeof document !== "undefined" && !postWindow.__raskPost) {
    postWindow.__raskPost = true;
    document.addEventListener("click", function (e) {
        const url = postPress(e);
        if (url) post(document, url, pageCookie());
    });
}
