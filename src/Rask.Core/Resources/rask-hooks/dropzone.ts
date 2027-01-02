// An area files are dropped on says so while they are over it (data-rask-dropzone): `data-dragging`, which it styles
// itself from. `:hover` does not follow a drag in every engine, and there is no pseudo-class for one at all.
//
// Counted, because dragenter and dragleave fire for every child crossed on the way in and out — the icon, the heading,
// the input on top — and a plain toggle would flicker off the moment the pointer crossed one. A drop or the end of a
// drag clears everything, which also rescues a count an engine got wrong.
//
// Files only: dragging a row of a sortable list across a drop area is not an offer to upload it.

import {listen, near, own} from "../rask-owned.js";

const MARK = "data-dragging";
const depth = new Map<Element, number>();

function zoneOf(e: DragEvent): Element | null {
    return e.dataTransfer?.types.includes("Files") ? near(e.target, "[data-rask-dropzone]") : null;
}

function cross(zone: Element | null, by: number): void {
    if (!zone) return;
    const count = (depth.get(zone) || 0) + by;
    if (count > 0) {
        depth.set(zone, count);
        own(zone, MARK);
        zone.setAttribute(MARK, "");
    } else if (depth.delete(zone)) {
        zone.removeAttribute(MARK);
    }
}

function clear(): void {
    depth.forEach(function (_, zone) { zone.removeAttribute(MARK); });
    depth.clear();
}

listen("dragenter", function (e) { cross(zoneOf(e), 1); }, true);
listen("dragleave", function (e) { cross(zoneOf(e), -1); }, true);
listen("drop", clear, true);
listen("dragend", clear, true);
