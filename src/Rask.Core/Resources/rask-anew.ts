// An element is one component's. A patch pairs what it draws with what stands there by place and by tag, so the field of a form
// that goes may become the field of the one that comes in its place: a wizard's next step, the next page. The element would keep
// what is the reader's in it — a text not sent yet, a pause being counted, the dialog's `close` still to be raised, the focus — and
// say it to the new component's handler: a value typed for one record is written into another. So such an element is made anew
// from its own markup, as the render drew it, and what was the old one's goes with the old one.
//
// WHOSE IT IS says the handler: a number is never handed to a second component, and a newer component's is higher
// (Component.Handlers.cs). An element whose handler moved to a higher number, while the lower is nowhere on the page any more, is
// another component's. A dialog says it by its id too: one the reader or a Back closed would stay shut as the next page's.
// Where the lower is still there the handlers of one component moved up a place, and the field is the same.

const ON = "data-rask-on-";
const HOLDS = /^(INPUT|TEXTAREA|SELECT|DIALOG|DETAILS)$/;

// Each element whose handler moved up in the patch under way, with the handler it had; null for a dialog that is another by its id.
const moved = new Map<Element, string | null>();

/** The patch is about to write attribute `name` of `el`. */
export function noteRewritten(el: Element, name: string, next: string): void {
    const isDialog = el.tagName === "DIALOG";
    if (name === "id" ? !isDialog : name.lastIndexOf(ON, 0) !== 0 || !HOLDS.test(el.tagName)) {
        return;
    }
    const was = el.getAttribute(name);
    if (name === "id" || was === null) {
        if (isDialog && was !== next) moved.set(el, null);
    } else if (Number(next.slice(1)) > Number(was.slice(1)) && !moved.has(el)) {
        moved.set(el, was);
    }
}

function isOnPage(handler: string): boolean {
    return document.evaluate("boolean(//@*[starts-with(name(),'" + ON + "') and .='" + handler + "'])", document, null, 3, null).booleanValue;
}

function replace(el: Element): void {
    const parsed = document.createElement("template");
    parsed.innerHTML = el.outerHTML;
    const fresh = document.importNode(parsed.content, true).firstElementChild!;
    if (el.tagName === "DIALOG" && el.matches(":modal")) {
        // Shown by the runtime, which shows the new one by what the render says of it.
        fresh.removeAttribute("open");
        fresh.removeAttribute("data-open");
    }
    // What a script drew into it was the old one's.
    fresh.querySelectorAll("[data-rask-opaque]").forEach(function (part) { part.textContent = ""; });
    // The browser takes the focus away as the old one leaves, and would say so to the new component.
    [el, ...el.querySelectorAll("*")].forEach(function (part) {
        for (const name of part.getAttributeNames()) if (name.lastIndexOf(ON, 0) === 0) part.removeAttribute(name);
    });
    el.replaceWith(fresh);
}

/** The patch is written: what it made another component's is made anew. */
export function replaceMoved(): void {
    if (moved.size === 0) {
        return;
    }
    const all = Array.from(moved);
    moved.clear();
    all.forEach(function (one) {
        if (one[0].isConnected && (one[1] === null || !isOnPage(one[1]))) replace(one[0]);
    });
}
