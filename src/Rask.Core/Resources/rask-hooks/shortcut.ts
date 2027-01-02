// An element with data-rask-shortcut="mod+k" is CLICKED when that combination is pressed anywhere on the page, so
// whatever its click does (open a dialog through its invoker command, run its handler, follow its link) is what the
// shortcut does, and nothing is wired twice. `mod` is ⌘ on a Mac and Ctrl elsewhere; ctrl, alt, shift and meta are
// themselves. Case-insensitive, one key.
//
// A shortcut with no modifier does not fire while the reader is typing in a field, where the key is a character they
// meant. A disabled element is never pressed. The first matching element on the page wins, and the browser's own
// handling of the combination is prevented only when one did.

import {listen, page} from "../rask-owned.js";

const SHORTCUT = "data-rask-shortcut";

function matches(spec: string, e: KeyboardEvent): boolean {
    const mac = /Mac|iPhone|iPad|iPod/.test(navigator.platform || navigator.userAgent);
    const parts = spec.toLowerCase().split("+").map(function (part) {
        const name = part.trim();
        return name === "mod" ? (mac ? "meta" : "ctrl") : name;
    });
    const held: {[name: string]: boolean} = {ctrl: e.ctrlKey, meta: e.metaKey, alt: e.altKey, shift: e.shiftKey};
    return parts.pop() === e.key.toLowerCase()
        && parts.every(function (name) { return name in held; })
        && Object.keys(held).every(function (name) { return held[name] === parts.includes(name); });
}

function typing(target: EventTarget | null): boolean {
    return target instanceof HTMLElement && (target.isContentEditable || /^(INPUT|TEXTAREA|SELECT)$/.test(target.tagName));
}

listen("keydown", function (e) {
    if (e.repeat || !e.key) return;
    const plain = !e.ctrlKey && !e.metaKey && !e.altKey;
    for (const el of page!.querySelectorAll<HTMLElement>("[" + SHORTCUT + "]")) {
        if (!matches(el.getAttribute(SHORTCUT) || "", e)) continue;
        if ((plain && typing(e.target)) || el.hasAttribute("disabled")) return;
        e.preventDefault();
        el.click();
        return;
    }
});
