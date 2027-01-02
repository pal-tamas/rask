// The devtools' place on the page: a corner pill that opens a drawer docked to the bottom or the right edge.
//
// Everything lives in an open shadow root on a <rask-devtools> element appended to <html>, after <body>:
//   * the app's stylesheets cannot reach inside it, whatever they select,
//   * data-rask-managed keeps the morph from removing it on a full frame,
//   * <body> keeps its place among <html>'s children, which the diff's positional paths walk through.
// DOM APIs only, never innerHTML, so a strict Content-Security-Policy changes nothing. Nothing covers the page until
// the drawer is opened, and the panel iframe is not created until then either.
//
// The pill sits bottom-LEFT: bottom-right is the hot-reload pill's, and the dev-error panel spans the bottom centre.

import {followPageScheme} from "./scheme.js";

export type Dock = "bottom" | "right";

export const DOCK_STORAGE_KEY = "rask.devtools.dock";

declare global {
    interface Window {
        /** Present once the devtools host has run in this document, whichever host loaded it. */
        __raskDevtoolsHost?: { readonly version: 1; readonly dock: DockHandle };
    }
}

export interface DockOptions {
    /** The panel page the drawer frames: a Server host's panel URL, or null when the panel is not a page. */
    readonly panelUrl: string | null;
    /** The panel frame's document, for a host whose panel is not a page (WASM). Used when there is no panel URL. */
    readonly frameDocument?: string | null;
    /** Called once, when the drawer first opens and its frame has been attached. */
    readonly onFrame?: (frame: HTMLIFrameElement) => void;
    /** Called whenever the drawer closes, however it was closed. */
    readonly onClose?: () => void;
}

export interface DockHandle {
    readonly element: HTMLElement;
    /** The devtools' shadow root, where the page overlays are drawn beside the pill and the drawer. */
    readonly shadow: ShadowRoot;
    isOpen(): boolean;
    toggle(): void;
    /** Creates the panel frame without opening the drawer, so the panel runs while it is shut. */
    preload(): void;
    /** Shows `count` unseen errors as a red dot on the pill while the drawer is shut; 0 takes the dot away. */
    setAlert(count: number): void;
    side(): Dock;
    setSide(side: Dock): void;
}

// shadcn's nova look, as the panel inside is drawn (Rask.Ui's theme and its button and badge), written out: nothing of the
// page's own theme is read, so the tools look alike in every app and no style of theirs reaches the page.
const LIGHT =
    "color-scheme:light!important;" +
    "--fg:oklch(.145 0 0);--muted:oklch(.556 0 0);--line:oklch(.922 0 0);--surface:#fff;" +
    "--primary:oklch(.205 0 0);--primary-fg:oklch(.985 0 0);--wash:oklch(.97 0 0);--ring:oklch(.708 0 0);" +
    "--badge:oklch(.577 .245 27.325);--badge-fg:#fff;";
const DARK =
    "color-scheme:dark!important;" +
    "--fg:oklch(.985 0 0);--muted:oklch(.708 0 0);--line:oklch(1 0 0/.1);--surface:oklch(.145 0 0);" +
    "--primary:oklch(.922 0 0);--primary-fg:oklch(.205 0 0);--wash:oklch(.269 0 0);--ring:oklch(.556 0 0);" +
    "--badge:oklch(.704 .191 22.216);--badge-fg:oklch(.145 0 0);";
const FLOAT = "0 10px 15px -3px rgb(0 0 0/.1),0 4px 6px -4px rgb(0 0 0/.1)";
const FONT = 'ui-sans-serif,system-ui,-apple-system,"Segoe UI",Roboto,sans-serif';

const CSS =
    // Important, as what a page says of every element ("* { … }") otherwise beats what the host says of itself.
    ":host{all:initial!important;" + LIGHT + "}" +
    // Dark when the page says so (scheme.ts), or when it says nothing and the system is dark.
    ":host([data-scheme=dark]){" + DARK + "}" +
    "@media (prefers-color-scheme:dark){:host(:not([data-scheme=light])){" + DARK + "}}" +
    // Native-feel defaults the panel's sheet gives, said here because that sheet stays in the frame: no text selection on
    // the chrome, no double-tap zoom or grey tap flash on a button, the hand on what presses and the arrow on what cannot.
    ".pill,.bar{-webkit-user-select:none;user-select:none}" +
    "button{cursor:pointer;touch-action:manipulation;-webkit-tap-highlight-color:transparent}" +
    "button:disabled,button[aria-busy=true]{cursor:default}" +
    "button:focus-visible{outline:2px solid var(--ring);outline-offset:1px}" +
    // The pill: a button, lifted off the page.
    ".pill{position:fixed;left:12px;bottom:12px;z-index:2147483647;box-sizing:border-box;display:inline-flex;" +
    "align-items:center;justify-content:center;gap:8px;height:32px;margin:0;padding:0 10px;border-radius:10px;" +
    "border:0;background:var(--primary);color:var(--primary-fg);white-space:nowrap;" +
    "font:500 14px/20px " + FONT + ";box-shadow:" + FLOAT + "}" +
    ".pill:hover{background:color-mix(in oklab,var(--primary) 80%,var(--surface))}" +
    // The unseen-error count: a badge.
    ".dot{display:inline-flex;align-items:center;height:20px;box-sizing:border-box;padding:2px 8px;border-radius:26px;background:var(--badge);" +
    "color:var(--badge-fg);font:500 12px/16px " + FONT + ";white-space:nowrap}" +
    ".dot[hidden]{display:none}" +
    // The drawer: the panel's ground, a line on the side that meets the page, and a lift.
    ".drawer{position:fixed;z-index:2147483647;display:flex;flex-direction:column;box-sizing:border-box;" +
    "background:var(--surface);color:var(--fg);font:400 14px/20px " + FONT + ";box-shadow:" + FLOAT + "}" +
    ".drawer[hidden]{display:none}" +
    ".drawer[data-side=bottom]{left:0;right:0;bottom:0;height:40vh;border-top:1px solid var(--line)}" +
    ".drawer[data-side=right]{top:0;right:0;bottom:0;width:min(440px,92vw);border-left:1px solid var(--line)}" +
    ".bar{display:flex;align-items:center;gap:4px;padding:4px 4px 4px 12px;border-bottom:1px solid var(--line)}" +
    ".title{margin-right:auto;font-weight:500;color:var(--fg)}" +
    // Ghost buttons, the smallest; the side the drawer is docked to is pressed.
    ".btn{box-sizing:border-box;display:inline-flex;align-items:center;justify-content:center;height:24px;margin:0;" +
    "padding:0 8px;border:0;border-radius:8px;background:transparent;color:var(--muted);" +
    "font:500 12px/16px " + FONT + ";white-space:nowrap}" +
    ".btn:hover{background:var(--wash);color:var(--fg)}" +
    ".btn[aria-pressed=true]{background:var(--wash);color:var(--fg)}" +
    ".btn.close{color:var(--fg)}" +
    ".frame{flex:1;border:0;width:100%;background:var(--surface)}";

function readSide(): Dock {
    try {
        return localStorage.getItem(DOCK_STORAGE_KEY) === "right" ? "right" : "bottom";
    } catch {
        // Storage blocked — a sandboxed frame, a privacy mode. The choice then lasts this page.
        return "bottom";
    }
}

function writeSide(side: Dock): void {
    try {
        localStorage.setItem(DOCK_STORAGE_KEY, side);
    } catch {
        // As above.
    }
}

/** Ctrl+Shift+D, or Cmd+Shift+D on a Mac. By physical key, so a keyboard layout cannot move it. */
export function isToggleShortcut(e: KeyboardEvent): boolean {
    return e.shiftKey && (e.ctrlKey || e.metaKey) && !e.altKey && e.code === "KeyD";
}

function button(className: string, text: string, label?: string): HTMLButtonElement {
    const b = document.createElement("button");
    b.type = "button";
    b.className = className;
    b.textContent = text;
    if (label) b.setAttribute("aria-label", label);
    return b;
}

export function installDock(options: DockOptions): DockHandle {
    const element = document.createElement("rask-devtools");
    element.setAttribute("data-rask-managed", "");
    const shadow = element.attachShadow({mode: "open"});

    const style = document.createElement("style");
    style.textContent = CSS;

    const pill = button("pill", "Rask", "Rask DevTools");
    const dot = document.createElement("span");
    dot.className = "dot";
    dot.hidden = true;
    dot.setAttribute("aria-hidden", "true");
    pill.appendChild(dot);
    let alertCount = 0;
    const showAlert = () => {
        dot.hidden = alertCount === 0 || !drawer.hidden;
        dot.textContent = alertCount > 99 ? "99+" : String(alertCount);
        pill.setAttribute("aria-label", alertCount === 0
            ? "Rask DevTools"
            : "Rask DevTools, " + alertCount + (alertCount === 1 ? " new error" : " new errors"));
    };
    pill.title = "Rask DevTools (Ctrl+Shift+D)";
    pill.setAttribute("aria-expanded", "false");
    pill.setAttribute("aria-controls", "drawer");

    const drawer = document.createElement("section");
    drawer.id = "drawer";
    drawer.className = "drawer";
    drawer.hidden = true;
    drawer.setAttribute("aria-label", "Rask DevTools");

    const bar = document.createElement("div");
    bar.className = "bar";
    const title = document.createElement("span");
    title.className = "title";
    title.textContent = "Rask DevTools";
    const toBottom = button("btn", "Bottom", "Dock to the bottom");
    const toRight = button("btn", "Right", "Dock to the right");
    const close = button("btn close", "Close", "Close Rask DevTools");
    bar.appendChild(title);
    bar.appendChild(toBottom);
    bar.appendChild(toRight);
    bar.appendChild(close);
    drawer.appendChild(bar);

    let current = readSide();
    let frame: HTMLIFrameElement | null = null;

    const applySide = () => {
        drawer.setAttribute("data-side", current);
        toBottom.setAttribute("aria-pressed", String(current === "bottom"));
        toRight.setAttribute("aria-pressed", String(current === "right"));
    };

    // The panel frame, created once: on first open, or earlier when the page needs the panel running with the drawer shut.
    const ensureFrame = () => {
        if (!frame && (options.panelUrl || options.frameDocument)) {
            frame = document.createElement("iframe");
            frame.className = "frame";
            frame.title = "Rask DevTools panel";
            if (options.panelUrl) {
                frame.src = options.panelUrl;
            } else {
                frame.srcdoc = options.frameDocument!;
            }
            drawer.appendChild(frame);
            // Attached first: a frame's window exists only once it is in the document.
            options.onFrame?.(frame);
        }
    };

    const open = () => {
        ensureFrame();
        drawer.hidden = false;
        pill.setAttribute("aria-expanded", "true");
        showAlert();
    };

    const shut = () => {
        drawer.hidden = true;
        pill.setAttribute("aria-expanded", "false");
        showAlert();
        pill.focus();
        options.onClose?.();
    };

    const handle: DockHandle = {
        element,
        shadow,
        isOpen: () => !drawer.hidden,
        toggle: () => (drawer.hidden ? open() : shut()),
        preload: ensureFrame,
        setAlert: (count: number) => {
            alertCount = Math.max(0, Math.floor(count));
            showAlert();
        },
        side: () => current,
        setSide: (side: Dock) => {
            current = side;
            writeSide(side);
            applySide();
        },
    };

    pill.addEventListener("click", () => handle.toggle());
    close.addEventListener("click", shut);
    toBottom.addEventListener("click", () => handle.setSide("bottom"));
    toRight.addEventListener("click", () => handle.setSide("right"));

    // Capture on window runs before every document listener, the runtime's key forwarding included, so the shortcut
    // opens the tools and never reaches the app as a keystroke.
    window.addEventListener("keydown", (e: KeyboardEvent) => {
        if (!isToggleShortcut(e)) return;
        e.preventDefault();
        e.stopImmediatePropagation();
        handle.toggle();
    }, true);

    applySide();
    followPageScheme(element);
    shadow.appendChild(style);
    shadow.appendChild(pill);
    shadow.appendChild(drawer);
    document.documentElement.appendChild(element);
    return handle;
}
