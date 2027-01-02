// Drives the BUILT src/Rask.Wasm/Browser/rask-sw.js on Jint with a stub `self`, `caches` and
// `fetch`, and reports — per request — what the worker answered with and how often it went to the
// network. Companion to ServiceWorkerCacheTests.cs.
//
// Arguments (ScriptFixture.Run):  <path-to-rask-sw.js>
//
// Each case runs against a fresh worker and a fresh cache, so no case can be answered by a response
// an earlier one stored.
import {args, readText, report} from "../../Rask.TestSupport/ScriptFixtures/fixture.js";

const workerPath = args[0];
if (!workerPath) {
    throw new Error("ServiceWorkerCacheFixture takes: <rask-sw.js path>");
}

const ORIGIN = "https://app.test";
const workerSource = readText(workerPath);

interface StubResponse {
    ok: boolean;
    body: string;
    status: number;
    statusText: string;
    type: string;
    redirected: boolean;
    /** Built by the worker from a Blob (see `held` below), rather than handed on as it came. */
    held: boolean;
    headers: {get(name: string): string | null};
    clone(): StubResponse;
    blob(): Promise<string>;
    text(): Promise<string>;
}

interface StubRequest {
    url: string;
    method: string;
    mode: string;
    destination: string;
}

interface Case {
    path: string;
    cached?: boolean;
    offline?: boolean;
    navigate?: boolean;
    /** The version (ETag) of what the network answers with, and of what the cache holds. */
    version?: string;
    cachedVersion?: string;
    /** A second cache entry, for the shell an offline navigation falls back to. */
    shell?: string;
    /** The shell of a prerendered site, under its own name beside `shell`. */
    neutral?: string;
    /** What the network answers a page with. */
    page?: string;
}

const response = (body: string, held = false, version: string | null = null): StubResponse => ({
    ok: true, body, status: 200, statusText: "OK", type: "basic", redirected: false, held,
    headers: {get: (name) => name === "ETag" ? version : null},
    clone: () => response(body, held, version),
    blob: async () => body,
    text: async () => body,
});

// The worker's `new Response(blob, init)`: what it answers with once the body is a Blob the browser holds.
function StubResponseCtor(this: unknown, body: string) {
    return response(body, true);
}

// What the browser would label the request: the worker keeps the shell by this (see keptOffline), and
// the runtime's own files, fetched by script, carry none.
const destinationOf = (path: string): string =>
    path.endsWith(".html") ? "document"
        : path.includes("/_framework/") ? ""
        : path.endsWith(".js") ? "script"
        : path.endsWith(".css") ? "style"
        : "";

async function run(c: Case) {
    const url = ORIGIN + c.path;
    const store = new Map<string, StubResponse>();
    if (c.cached) {
        store.set(url, response("cached", false, c.cachedVersion));
    }
    if (c.shell) {
        store.set(c.shell, response("shell"));
    }
    if (c.neutral) {
        store.set(c.neutral, response("neutral"));
    }

    const key = (req: StubRequest | string) => typeof req === "string" ? req : req.url;
    const cache = {
        match: async (req: StubRequest | string) => store.get(key(req)),
        put: async (req: StubRequest | string, res: StubResponse) => void store.set(key(req), res),
    };

    let fetches = 0;
    const fetchStub = async (asked: StubRequest | string): Promise<StubResponse> => {
        fetches++;
        if (c.offline) {
            throw new TypeError("Failed to fetch");
        }
        return response(c.page && asked !== "404.html" ? c.page : "network", false, c.version);
    };

    const listeners = new Map<string, (event: unknown) => void>();
    const self = {
        location: {origin: ORIGIN},
        clients: {claim: async () => undefined, matchAll: async () => []},
        skipWaiting: async () => undefined,
        addEventListener: (type: string, listener: (event: unknown) => void) => void listeners.set(type, listener),
    };

    // The bundle is an IIFE that reads its three globals by bare name; handing them in as parameters
    // keeps one case's stubs out of the next one's.
    new Function("self", "caches", "fetch", "Response", workerSource)(self, {open: async () => cache}, fetchStub, StubResponseCtor);

    const answers: Promise<StubResponse>[] = [];
    const later: Promise<unknown>[] = [];
    listeners.get("fetch")!({
        request: {url, method: "GET", mode: c.navigate ? "navigate" : "cors", destination: destinationOf(c.path)},
        respondWith: (promise: Promise<StubResponse>) => void answers.push(promise),
        waitUntil: (promise: Promise<unknown>) => void later.push(promise),
    });

    const answer = answers.length === 0 ? null : await answers[0].then((res) => res, () => null);
    await Promise.all(later);
    const served = answers.length === 0 ? "passed-through" : answer?.body ?? "failed";

    return {served, fetches, shell: store.get("404.html")?.body ?? null, stored: store.get(url)?.body ?? null, held: answer?.held ?? false,
        beside: [...store.keys()].filter((entry) => entry.includes("/rask-hooks/")).map((entry) => entry.slice(ORIGIN.length))};
}

const cases: Record<string, Case> = {
    frameworkCached: {path: "/_framework/Rask.Core.01r1zg2jrm.wasm", cached: true},
    frameworkUncached: {path: "/_framework/dotnet.native.nxw7lo0lh5.wasm"},
    frameworkUnderPathBase: {path: "/apps/shop/_framework/dotnet.runtime.zbexyp8zrs.js", cached: true},
    scopedAssetCached: {path: "/_rask/a/155e969457bd.js", cached: true},
    scopedAssetUnderPathBase: {path: "/apps/shop/_rask/a/3a2c681ce606.css", cached: true},

    indexHtml: {path: "/index.html", cached: true},
    mainJs: {path: "/main.js", cached: true},
    raskWasmJs: {path: "/rask.wasm.js", cached: true},
    serviceWorker: {path: "/rask-sw.js", cached: true},
    dotnetJsUnfingerprinted: {path: "/_framework/dotnet.js", cached: true},
    assemblyUnfingerprinted: {path: "/_framework/Foo.Extensions.wasm", cached: true},
    // Ten lowercase letters, exactly the fingerprint's length — the digit rule is what keeps it out.
    assemblyLowercaseTenLetters: {path: "/_framework/my.extensions.wasm", cached: true},
    fingerprintOutsideFramework: {path: "/css/site.01r1zg2jrm.css", cached: true},
    scopedAssetWrongHashLength: {path: "/_rask/a/155e9694.js", cached: true},
    scopedAssetSourceMap: {path: "/_rask/a/155e969457bd.js.map", cached: true},

    hooksFirstSeen: {path: "/apps/shop/rask-hooks.js", version: "b"},
    hooksChanged: {path: "/rask-hooks.js", cached: true, cachedVersion: "a", version: "b"},
    hooksUnchanged: {path: "/rask-hooks.js", cached: true, cachedVersion: "b", version: "b"},

    offlineCached: {path: "/main.js", cached: true, offline: true},
    offlineNavigation: {path: "/orders/42", offline: true, navigate: true, shell: "index.html"},
    offlineNavigationOnPrerenderedSite: {path: "/orders/42", offline: true, navigate: true, shell: "index.html", neutral: "404.html"},
    prerenderedPage: {path: "/docs/", navigate: true, page: "<html data-rask-prerendered>"},
    plainPage: {path: "/orders", navigate: true, page: "<html>"},
    offlineUncached: {path: "/main.js", offline: true},
};

const results: Record<string, unknown> = {};
for (const [name, c] of Object.entries(cases)) {
    results[name] = await run(c);
}

report(results);
