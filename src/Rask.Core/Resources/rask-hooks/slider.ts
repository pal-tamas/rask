// A slider whose thumbs follow the pointer in the browser (data-rask-slider).
//
// Each thumb holds the browser's own <input type="range">, unseen: it has the keys, the focus and what assistive tech
// reads. The pointer is handled here, for two of them over one track would hide one another: a press anywhere on the
// slider takes the nearest thumb and drags it, an `input` for every step it lands on and a `change` as it is let go. What is seen is drawn from two numbers on the slider's root, `--from` and `--to`, 0 to 1. The
// page renders both, and here they are kept to what the inputs hold: as a thumb moves, and whenever the page moves one.
//
//   data-rask-slider="<min> <max> <gap>"   the ends of the track, and how far two thumbs keep from each other
//   input[data-rask-slider-thumb]          one for each value, in order, inside what is drawn for it

import {listen, near, own, page} from "../rask-owned.js";

const SLIDER = "[data-rask-slider]";
const THUMB = "input[data-rask-slider-thumb]";

/** Where `value` stands between `min` and `max`, 0 to 1. */
export function part(value: number, min: number, max: number): number {
    return max > min ? Math.max(0, Math.min(1, (value - min) / (max - min))) : 0;
}

/** `value` kept `gap` from its neighbours among `values`, `at` being its own place. */
export function kept(values: readonly number[], at: number, value: number, gap: number): number {
    const least = at > 0 ? values[at - 1] + gap : -Infinity;
    const most = at < values.length - 1 ? values[at + 1] - gap : Infinity;
    return Math.max(least, Math.min(most, value));
}

function thumbs(slider: Element): HTMLInputElement[] {
    return Array.prototype.slice.call(slider.querySelectorAll(THUMB));
}

function says(slider: Element): number[] {
    return (slider.getAttribute("data-rask-slider") || "").split(" ").map(Number);
}

function draw(slider: HTMLElement): void {
    const [min, max] = says(slider);
    const parts = thumbs(slider).map(function (thumb) { return part(Number(thumb.value), min, max); });
    own(slider, "style");
    slider.style.setProperty("--from", parts.length > 1 ? String(parts[0]) : "0");
    slider.style.setProperty("--to", String(parts[parts.length - 1] || 0));
    parts.forEach(function (at, i) { slider.style.setProperty("--at-" + i, String(at)); });
}

/** The place the pointer is at along the track, 0 to 1: the thumb's own middle is what it drags. */
function under(slider: Element, thumb: Element, e: PointerEvent): number {
    const track = slider.getBoundingClientRect();
    const size = thumb.getBoundingClientRect();
    if (slider.getAttribute("data-orientation") === "vertical") {
        return part(track.bottom - e.clientY - size.height / 2, 0, track.height - size.height);
    }
    const along = getComputedStyle(slider).direction === "rtl" ? track.right - e.clientX : e.clientX - track.left;
    return part(along - size.width / 2, 0, track.width - size.width);
}

if (page) {
    let held: {slider: HTMLElement; thumb: HTMLInputElement; from: string} | null = null;

    const drag = function (e: PointerEvent): void {
        const {slider, thumb} = held!;
        const [min, max] = says(slider);
        const before = thumb.value;
        thumb.value = String(min + under(slider, thumb.parentElement!, e) * (max - min));
        if (thumb.value !== before) {
            thumb.dispatchEvent(new Event("input", {bubbles: true}));
        }
    };
    listen("pointerdown", function (e) {
        const slider = near(e.target, SLIDER);
        const all = slider ? thumbs(slider).filter(function (thumb) { return !thumb.disabled; }) : [];
        if (!slider || !all.length || e.button !== 0) {
            return;
        }
        const [min, max] = says(slider);
        const at = min + under(slider, all[0].parentElement!, e) * (max - min);
        // Of two as near, the one the reader can still move that way.
        const thumb = all.reduce(function (best, each) {
            const [a, b] = [Math.abs(Number(best.value) - at), Math.abs(Number(each.value) - at)];
            return b < a || (b === a && at > Number(each.value)) ? each : best;
        });
        e.preventDefault(); // no text is selected on the way
        held = {slider, thumb, from: thumb.value};
        thumb.focus({preventScroll: true});
        slider.setPointerCapture(e.pointerId);
        drag(e);
    }, true);
    listen("pointermove", function (e) {
        if (held) {
            drag(e);
        }
    }, true);
    const drop = function (): void {
        const was = held;
        held = null;
        if (was && was.thumb.value !== was.from) {
            was.thumb.dispatchEvent(new Event("change", {bubbles: true}));
        }
    };
    listen("pointerup", drop, true);
    listen("pointercancel", drop, true);

    // On the way down, so the page's own listener reads the value the thumb was kept at.
    const hear = function (e: Event): void {
        const thumb = near(e.target, THUMB) as HTMLInputElement | null;
        const slider = thumb && thumb.closest<HTMLElement>(SLIDER);
        if (!thumb || !slider) {
            return;
        }
        const all = thumbs(slider);
        const value = kept(all.map(function (each) { return Number(each.value); }), all.indexOf(thumb), Number(thumb.value), says(slider)[2] || 0);
        if (Number(thumb.value) !== value) {
            thumb.value = String(value);
        }
        draw(slider);
    };
    listen("input", hear, true);
    listen("change", hear, true);

    // The page moved a thumb: another value or other ends.
    if (typeof MutationObserver === "function") {
        new MutationObserver(function (records) {
            const moved = new Set<HTMLElement>();
            for (const record of records) {
                const slider = record.target instanceof Element ? record.target.closest<HTMLElement>(SLIDER) : null;
                if (slider) {
                    moved.add(slider);
                }
            }
            // The runtime writes the attribute, then the property the thumb is read by.
            if (moved.size) {
                requestAnimationFrame(function () { moved.forEach(draw); });
            }
        }).observe(page.documentElement, {subtree: true, attributes: true, attributeFilter: ["value", "data-rask-slider"]});
    }
}
