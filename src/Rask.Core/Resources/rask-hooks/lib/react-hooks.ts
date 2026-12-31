// What a hook of React's asks of React, for behaviour shadcn wrote as one: message-scroller.ts beside this is theirs, as it stands.
// Each element here has a hook of its own; `render` runs it again with what the page says now, and `settle` runs the effects whose
// reasons changed, in the order they stand, each after its own earlier one is undone.

type Effect = () => void | (() => void);

interface Slot {value: unknown; deps?: unknown[]; undo?: void | (() => void)}

export interface Hook<P, T> {render(props: P): T; settle(): void; stop(): void}

let slots: Slot[] = [];
let waiting: {slot: Slot; effect: Effect}[] = [];
let at = 0;

function slot(): Slot { return slots[at] || (slots[at] = {value: undefined}); }

function isSame(slot: Slot, deps?: unknown[]): boolean {
    const before = slot.deps;
    return !!before && !!deps && before.length === deps.length && deps.every(function (d, i) { return Object.is(d, before[i]); });
}

function useMemo<T>(make: () => T, deps?: unknown[]): T {
    const kept = slot();
    at++;
    if (!isSame(kept, deps)) {
        kept.value = make();
        kept.deps = deps;
    }
    return kept.value as T;
}

function useEffect(effect: Effect, deps?: unknown[]): void {
    const kept = slot();
    at++;
    if (!isSame(kept, deps)) {
        kept.deps = deps;
        waiting.push({slot: kept, effect});
    }
}

export const React = {
    useRef<T>(value: T): {current: T} { return useMemo(function () { return {current: value}; }, []); },
    useCallback<T>(callback: T, deps?: unknown[]): T { return useMemo(function () { return callback; }, deps); },
    useMemo,
    useEffect,
    useLayoutEffect: useEffect,
};

export function hookOf<P, T>(hook: (props: P) => T): Hook<P, T> {
    const own: Slot[] = [];
    let mine: typeof waiting = [];
    return {
        render(props) {
            slots = own;
            waiting = mine;
            at = 0;
            return hook(props);
        },
        settle() {
            const now = mine;
            mine = [];
            now.forEach(function (one) {
                if (one.slot.undo) one.slot.undo();
                one.slot.undo = one.effect();
            });
        },
        stop() { own.forEach(function (one) { if (one.undo) one.undo(); }); },
    };
}
