// Whether the pointer came to an element, or the element to the pointer.
//
// A browser says `mouseover` and `pointerover` too of what a layout put under a pointer nobody touches: a list that opens
// where the mouse was left, rows that move up as a search narrows them, a list an arrow key scrolled. A reader on the
// keyboard has not pointed at any of it, and a row lit by it is the wrong row for the letter or the Enter that comes next.
//
// So the place of the last MOVE is kept, by the mouse's own event: it comes after the overs of the same move, and none
// comes with an over the layout made. Until the first one nobody knows where the pointer is; what it is over is then
// entered by that move (`heard` is called for it), for its own over has gone by unheard.

import {isReplayed, listen} from "./rask-owned.js";

let x = NaN;
let y = NaN;

/** Whether the pointer came to what `e`, a `mouseover` or a `pointerover`, says it is over. A finger always does. */
export function came(e: MouseEvent): boolean {
    return (e as PointerEvent).pointerType === "touch" || isReplayed()
        // A pointer's event may say parts of a pixel, a mouse's never does.
        || (x === x && (Math.floor(e.clientX) !== x || Math.floor(e.clientY) !== y));
}

/** Where the pointer was last moved to, or null before it has been moved. */
export function movedTo(): {x: number; y: number} | null {
    return x === x ? {x, y} : null;
}

const first: ((e: MouseEvent) => void)[] = [];

/** Runs `heard` with the first move of the pointer, which may be over anything: what it is over is entered now. */
export function firstMove(heard: (e: MouseEvent) => void): void {
    first.push(heard);
}

listen("mousemove", function (e) {
    const known = x === x;
    x = Math.floor(e.clientX);
    y = Math.floor(e.clientY);
    if (!known) {
        for (const heard of first) heard(e);
    }
}, {capture: true, passive: true});
