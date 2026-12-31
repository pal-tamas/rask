// What a component of React's asks of React, for parts shadcn wrote as components with a state of their own. The page has drawn their
// elements already; here each element is given its component, which says again, as anything changes, what stands on that element.
// `parts` runs them: a component reads its props off its element (`said`), its contexts off the elements around it, and what it returns
// is one element with its props, which are written onto the one that is there. Children are the page's, but for words alone.

import {own} from "../../rask-owned.js";
import {Hook, hookOf, React as Hooks} from "./react-hooks.js";

type Props = {[name: string]: any};

interface Drawn {type: unknown; props: Props}

interface Context {otherwise: unknown; Provider: Context}

interface Place {
    el: HTMLElement;
    above: Place | null;
    hook: Hook<Props, Drawn>;
    gives: Map<unknown, unknown>;
    hears: Map<string, (e: Event) => void>;
    names: Set<string>;
    ref: unknown;
}

/** What a part is made of: its component, and the props its element says. */
export type Said = (el: HTMLElement) => {component: (props: Props) => unknown; props: Props} | null;

export interface Parts {
    /** The page drew something, or said something else of a part: each is asked again. */
    again(): void;
    stop(): void;
}

let here: Place | null = null;
let changed = function (): void { /* nothing runs */ };
let ids = 0;

export const React = {
    ...Hooks,
    useState<T>(first: T | (() => T)): [T, (next: T | ((was: T) => T)) => void] {
        const again = changed;
        const kept = Hooks.useMemo(function () {
            const state = {
                now: typeof first === "function" ? (first as () => T)() : first,
                set(next: T | ((was: T) => T)): void {
                    const now = typeof next === "function" ? (next as (was: T) => T)(state.now) : next;
                    if (!Object.is(now, state.now)) {
                        state.now = now;
                        again();
                    }
                },
            };
            return state;
        }, []);
        return [kept.now, kept.set];
    },
    useId(): string { return Hooks.useMemo(function () { return "rask-part-" + ++ids; }, []); },
    createContext(otherwise: unknown): Context {
        const context = {otherwise} as Context;
        context.Provider = context;
        return context;
    },
    useContext(context: Context): unknown {
        for (let place = here && here.above; place; place = place.above) if (place.gives.has(context)) return place.gives.get(context);
        return context.otherwise;
    },
    createElement(type: unknown, props: Props | null, ...children: unknown[]): Drawn {
        return {type, props: children.length ? {...props, children: children[0]} : {...props}};
    },
    isValidElement(what: unknown): boolean { return !!what && typeof what === "object" && "type" in what; },
    cloneElement(element: Drawn, props: Props): Drawn { return {type: element.type, props: {...element.props, ...props}}; },
};

// What a component may have said of its element on the page's first drawing, which is then the component's to take back.
const DRAWN = ["hidden", "inert", "disabled", "name", "required", "form", "role", "tabindex", "aria-hidden", "aria-invalid", "aria-keyshortcuts", "aria-describedby", "aria-valuemin", "aria-valuemax", "aria-valuenow", "aria-valuetext"];
const NAMED: {[prop: string]: string} = {tabIndex: "tabindex", noValidate: "novalidate"};
// Written once, by the page, or no attribute.
const LEFT = new Set(["children", "className", "style", "ref", "key", "defaultValue", "defaultChecked"]);

function heardAs(el: Element, prop: string): string {
    if (prop !== "onChange") return prop.slice(2).toLowerCase();
    return el instanceof HTMLInputElement && el.type !== "checkbox" && el.type !== "radio" ? "input" : "change";
}

export function parts(root: HTMLElement, selector: string, said: Said): Parts {
    let places: Place[] = [];
    let busy = false;
    let dirty = false;

    const change = function (): void {
        dirty = true;
        if (!busy) queueMicrotask(settle);
    };

    function write(place: Place, props: Props): void {
        const el = place.el;
        const names = new Set<string>();
        for (const prop of Object.keys(props)) {
            const value = props[prop];
            if (/^on[A-Z]/.test(prop)) {
                if (typeof value !== "function") continue;
                const type = heardAs(el, prop);
                if (!place.hears.has(type)) {
                    el.addEventListener(type, function (e) {
                        const within = busy; // a press a handler makes is part of that handler's turn
                        busy = true;
                        try {
                            // React's own event, whose browser's is `nativeEvent`: here they are one.
                            place.hears.get(type)!(Object.assign(e, {nativeEvent: e}));
                        } finally {
                            busy = within;
                        }
                        if (!within) settle();
                    });
                }
                place.hears.set(type, value);
            } else if (prop === "children") {
                if (typeof value === "string" && el.textContent !== value) el.textContent = value;
            } else if (prop === "checked" || prop === "value" && el instanceof HTMLInputElement && el.type !== "checkbox" && el.type !== "radio") {
                if (value !== undefined && (el as Props)[prop] !== value) (el as Props)[prop] = value;
            } else if (!LEFT.has(prop) && value !== undefined && value !== null) {
                const name = NAMED[prop] || prop;
                const words = /^(?:aria|data)-/.test(name);
                if (value === false && !words) continue;
                names.add(name);
                own(el, name);
                const written = value === true && !words ? "" : String(value);
                if (el.getAttribute(name) !== written) el.setAttribute(name, written);
            }
        }
        place.names.forEach(function (name) {
            if (!names.has(name)) {
                own(el, name);
                el.removeAttribute(name);
            }
        });
        place.names = names;
        if (!place.ref && typeof props.ref === "function") {
            place.ref = props.ref;
            props.ref(el);
        }
    }

    function draw(place: Place): void {
        const {component, props} = said(place.el)!;
        here = place;
        let drawn = place.hook.render({...props, component} as Props);
        here = null;
        while (typeof drawn.type !== "string") {
            place.gives.set(drawn.type, drawn.props.value);
            drawn = drawn.props.children;
        }
        write(place, drawn.props);
    }

    // Those that are gone, and those that are new, in the order they stand on the page.
    function adopt(): void {
        const known = new Map(places.map(function (place) { return [place.el, place]; }));
        const before = places;
        places = [];
        [root].concat(Array.from(root.querySelectorAll<HTMLElement>(selector))).forEach(function (el) {
            if (!said(el)) return;
            const above = places.filter(function (place) { return place.el !== el && place.el.contains(el); }).pop() || null;
            const place = known.get(el) || {
                el, above, gives: new Map(), hears: new Map(), names: new Set(DRAWN.concat(Array.from(el.attributes, function (a) { return a.name; }).filter(isState))), ref: null,
                hook: hookOf(function ({component, ...props}: Props) { return component(props); }),
            };
            place.above = above;
            places.push(place);
        });
        before.forEach(function (place) { if (places.indexOf(place) < 0) leave(place); });
    }

    // Of the page's own `data-*` the drawn state alone is a component's.
    function isState(name: string): boolean {
        return /^data-(?:active|invalid|multiple|required|status|disabled|checked|unchecked|filled|empty|shortcut|visible|hidden|current|first|last|total|type)$/.test(name);
    }

    function leave(place: Place): void {
        place.hook.stop();
        if (typeof place.ref === "function") place.ref(null);
    }

    function settle(): void {
        if (busy || !root.isConnected) return;
        busy = true;
        const told = changed;
        changed = change;
        try {
            let turns = 0;
            do {
                if (++turns > 50) throw new Error("The parts of a page never come to rest.");
                dirty = false;
                places.forEach(draw);
                // As React does: a part's effects after those of the parts in it.
                const run = function (above: Place | null): void {
                    places.forEach(function (place) {
                        if (place.above === above) {
                            run(place);
                            place.hook.settle();
                        }
                    });
                };
                run(null);
            } while (dirty);
        } finally {
            changed = told;
            busy = false;
        }
    }

    adopt();
    settle();
    return {
        again() { adopt(); settle(); },
        stop() { places.forEach(leave); places = []; },
    };
}
