// Where the reader was on a page, for Back and Forward.
//
// The browser keeps a place for every entry of its history and sets it as it goes back, which is before the page
// stands there: what it scrolls is the page being left. On the way back from a page shorter than the place it could
// not go there at all, and the reader was at the top of the list again. On one long enough it did, and then the frame
// changed the height of something above, and its scroll anchoring moved the reader by the difference.
//
// So the place is Rask's own to keep. Each entry has a name in its state, a scroll writes the place under it, and a
// page come back to is held at its place from its first frame on: with the anchoring off, and again each time the
// page grows, for its rows may come a moment after it. It is let go once the page has been still for a while, and at
// once when the reader does something himself: where he goes then is his.
//
// The places outlive a reload (a deploy's) in sessionStorage. No DOM access at import.

const KEPT = "rask-places";
// How long a page that is at its place has to be still, and how long one that never gets there is waited for.
const STILL_MS = 1000;
const LONGEST_MS = 10000;
// Entries remembered: a tab's history holds fifty.
const MOST = 50;

type Place = [x: number, y: number];

const places = new Map<string, Place>();
let named = 0;

function nameOf(state: unknown): string | null {
    const name = (state as {rask?: unknown} | null)?.rask;
    return typeof name === "string" ? name : null;
}

/** The state of an entry Rask writes: the name it has, or a new one for a `fresh` entry. */
export function entryState(fresh: boolean): {rask: string} {
    return {rask: (fresh ? null : nameOf(history.state)) ?? Date.now().toString(36) + "." + (named++).toString(36)};
}

/** The page being come back to, from the press of Back until it is let go. */
let coming: {place: Place | undefined; drawn: () => void; letGo: () => void} | null = null;

function keep(): void {
    if (coming) return;
    // An entry the browser made itself, for a plain link to a #section, has no name yet.
    if (nameOf(history.state) === null) history.replaceState(Object.assign({}, history.state, entryState(true)), "");
    const name = nameOf(history.state)!;
    places.delete(name); // the newest last
    places.set(name, [scrollX, scrollY]);
    if (places.size > MOST) places.delete(places.keys().next().value!);
}

/** Starts keeping places. Each host calls it once, as it starts. */
export function keepPlaces(): void {
    try {
        for (const [name, place] of JSON.parse(sessionStorage.getItem(KEPT) || "[]") as [string, Place][]) places.set(name, place);
    } catch {
        // No storage, or not ours: the places of before are not known, and the browser does what it can.
    }
    addEventListener("scroll", keep, {passive: true});
    addEventListener("pagehide", () => {
        try {
            sessionStorage.setItem(KEPT, JSON.stringify([...places]));
        } catch {
            // Full, or not allowed: a place is not worth an error.
        }
    });
}

const ACTS = ["wheel", "touchstart", "mousedown", "keydown"];

/** Back or Forward was pressed, and its page is still to come. */
export function comingBack(): void {
    coming?.letGo();
    const place = places.get(nameOf(history.state) ?? "");
    const root = document.documentElement;
    const anchored = root.style.overflowAnchor;
    let still = 0;
    let longest = 0;
    let grows: ResizeObserver | null = null;

    const letGo = (): void => {
        for (const act of ACTS) removeEventListener(act, letGo, true);
        clearTimeout(still);
        clearTimeout(longest);
        grows?.disconnect();
        if (place) root.style.overflowAnchor = anchored;
        coming = null;
        keep();
    };
    const there = (): void => {
        if (!place) return;
        if (scrollX !== place[0] || scrollY !== place[1]) scrollTo({left: place[0], top: place[1], behavior: "instant"});
        clearTimeout(still);
        // At its place, give or take a pixel's fraction: the rest is for what is still to come above it.
        if (Math.abs(scrollY - place[1]) < 1) still = setTimeout(letGo, STILL_MS);
    };
    const drawn = (): void => {
        if (!place) return letGo();
        there();
        longest = setTimeout(letGo, LONGEST_MS);
        if (typeof ResizeObserver !== "function") return;
        grows = new ResizeObserver(there);
        grows.observe(document.body);
    };

    for (const act of ACTS) addEventListener(act, letGo, {capture: true, passive: true});
    if (place) root.style.overflowAnchor = "none";
    coming = {place, drawn, letGo};
}

/** The page come back to is on the page. */
export function cameBack(): void {
    coming?.drawn();
}

/** Another page is shown: the one that was being come back to is not. */
export function wentOn(): void {
    coming?.letGo();
}
