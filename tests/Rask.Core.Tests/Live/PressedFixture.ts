// Script fixture for rask-press.ts: what a page that arrives waits for, and what ends the wait. The clock is faked, so
// the second a press may last is stepped, not slept. The C# test (PressedClientTests) asserts what it reports.

import {nextTask, report} from "../../Rask.TestSupport/ScriptFixtures/fixture.js";

let now = 0;
let timers: {at: number; fn: () => void}[] = [];
const g = globalThis as unknown as Record<string, unknown>;
g.setTimeout = (fn: () => void, ms: number) => timers.push({at: now + ms, fn});
g.clearTimeout = () => {};
function elapse(ms: number): void {
    const until = now + ms;
    for (;;) {
        const due = timers.filter((t) => t.at <= until).sort((a, b) => a.at - b.at)[0];
        if (!due) break;
        timers = timers.filter((t) => t !== due);
        now = due.at;
        due.fn();
    }
    now = until;
}

class El {
    isConnected = true;
    constructor(readonly is: string[], readonly parent: El | null = null) {}
    // Selectors are lists of simple ones: enough to say which of them an element answers to.
    matches(selector: string): boolean { return this.is.some((one) => selector.split(", ").includes(one)); }
    closest(selector: string): El | null { return this.matches(selector) ? this : this.parent ? this.parent.closest(selector) : null; }
}
g.Element = El;
const on: Record<string, (e: unknown) => void> = {};
const onWindow: Record<string, () => void> = {};
g.window = {addEventListener: (name: string, then: () => void) => { onWindow[name] = then; }};

const {LONGEST_PRESS_MS, SHAKE_PX, pressed, watchPresses} = await import("../../../src/Rask.Core/Resources/rask-press.js");
watchPresses({addEventListener: (name: string, then: (e: unknown) => void) => { on[name] = then; }} as unknown as Document);

const button = new El(["button"]);
const down = (target: El, more: object = {}) =>
    on.pointerdown({target, isPrimary: true, button: 0, clientX: 100, clientY: 100, pointerType: "mouse", ...more});
const up = (pointerType = "mouse") => on.pointerup({isPrimary: true, pointerType});
const waits = () => pressed() !== null;
const settle = () => { elapse(LONGEST_PRESS_MS + 1000); };

// What is pressed.
const held: Record<string, boolean> = {};
const target = (name: string, el: El, more?: object) => { down(el, more); held[name] = waits(); settle(); };
target("button", button);
target("iconInButton", new El(["svg"], button));
target("link", new El(["a[href]"]));
target("handler", new El(["[data-rask-on-click]"]));
target("fieldInAHandler", new El(["input"], new El(["[data-rask-on-click]"])));
target("sliderInAHandler", new El(["[role=slider]"], new El(["[data-rask-on-click]"])));
target("text", new El(["p"]));
target("buttonWhosePageHearsThePointer", new El(["button"], new El(["[data-rask-on-pointerdown]"])));
target("rightButton", button, {button: 2});
target("secondFinger", button, {isPrimary: false});

// What ends it.
const ended: Record<string, boolean> = {};
const ends = (name: string, end: () => void) => { down(button); const was = waits(); end(); ended[name] = was && !waits(); settle(); };
ends("a second", () => { elapse(LONGEST_PRESS_MS); });
ends("a drag", () => { on.pointermove({isPrimary: true, clientX: 100 + SHAKE_PX + 1, clientY: 100}); });
ends("pointercancel", () => { on.pointercancel({}); });
ends("the browser's menu", () => { on.contextmenu({}); });
ends("a dragstart", () => { on.dragstart({}); });
ends("the page left", () => { onWindow.blur(); });
ends("the tab hidden", () => { on.visibilitychange({}); });
ends("the button gone", () => { button.isConnected = false; waits(); button.isConnected = true; });

down(button);
elapse(LONGEST_PRESS_MS - 1);
on.pointermove({isPrimary: true, clientX: 100 + SHAKE_PX, clientY: 100});
const keptByAShake = waits();
settle();

// The click, and a submit raised a task after it, come before what waited.
const order: string[] = [];
down(button);
void pressed()!.then(() => { order.push("page"); });
up();
order.push("click");
timers.push({at: now, fn: () => { order.push("submit"); }});
elapse(0);
await nextTask();
const mouse = order.slice();

// A finger's click is a later event: waited for after the finger lifts, and not for ever.
down(button, {pointerType: "touch"});
up("touch");
elapse(50);
const fingerLifted = waits();
on.click({isTrusted: true});
elapse(0);
const fingerClicked = waits();
down(button, {pointerType: "touch"});
up("touch");
elapse(100);
const fingerWithoutAClick = waits();

// A script's click is not the reader's.
down(button);
on.click({isTrusted: false});
elapse(0);
const afterAScriptsClick = waits();
settle();

// The space bar clicks as it comes up, Enter as it goes down.
on.keydown({key: " ", repeat: false, target: button});
on.pointermove({isPrimary: true, clientX: 500, clientY: 500});
on.keyup({key: "Tab"});
elapse(0);
const space = waits();
on.keyup({key: " "});
elapse(0);
const spaceUp = waits();
on.keydown({key: "Enter", repeat: false, target: button});
const enter = waits();
on.keydown({key: " ", repeat: false, target: new El(["input"])});
const spaceInAField = waits();

report({
    held, ended, keptByAShake, mouse, fingerLifted, fingerClicked, fingerWithoutAClick, afterAScriptsClick,
    space, spaceUp, enter, spaceInAField,
});
