// The runtime's half of what only a developer sees: the error panel and the hot-reload pill themselves are a script of their
// own (rask-hooks/alone/dev.ts), and a page in production asks for nothing and waits for nothing.
//
// Two gates: the server sends `devError` and `hotReload` in development only (DevErrorInfo.From), and the document says it is in
// development, which the Server stamps per request and WASM at boot.

import {seam} from "./rask-owned.js";

function isDev(): boolean {
    return !!document.body && document.body.hasAttribute("data-rask-dev");
}

function dev(use: (dev: RaskDev) => void, without?: () => void): void {
    const coming = isDev() && seam.alone ? seam.alone("dev") : null;
    if (coming) {
        coming.then(function () { use(window.__raskDev!); }, without || function () {});
    } else if (without) {
        without();
    }
}

/** Fetches it ahead: a build that breaks takes the server away, and with it the script that says so. */
export function readyDev(): void {
    dev(function () {});
}

/** Shows (or replaces) the panel from its server-rendered markup: the payload's devError. */
export function showDevError(html: unknown): void {
    if (typeof html === "string" && html) dev(function (it) { it.error(html); });
}

/** Says that a hot reload was applied. */
export function showHotReloadPill(): void {
    dev(function (it) { it.pill(); });
}

/**
 * A dropped connection may be a build that broke: polls the build's status while it is (`onFailed`), and `onResolved` once it is
 * not. With no status URL on the page, which is every page in production, there is nothing to ask, and that is the answer.
 */
export function pollDevStatus(onFailed: () => void, onResolved: () => void): void {
    const url = isDev() && document.body.getAttribute("data-rask-dev-status");
    if (url) {
        dev(function (it) { it.poll(url, onFailed, onResolved); }, onResolved);
    } else {
        Promise.resolve().then(onResolved);
    }
}
