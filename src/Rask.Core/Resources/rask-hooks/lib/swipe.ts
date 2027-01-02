// What a swipe means, in numbers: which way it goes, and whether it went far enough to put something away. The toasts
// (../toaster.ts) and the drawer (../drawer.ts) follow the finger with it. The rules are Base UI's (MIT), which shadcn's parts stand on.

export type Direction = "up" | "down" | "left" | "right";

export interface Point {
    x: number;
    y: number;
}

/** How far it has gone the way of `direction`; negative the other way. */
export function along(direction: Direction, by: Point): number {
    return direction === "up" ? -by.y : direction === "down" ? by.y : direction === "left" ? -by.x : by.x;
}

/** What follows the finger all the way in the directions it may go, and only a little in the others: the root of it. */
export function damped(by: Point, directions: Direction[]): Point {
    const axis = function (delta: number, back: Direction, on: Direction): number {
        return directions.indexOf(delta < 0 ? back : on) < 0 ? Math.sign(delta) * Math.sqrt(Math.abs(delta)) : delta;
    };
    return {x: axis(by.x, "left", "right"), y: axis(by.y, "up", "down")};
}

/** Where the finger last turned back, along each axis: what a change of mind is measured from. */
export function turned(last: Point, at: Point, moved: Point): Point {
    const axis = function (to: number, from: number, by: number): number {
        return (by < 0 && to > from) || (by > 0 && to < from) ? to : from;
    };
    return {x: axis(at.x, last.x, moved.x), y: axis(at.y, last.y, moved.y)};
}

/** The place and the size an element is drawn at by its transform. */
export function transformOf(el: Element): Point & {scale: number} {
    const drawn = getComputedStyle(el).transform;
    const matrix = new DOMMatrixReadOnly(drawn === "none" ? "" : drawn);
    return {x: matrix.m41, y: matrix.m42, scale: Math.sqrt(matrix.m11 * matrix.m11 + matrix.m12 * matrix.m12)};
}

/** Runs `then` when what moves on `el` itself has come to rest: at once where nothing does, as for a reader who wants no motion. */
export function settled(el: Element, then: () => void): void {
    requestAnimationFrame(function () {
        const moving = el.getAnimations().map(function (one) { return one.finished; });
        Promise.allSettled(moving).then(then);
    });
}
