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
// The places outlive a reload (a deploy's) in sessionStorage. No DOM access at import. Every page downloads this.

const KEPT = "rask-places";
// How long a page that is at its place has to be still, and how long one that never gets there is waited for.
const STILL_MS = 1000;
const LONGEST_MS = 10000;

let places: {[entry: string]: ScrollToOptions} = {};

function entry(): string {
    return history.state?.raskEntry;
}

/** The state of an entry Rask writes: the name it has, or a new one for a `fresh` entry. */
export function entryState(fresh: boolean): {raskEntry: string} {
    return {raskEntry: !fresh && entry() || "" + Math.random()};
}

// The page being come back to, from the press of Back until it is let go.
let coming = false;
let place: ScrollToOptions | undefined;
let anchoring = "";
let until = 0;
let timer = 0;
let grows: ResizeObserver | undefined;

/** Starts keeping places. Each host calls it once, as it starts. */
export function keepPlaces(): void {
    try {
        places = JSON.parse(sessionStorage.getItem(KEPT)!) || places;
    } catch {
        // No storage: the places of before are not known, and the browser does what it can.
    }
    addEventListener("scroll", () => {
        if (coming) return;
        // An entry the browser made itself, for a plain link to a #section, has no name yet.
        if (!entry()) history.replaceState({...history.state, ...entryState(true)}, "");
        places[entry()] = {left: scrollX, top: scrollY, behavior: "instant"};
    }, {passive: true});
    addEventListener("pagehide", () => {
        try {
            sessionStorage.setItem(KEPT, JSON.stringify(places));
        } catch {
            // Full, or not allowed: a place is not worth an error.
        }
    });
    for (const act of ["wheel", "touchstart", "mousedown", "keydown"]) addEventListener(act, letGo, {capture: true, passive: true});
}

/** The page come back to is the reader's again: he acted himself, it has settled, or another one is shown. */
export function letGo(): void {
    if (!coming) return;
    coming = false;
    clearTimeout(timer);
    grows?.disconnect();
    if (place) document.documentElement.style.overflowAnchor = anchoring;
}

/** Back or Forward was pressed, and its page is still to come. */
export function comingBack(): void {
    letGo();
    coming = true;
    place = places[entry()];
    if (place) {
        const {style} = document.documentElement;
        anchoring = style.overflowAnchor;
        style.overflowAnchor = "none";
    }
}

function hold(): void {
    scrollTo(place);
    clearTimeout(timer);
    // At its place, give or take a pixel's fraction: the rest is for what is still to come above it.
    timer = window.setTimeout(letGo, Math.min(Math.abs(scrollY - place!.top!) < 1 ? STILL_MS : LONGEST_MS, until - Date.now()));
}

/** The page come back to is on the page. */
export function cameBack(): void {
    if (!coming) return;
    if (!place) return letGo();
    until = Date.now() + LONGEST_MS;
    hold();
    grows = new ResizeObserver(hold);
    grows.observe(document.body);
}
