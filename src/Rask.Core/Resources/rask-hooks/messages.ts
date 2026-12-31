// A list of messages that scrolls as a chat does: it opens at the end, holds the turn being answered in place, follows the end while
// the reader is there, and stays put when older messages arrive above. When to scroll and where is shadcn's own code
// (lib/message-scroller.ts, generated); this file is what its React components do around it (their components.tsx).
//
// The box says `data-rask-messages`, the settings as JSON. In it: `data-rask-messages-view`, `data-rask-messages-content` with an
// empty box last, `data-rask-messages-to="start|end"` on a button, and two hidden fields, there where the page listens:
// `data-rask-messages-scrollable` ("start end") and `data-rask-messages-visible` (JSON: the turn being read, then all that is seen).
// `data-rask-messages-go="<turn> <JSON>"` is the page asking for a place; a new turn is a new wish.

import {own, page} from "../rask-owned.js";
import {hookOf} from "./lib/react-hooks.js";
import {USER_SCROLL_KEYS, useMessageScrollerController} from "./lib/message-scroller.js";

const ROOT = "[data-rask-messages]";

interface Scroller {settings: string | null; turn: string; update(): void; stop(): void}

const scrollers = new Map<HTMLElement, Scroller>();

function hold(el: Element, name: string, value: string | null): void {
    own(el, name);
    if (value === null) el.removeAttribute(name); else if (el.getAttribute(name) !== value) el.setAttribute(name, value);
}

function tell(root: Element, field: string, value: string): void {
    const input = root.querySelector<HTMLInputElement>(":scope > input[" + field + "]");
    if (input && input.value !== value) {
        input.value = value;
        input.dispatchEvent(new Event("change", {bubbles: true}));
    }
}

function adopt(root: HTMLElement): void {
    const viewport = root.querySelector<HTMLElement>("[data-rask-messages-view]");
    const content = viewport && viewport.querySelector<HTMLElement>("[data-rask-messages-content]");
    const spacer = content && content.querySelector<HTMLElement>(":scope > [data-message-scroller-spacer]");
    if (!viewport || !content || !spacer) return;

    const hook = hookOf(useMessageScrollerController as (props: object) => any);
    const settings = function (): object { return JSON.parse(root.getAttribute("data-rask-messages") || "{}"); };
    let {context, registerMessage} = hook.render(settings());
    ["data-scrollable", "data-autoscrolling"].forEach(function (name) { own(root, name); own(viewport, name); });
    ["hidden", "style"].forEach(function (name) { own(spacer, name); });

    const items = new Map<string, HTMLElement>();
    const register = function (): void {
        const now = new Map<string, HTMLElement>();
        content.querySelectorAll<HTMLElement>(":scope > [data-message-id]").forEach(function (el) { now.set(el.dataset.messageId!, el); });
        items.forEach(function (el, id) { if (now.get(id) !== el) { registerMessage(id, null, el); items.delete(id); } });
        now.forEach(function (el, id) { if (items.get(id) !== el) { items.set(id, el); registerMessage(id, el, null); } });
    };
    const changed = function (): void { register(); context.handleContentChange(); };

    const draw = function (): void {
        const state = context.stateStore.getSnapshot();
        root.querySelectorAll<HTMLElement>("[data-rask-messages-to]").forEach(function (button) {
            const active = button.getAttribute("data-rask-messages-to") === "start" ? state.start : state.end;
            hold(button, "data-active", active ? "true" : "false");
            hold(button, "inert", active ? null : "");
            hold(button, "tabindex", active ? null : "-1");
        });
        tell(root, "data-rask-messages-scrollable", [state.start && "start", state.end && "end"].filter(Boolean).join(" "));
    };
    const pending = function (): void {
        const waits = context.pendingDefaultScrollStore.getSnapshot() ? "" : null;
        hold(root, "data-pending-scroll", waits);
        hold(viewport, "data-pending-scroll", waits);
    };
    const go = function (): void {
        const said = root.getAttribute("data-rask-messages-go") || "";
        const turn = said.split(" ", 1)[0];
        if (!turn || scroller.turn === turn) return;
        scroller.turn = turn;
        const {to, id, ...how} = JSON.parse(said.slice(turn.length + 1));
        if (to === "message") context.scrollToMessage(id, how); else if (to === "start") context.scrollToStart(how); else context.scrollToEnd(how);
    };

    const quit: (() => void)[] = [];
    const on = function (type: string, heard: (e: any) => void): void {
        viewport.addEventListener(type, heard, {passive: true});
        quit.push(function () { viewport.removeEventListener(type, heard); });
    };
    on("scroll", function () { context.syncAfterScroll(); });
    on("wheel", function () { context.userScrollIntent(); });
    on("touchmove", function () { context.userScrollIntent(); });
    on("keydown", function (e: KeyboardEvent) { if (USER_SCROLL_KEYS.has(e.key)) context.userScrollIntent(); });
    const click = function (e: MouseEvent): void {
        const button = e.target instanceof Element ? e.target.closest<HTMLElement>("[data-rask-messages-to]") : null;
        if (!button) return;
        button.blur();
        const how = {behavior: button.getAttribute("data-rask-messages-behavior") || "smooth"};
        if (button.getAttribute("data-rask-messages-to") === "start") context.scrollToStart(how); else context.scrollToEnd(how);
    };
    root.addEventListener("click", click);

    const scroller: Scroller = {
        settings: root.getAttribute("data-rask-messages"), turn: "",
        update() {
            const says = root.getAttribute("data-rask-messages");
            if (says !== scroller.settings) {
                scroller.settings = says;
                ({context, registerMessage} = hook.render(settings()));
                hook.settle();
            }
            go();
            draw();
        },
        stop() {
            quit.forEach(function (off) { off(); });
            root.removeEventListener("click", click);
            hook.stop();
            scrollers.delete(root);
        },
    };
    scrollers.set(root, scroller);

    // As React mounts them: the elements, the list's own effect, then the provider's.
    context.setSpacerElement(spacer);
    context.setContentElement(content);
    context.setViewportElement(viewport);
    context.setRootElement(root);
    context.preserveScrollOnPrependRef.current = viewport.getAttribute("data-rask-messages-view") !== "moves";
    quit.push(context.stateStore.subscribe(draw), context.pendingDefaultScrollStore.subscribe(pending));
    if (root.querySelector(":scope > input[data-rask-messages-visible]")) {
        const seen = function (): void {
            const now = context.visibilityStore.getSnapshot();
            tell(root, "data-rask-messages-visible", JSON.stringify([now.currentAnchorId].concat(now.visibleMessageIds)));
        };
        quit.push(context.visibilityStore.subscribe(seen, context.observeVisibility, context.unobserveVisibility));
    }
    go();
    changed();
    hook.settle();
    pending();
    draw();

    const list = new MutationObserver(changed);
    list.observe(content, {childList: true});
    let frame = 0;
    const sizes = new ResizeObserver(function () {
        cancelAnimationFrame(frame);
        frame = requestAnimationFrame(function () { context.handleResize(); });
    });
    sizes.observe(viewport);
    sizes.observe(content);
    quit.push(function () { list.disconnect(); sizes.disconnect(); cancelAnimationFrame(frame); });
}

if (page && typeof MutationObserver === "function" && typeof ResizeObserver === "function") {
    const doc = page;
    const all = function (): void {
        scrollers.forEach(function (scroller, root) { if (!root.isConnected) scroller.stop(); });
        doc.querySelectorAll<HTMLElement>(ROOT).forEach(function (root) { if (!scrollers.has(root)) adopt(root); });
    };
    if (doc.readyState === "loading") doc.addEventListener("DOMContentLoaded", all); else all();
    new MutationObserver(function (records) {
        if (records.some(function (r) { return r.type === "childList"; })) all();
        records.forEach(function (r) { if (r.type === "attributes") scrollers.get(r.target as HTMLElement)?.update(); });
    }).observe(doc.documentElement, {subtree: true, childList: true, attributes: true, attributeFilter: ["data-rask-messages", "data-rask-messages-go"]});
}
