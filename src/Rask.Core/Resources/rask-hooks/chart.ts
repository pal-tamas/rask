// A chart that follows the pointer and the arrow keys, with no word from the server: recharts' own rules (3.8, MIT), over what
// src/Rask.Core/Charts drew.
//
// `data-rask-chart` on the box around the drawing is JSON (ChartHover.cs):
//   size   what the drawing is drawn for: the box may be another size until the page has drawn it again
//   box    where the marks stand: x, y, width, height. A tooltip stays in it
//   at     each row's place: along the axis, or, around a middle, its angle or how far out it is
//   down   the rows go down · round, radial: the middle and the two radii, and which of the two `at` is
//   tips   a point for each row, where the tooltip stands when no pointer says one; for shapes, always
//   start  the row that is meant until the pointer comes
//   moves  the elements that show the row (`data-rask-chart-part`): what each attribute is for every row
// `data-rask-chart-row` on a shape says which row it is: such a chart has no `at`.
// `data-rask-chart-tips` is the tooltip, and in it `data-rask-chart-tip="<row>"` what it says for each.
//
// The pointer goes before the keyboard, and the keyboard before `start`, which is over once a pointer has been there.
// Escape puts the tooltip away until another place is meant.

import {listen, near, own, page} from "../rask-owned.js";

interface Said {
    size: number[];
    box: number[];
    at?: number[];
    down?: boolean;
    round?: number[];
    radial?: boolean;
    tips?: number[][];
    start?: number;
    moves?: {[part: string]: {[attribute: string]: (string | null)[]}};
}

interface Place {row: number; x: number; y: number}

interface Held {pointer: Place | null; keys: number | null; reaches: boolean; hasBeen: boolean; away: string}

const CHART = "[data-rask-chart]";
const OFFSET = 10;

const held = new WeakMap<Element, Held>();
const read = new WeakMap<Element, {text: string; said: Said}>();

function saidOf(chart: Element): Said {
    const text = chart.getAttribute("data-rask-chart") || "{}";
    let known = read.get(chart);
    if (!known || known.text !== text) {
        read.set(chart, known = {text, said: JSON.parse(text) as Said});
    }
    return known.said;
}

function stateOf(chart: Element): Held {
    let state = held.get(chart);
    if (!state) {
        held.set(chart, state = {pointer: null, keys: null, reaches: false, hasBeen: false, away: ""});
    }
    return state;
}

/** The row whose place is nearest; of two as near, the earlier one. `turn` is how much brings a place back to itself. */
export function nearest(at: number[], place: number, turn = 0): number {
    let best = -1;
    let least = Infinity;
    for (let i = 0; i < at.length; i++) {
        let far = Math.abs(at[i] - place);
        if (turn) {
            far = Math.min(far % turn, turn - far % turn);
        }
        if (far < least - 1e-9) {
            least = far;
            best = i;
        }
    }
    return best;
}

/** Where a box of `size` stands beside `at`, kept between `from` and `from + room` (recharts' translate.ts). */
export function beside(at: number, size: number, from: number, room: number): number {
    const after = at + OFFSET;
    return Math.max(after + size > from + room ? at - size - OFFSET : after, from);
}

/** The place meant by a point of the drawing; null outside the marks. */
export function meant(said: Said, x: number, y: number): Place | null {
    const [left, top, width, height] = said.box;
    if (!said.at) {
        return null;
    }
    if (said.round) {
        const [cx, cy, inner, outer] = said.round;
        const radius = Math.hypot(x - cx, y - cy);
        if (radius < inner || radius > outer) {
            return null;
        }
        const angle = Math.atan2(cy - y, x - cx) * 180 / Math.PI;
        const row = said.radial ? nearest(said.at, radius) : nearest(said.at, angle, 360);
        const turned = (said.radial ? angle : said.at[row]) * Math.PI / 180;
        const out = said.radial ? said.at[row] : radius;
        return {row, x: cx + Math.cos(turned) * out, y: cy - Math.sin(turned) * out};
    }
    if (x < left || x > left + width || y < top || y > top + height) {
        return null;
    }
    const row = nearest(said.at, said.down ? y : x);
    return said.down ? {row, x, y: said.at[row]} : {row, x: said.at[row], y};
}

/** Where a row's tooltip stands when no pointer says it. */
function placeOf(said: Said, row: number): Place | null {
    const tip = said.tips && said.tips[row];
    if (tip) {
        return {row, x: tip[0], y: tip[1]};
    }
    const at = said.at && said.at[row];
    return at === undefined ? null : said.down ? {row, x: (said.box[0] + said.size[0]) / 2, y: at} : {row, x: at, y: (said.box[1] + said.size[1]) / 2};
}

function rowsOf(said: Said): number {
    return (said.at || said.tips || []).length;
}

/** Shows what is meant now. */
function draw(chart: Element): void {
    const said = saidOf(chart);
    const state = stateOf(chart);
    let place = state.pointer;
    if (!place && state.reaches && state.keys !== null) {
        place = placeOf(said, state.keys);
    }
    if (!place && !state.hasBeen && said.start !== undefined) {
        place = placeOf(said, said.start);
    }
    if (place && (place.row < 0 || place.row >= rowsOf(said))) {
        place = null;
    }

    for (const name in said.moves || {}) {
        const part = chart.querySelector("[data-rask-chart-part=\"" + name + "\"]");
        if (!part) {
            continue;
        }
        const sets = said.moves![name];
        let isThere = !!place;
        for (const attribute in sets) {
            const value = place ? sets[attribute][place.row] : null;
            if (value === null || value === undefined) {
                isThere = false;
            } else {
                own(part, attribute);
                part.setAttribute(attribute, value);
            }
        }
        own(part, "visibility");
        part.setAttribute("visibility", isThere ? "visible" : "hidden");
    }

    const box = chart.querySelector<HTMLElement>("[data-rask-chart-tips]");
    if (!box) {
        return;
    }
    const where = place ? place.row + " " + place.x + " " + place.y : "";
    if (state.away !== where) {
        state.away = "";
    }
    const wasThere = box.style.visibility === "visible";
    own(box, "style");
    if (!place || state.away) {
        box.style.visibility = "hidden";
        return;
    }
    let shown: Element | null = null;
    for (const tip of box.querySelectorAll("[data-rask-chart-tip]")) {
        const isMeant = tip.getAttribute("data-rask-chart-tip") === "" + place.row;
        own(tip, "hidden");
        tip.toggleAttribute("hidden", !isMeant);
        if (isMeant) {
            shown = tip;
        }
    }
    const frame = chart.getBoundingClientRect();
    const scaleX = frame.width / said.size[0] || 1;
    const scaleY = frame.height / said.size[1] || 1;
    // It is laid out while it is hidden, so it is as large as what it says now.
    const x = beside(place.x * scaleX, box.offsetWidth, said.box[0] * scaleX, said.box[2] * scaleX);
    const y = beside(place.y * scaleY, box.offsetHeight, said.box[1] * scaleY, said.box[3] * scaleY);
    box.style.transition = wasThere && !matchMedia("(prefers-reduced-motion: reduce)").matches ? "transform 400ms ease" : "";
    box.style.transform = "translate(" + x + "px, " + y + "px)";
    box.style.visibility = shown && shown.childElementCount > 0 ? "visible" : "hidden";
}

if (page) {
    const doc = page;
    let over: Element | null = null;

    const leave = function (): void {
        if (over) {
            stateOf(over).pointer = null;
            draw(over);
            over = null;
        }
    };

    listen("pointermove", function (e) {
        const chart = near(e.target, CHART);
        if (over && over !== chart) {
            leave();
        }
        if (!chart) {
            return;
        }
        const said = saidOf(chart);
        const state = stateOf(chart);
        let place: Place | null = null;
        if (said.at) {
            const frame = chart.getBoundingClientRect();
            place = meant(said, (e.clientX - frame.left) * said.size[0] / frame.width, (e.clientY - frame.top) * said.size[1] / frame.height);
        } else {
            const shape = near(e.target, "[data-rask-chart-row]");
            place = shape && placeOf(said, Number(shape.getAttribute("data-rask-chart-row")));
        }
        over = chart;
        state.pointer = place;
        state.hasBeen = state.hasBeen || !!place;
        draw(chart);
    }, {capture: true, passive: true});

    // The pointer left the window, or its last position is gone with the element it was over.
    listen("pointerout", function (e) {
        if (!(e as PointerEvent).relatedTarget) {
            leave();
        }
    }, {capture: true, passive: true});

    listen("focusin", function (e) {
        const chart = near(e.target, CHART);
        if (chart && near(e.target, "svg[tabindex]")) {
            const state = stateOf(chart);
            state.reaches = true;
            state.keys = state.keys === null ? 0 : state.keys;
            draw(chart);
        }
    });

    listen("focusout", function (e) {
        const chart = near(e.target, CHART);
        if (chart) {
            stateOf(chart).reaches = false;
            draw(chart);
        }
    });

    listen("keydown", function (e) {
        const key = (e as KeyboardEvent).key;
        if (key === "Escape") {
            for (const chart of doc.querySelectorAll(CHART)) {
                const state = stateOf(chart);
                const said = saidOf(chart);
                const place = state.pointer || (state.reaches && state.keys !== null ? placeOf(said, state.keys) : !state.hasBeen && said.start !== undefined ? placeOf(said, said.start) : null);
                state.away = place ? place.row + " " + place.x + " " + place.y : "";
                draw(chart);
            }
            return;
        }
        const chart = near(e.target, CHART);
        if (!chart || !near(e.target, "svg[tabindex]")) {
            return;
        }
        const state = stateOf(chart);
        if (key === "Enter") {
            state.reaches = !state.reaches;
        } else if (key === "ArrowRight" || key === "ArrowLeft") {
            const next = (state.keys === null ? 0 : state.keys) + (key === "ArrowRight" ? 1 : -1);
            if (next < 0 || next >= rowsOf(saidOf(chart))) {
                return;
            }
            state.keys = next;
            state.reaches = true;
        } else {
            return;
        }
        e.preventDefault();
        draw(chart);
    });

    // The page drew it, or drew it again: what is meant is shown in the new drawing.
    if (typeof MutationObserver === "function") {
        new MutationObserver(function (records) {
            const drawn = new Set<Element>();
            for (const record of records) {
                if (record.type === "attributes") {
                    drawn.add(record.target as Element);
                }
                record.addedNodes.forEach(function (n) {
                    if (n instanceof Element) {
                        if (n.matches(CHART)) drawn.add(n);
                        n.querySelectorAll(CHART).forEach(function (chart) { drawn.add(chart); });
                    }
                });
            }
            drawn.forEach(draw);
        }).observe(doc.documentElement, {subtree: true, childList: true, attributes: true, attributeFilter: ["data-rask-chart"]});
    }
    doc.querySelectorAll(CHART).forEach(draw);
}
