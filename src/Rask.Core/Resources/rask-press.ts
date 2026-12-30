// A page that arrives while the reader presses is drawn once the press has made its click.
//
// The browser makes a click of a button going down and coming up on ONE element. A page drawn in between — a message
// that goes as its field is corrected, a row pushed in above — moves that element from under the pointer, or takes it
// away: the button comes up on something else, no click is made, and the reader's Save was pressed for nothing. The
// same with the space bar, which clicks as it comes up, and only a button that is still there and not disabled.
//
// So both hosts' render queues ask here before they draw. What waits is drawn in the order it came, in one task, after
// the click has been sent and so before its answer. The page of the press is the page that was pressed: a button the
// waiting page takes away is still clicked, and the server decides what comes of it.
//
// A PRESS, NOT A HOLD. Only on something a click does something to, and no longer than one takes: over once the pointer
// has moved further than a hand shakes (a drag, a selection, a finger that scrolls) or the button has been down for a
// second (a long press; a click takes a tenth of that). Never on a field, a slider, or an element whose page listens to
// the pointer itself: there the page is meant to be drawn while the button is down.

/** How long a press may keep a page waiting, in milliseconds. */
export const LONGEST_PRESS_MS = 1000;
/** How far a pointer may move and still be pressing, in CSS pixels. */
export const SHAKE_PX = 15;
// A finger's click is an event of its own behind its pointerup, where a mouse's is made in the same task.
const TAP_MS = 100;

const BUTTONS = "button, summary, input:is([type=button], [type=submit], [type=reset], [type=image], [type=checkbox], [type=radio])";
const CLICKED = BUTTONS + ", a[href], label, [data-rask-on-click]";
const MOVED_IN = "input, textarea, select, [contenteditable], [role=slider]";
const HEARD = ["pointerdown", "pointermove", "mousedown", "mousemove", "touchstart", "touchmove"]
    .map(function (name) { return "[data-rask-on-" + name + "]"; }).join(", ");

// The next task, on no timer: a page whose clock is stopped — a browser test of an app's own — still draws after a click.
const tasks: (() => void)[] = [];
let channel: MessageChannel | null = null;

/** Runs `then` in a task of its own, after every one asked for before it. */
export function nextTask(then: () => void): void {
    if (typeof MessageChannel !== "function") {
        setTimeout(then, 0);
        return;
    }
    if (!channel) {
        channel = new MessageChannel();
        channel.port1.onmessage = function () { tasks.shift()!(); };
    }
    tasks.push(then);
    channel.port2.postMessage(0);
}

interface Press {
    readonly on: Element;
    /** Where the pointer went down; NaN, which nothing is far from, for a key. */
    readonly x: number;
    readonly y: number;
    /** Resolves as the press is over. */
    readonly over: Promise<void>;
    end(): void;
}

let press: Press | null = null;

/** What a page that has arrived waits for before it is drawn, or null when nothing is being pressed. */
export function pressed(): Promise<void> | null {
    // Taken off the page by a script of the app's: no click will come of it.
    if (press && !press.on.isConnected) press.end();
    return press && press.over;
}

function begin(target: EventTarget | null, selector: string, x: number, y: number): void {
    if (press) press.end();
    const at = target instanceof Element ? target.closest(selector + ", " + MOVED_IN) : null;
    if (!at || !at.matches(selector) || at.closest(HEARD)) return;
    let over = function (): void {};
    const mine: Press = {
        on: at, x, y,
        over: new Promise<void>(function (resolve) { over = resolve; }),
        end() {
            if (press !== mine) return;
            press = null;
            clearTimeout(longest);
            over();
        },
    };
    const longest = setTimeout(mine.end, LONGEST_PRESS_MS);
    press = mine;
}

// After the click, and after the submit it makes: one the browser would refuse over text only the page can judge is
// raised a task later (rask-input.ts).
function clicked(): void {
    const mine = press;
    if (mine) nextTask(function () { nextTask(mine.end); });
}

function dropped(): void {
    if (press) press.end();
}

/** Listens for presses on `page`: each host calls it once, before it draws anything. */
export function watchPresses(page: Document): void {
    const on = function (name: string, then: (e: Event) => void): void {
        page.addEventListener(name, then, {capture: true, passive: true});
    };
    on("pointerdown", function (e) {
        const p = e as PointerEvent;
        if (p.isPrimary && p.button === 0) begin(p.target, CLICKED, p.clientX, p.clientY);
    });
    on("pointermove", function (e) {
        const p = e as PointerEvent;
        if (press && p.isPrimary && Math.hypot(p.clientX - press.x, p.clientY - press.y) > SHAKE_PX) press.end();
    });
    on("pointerup", function (e) {
        const p = e as PointerEvent;
        if (!p.isPrimary || !press) return;
        if (p.pointerType === "mouse") clicked();
        else setTimeout(press.end, TAP_MS);
    });
    on("click", function (e) { if (e.isTrusted) clicked(); });
    on("keydown", function (e) {
        const k = e as KeyboardEvent;
        if (k.key === " " && !k.repeat) begin(k.target, BUTTONS, NaN, NaN);
    });
    on("keyup", function (e) { if ((e as KeyboardEvent).key === " ") clicked(); });
    ["pointercancel", "contextmenu", "dragstart", "visibilitychange"].forEach(function (name) { on(name, dropped); });
    window.addEventListener("blur", dropped);
}
