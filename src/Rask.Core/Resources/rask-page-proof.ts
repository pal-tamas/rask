// The proof an inside API asks for, added to every same-origin fetch to one — so the app's own script, Rask's accounts
// client and anything else calling `fetch("/api/…")` from the page needs no line of its own.
//
// An address with an `api` segment is an API; one under /external/ answers anyone, every other answers only the app's
// own page: a request from this origin that echoes the page cookie the server handed the page in the `rask-page`
// header. Only script running on this origin can read the cookie, so the echo is what another site cannot forge.
// Imported for its side effect; installs once however many bundles import it.

const HEADER = "rask-page";

/** The page cookie the server handed this page, which the page echoes as its proof; null before it has one. */
export function pageCookie(): string | null {
    let plain: string | null = null;
    for (const part of document.cookie.split(";")) {
        const pair = part.trim();
        if (pair.startsWith("__Host-rask-page=")) return pair.substring("__Host-rask-page=".length);
        if (pair.startsWith("rask-page=")) plain = pair.substring("rask-page=".length);
    }

    return plain;
}

function isInsideApi(url: URL): boolean {
    const segments = url.pathname.split("/").filter(s => s.length > 0).map(s => s.toLowerCase());
    return segments.includes("api") && segments[0] !== "external";
}

const proofWindow = globalThis as typeof globalThis & { __raskPageProof?: boolean };

if (typeof document !== "undefined" && typeof proofWindow.fetch === "function" && !proofWindow.__raskPageProof) {
    proofWindow.__raskPageProof = true;
    const original = proofWindow.fetch;
    proofWindow.fetch = (input: RequestInfo | URL, init?: RequestInit): Promise<Response> => {
        try {
            const raw = input instanceof Request ? input.url : String(input);
            const url = new URL(raw, location.href);
            const value = url.origin === location.origin && isInsideApi(url) ? pageCookie() : null;
            if (value) {
                const headers = new Headers(init?.headers ?? (input instanceof Request ? input.headers : undefined));
                if (!headers.has(HEADER)) headers.set(HEADER, value);
                init = {...init, headers};
            }
        } catch {
            // An address that does not parse is left to fetch, which says so itself.
        }

        return original.call(globalThis, input, init);
    };
}

