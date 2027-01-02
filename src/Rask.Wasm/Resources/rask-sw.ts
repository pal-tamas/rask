// Rask default service worker (WASM) — the one SW a Rask WASM PWA needs. It does two jobs:
//   1. Offline app shell: a network-first runtime cache (fresh when online, cached when offline),
//      with navigations falling back to the cached page shell so deep links work offline. The shell
//      only — never a response marked no-store/private, and data only when the server says `public`.
//      Files named by their content hash are served cache-first instead.
//   2. Web Push: shows the pushed notification and focuses/opens a window on click (MDN's PushManager subscribed) —
//      shared with the Server SW via the imported rask-sw-shared handlers.
//
// Registered by the page shell (see the WASM templates' / example's index.html), so an app reaches it with
// `await Navigator.ServiceWorker.Ready`. Bring your own SW by registering yours there instead.

// See the note in rask-sw-shared.ts: the webworker lib types `self` as the generic WorkerGlobalScope.
declare const self: ServiceWorkerGlobalScope & typeof globalThis;

// Replaces the @@RASK_SW@@ splice marker — imported for its side effects, which register the push
// and notificationclick listeners.
import "../../Rask.Core/Resources/rask-sw-shared.js";
import { HOOKS } from "../../Rask.Core/Resources/rask-hook-table.js";
import { keptOffline, RASK_CACHE } from "./rask-offline-cache.js";

self.addEventListener("install", () => self.skipWaiting());
self.addEventListener("activate", (event) => event.waitUntil(self.clients.claim()));

// A URL whose bytes can never change, so the cached copy is as good as the network's:
//   - /_rask/a/{hash}.css|js — a scoped-asset bundle, named by ScopedAssetBundle.IsContentHash's 12 hex;
//   - _framework/name.{fingerprint}.ext — the .NET SDK's fingerprint, 10 lowercase base-36 characters.
// Matched on the path's tail, so an app under a sub-path qualifies too. Deliberately strict, because a
// false positive is a stale app for ever: the fingerprint must carry a digit, which costs the odd
// all-letter one (about 4%) a round trip and keeps `_framework/my.extensions.wasm` out.
const RASK_SCOPED_ASSET = /\/_rask\/a\/[0-9a-f]{12}\.(?:css|js)$/;
const RASK_FINGERPRINTED = /\/_framework\/(?:[^/]+\/)*[^/]+\.(?=[a-z]*[0-9])[a-z0-9]{10}\.[A-Za-z0-9]+$/;

const raskIsContentAddressed = (pathname: string): boolean =>
    RASK_SCOPED_ASSET.test(pathname) || RASK_FINGERPRINTED.test(pathname);

// Every answer leaves the worker as a body the BROWSER holds. The browser may end a worker whenever it likes, and
// a body that streams out through the worker ends with it: the page's request fails with net::ERR_ABORTED and no
// response at all. The runtime's own modules are imports nothing retries, so one such cut left a prerendered page
// that never woke up (CI run 49980611037: dotnet.runtime.js, served from this cache, cut as the worker stopped).
// A Blob is handed over whole; once respondWith has it, the worker's end cannot touch it, and an end before that
// sends the request to the network instead. A cached body becomes a Blob without being read; a network one is
// read here first, which is what a whole-file asset costs anyway.
//
// Passed through as they are: what has no body to cut (204, 304 — and a Response cannot be built with one), an
// opaque answer the worker cannot read, and a redirected one, whose final URL a rebuilt Response would lose.
const raskHeldByBrowser = async (res: Response): Promise<Response> => {
    if (res.body === null || res.type === "opaque" || res.type === "opaqueredirect" || res.redirected) {
        return res;
    }
    return new Response(await res.blob(), {status: res.status, statusText: res.statusText, headers: res.headers});
};

// The behaviour hooks are a script per component beside rask-hooks.js, each loaded where that component is first drawn —
// which may be on a page opened offline. So a rask-hooks.js the cache does not hold yet, or holds an older copy of,
// brings the others with it.
const RASK_HOOKS = /\/rask-hooks\.js$/;

const raskKeepHooks = async (cache: Cache, req: Request, res: Response): Promise<void> => {
    const before = await cache.match(req);
    await cache.put(req, res);
    const version = res.headers.get("ETag");
    if (before && version && before.headers.get("ETag") === version) {
        return;
    }
    await Promise.all(Object.keys(HOOKS).filter(Boolean).map(async (name) => {
        const url = req.url.replace(/\.js$/, `/${name}.js`);
        const beside = await fetch(url);
        if (beside.ok) {
            await cache.put(url, beside);
        }
    }));
};

// On a prerendered site every index.html is a page, and the empty shell any address boots from is published beside them as
// 404.html (WasmPrerender), which no visit asks for. So a page that was prerendered brings it along: offline, an address
// never seen before then draws itself, not the home page. Asked again with each such page, so it stays the shell of the
// scripts kept with it.
const RASK_SHELL = "404.html";

const raskKeepShell = async (cache: Cache, page: Response): Promise<void> => {
    if (!(await page.text()).includes("data-rask-prerendered")) {
        return;
    }
    const shell = await fetch(RASK_SHELL);
    if (shell.ok) {
        await cache.put(RASK_SHELL, shell);
    }
};

const raskFetchAndStore = async (cache: Cache, event: FetchEvent): Promise<Response> => {
    const req = event.request;
    const res = await fetch(req);
    if (res && keptOffline(req, res)) {
        if (req.mode === "navigate") {
            event.waitUntil(raskKeepShell(cache, res.clone()).catch(() => undefined));
        }
        if (RASK_HOOKS.test(new URL(req.url).pathname)) {
            // The page does not wait for them; one that cannot be fetched is left for its own request.
            event.waitUntil(raskKeepHooks(cache, req, res.clone()).catch(() => undefined));
        } else {
            cache.put(req, res.clone());
        }
    }
    return res;
};

// Cache-first for content-addressed files — a repeat visit must not download the runtime again —
// and network-first with cache fallback for everything else.
const raskAnswer = async (event: FetchEvent, url: URL): Promise<Response> => {
    const req = event.request;
    const cache = await caches.open(RASK_CACHE);
    if (raskIsContentAddressed(url.pathname)) {
        return await cache.match(req) || raskFetchAndStore(cache, event);
    }

    try {
        return await raskFetchAndStore(cache, event);
    } catch (err) {
        const cached = await cache.match(req);
        if (cached) {
            return cached;
        }
        // Offline navigation: fall back to the cached app shell so client-side routes render.
        if (req.mode === "navigate") {
            const shell = await cache.match(RASK_SHELL) || await cache.match("index.html") || await cache.match("./");
            if (shell) {
                return shell;
            }
        }
        throw err;
    }
};

// Only same-origin GETs are considered, and of those only the app shell is kept (see keptOffline);
// cross-origin and non-GET requests pass straight through.
self.addEventListener("fetch", (event) => {
    const req = event.request;
    const url = new URL(req.url);
    if (req.method !== "GET" || url.origin !== self.location.origin) {
        return;
    }

    event.respondWith(raskAnswer(event, url).then(raskHeldByBrowser));
});

export {};
