// WASM-only framework Web-API helpers, spliced into rask.wasm.js ONLY (by the RASK_WASM_API marker).
// These back APIs that can't work on the Server transport, so they must not ship in the Server
// client (rask.js) — keeping the Core shared rask-api.js / rask-pwa.js to genuinely-shared helpers only.
//
// Push, notifications, the badge and the wake lock are MDN's own, from Rask.Web; the install prompt is kept from boot
// by Rask.Web's patches in the shared runtime (Rask.Core/Resources/rask-web-patches.ts). Only the manifest injector
// (page-side boot behaviour WASM provides) stays here.

import { RASK_CACHE } from "./rask-offline-cache.js";

// The offline cache, emptied when the visitor signs out (WasmAuthSignIn / BrowserAuth). Whatever the
// worker kept was kept for the person who was signed in. It fills again on the next online page load —
// sign-out itself navigates without one, so until then there is no offline shell (https://rask.sh/docs/guides/pwa/). `caches` is absent outside a secure context, where there is no worker and nothing to drop.
window.__raskOffline = window.__raskOffline || {
    clear: (): Promise<boolean> =>
        typeof caches === "undefined" ? Promise.resolve(false) : caches.delete(RASK_CACHE).catch(() => false),
};

// The endpoint of the push subscription this browser holds, or null — read at sign-out so the server lets go of the row
// (POST /_rask/push/release) and the next user to sign in claims it. getRegistrations, never `ready`: on a page with no
// worker `ready` never settles, and sign-out would wait on it.
window.__raskPush = window.__raskPush || {
    endpoint: async (): Promise<string | null> => {
        if (!("serviceWorker" in navigator)) return null;
        try {
            for (const registration of await navigator.serviceWorker.getRegistrations()) {
                const subscription = await registration.pushManager?.getSubscription();
                if (subscription) return subscription.endpoint;
            }
        } catch {
            // No push here, or the browser refused: nothing to hand back.
        }
        return null;
    },
};

// PWA web app manifest (driven by WasmHostBuilder.UseManifest / WebAppManifest). Applied at boot:
// relative URLs are made absolute (against <base href>, so sub-path deploys stay correct), then the
// manifest is injected as a data: URL <link rel="manifest"> plus, when the page declares none, a
// <meta name="theme-color">. These sit beside the shell's own <base>/<link rel=icon> and aren't touched
// by the render head morph.
window.__raskPwa = window.__raskPwa || {
    applyManifest: (json: string) => {
        let m: RaskManifest;
        try {
            m = JSON.parse(json) as RaskManifest;
        } catch {
            return;
        }
        const abs = (u: string) => {
            try {
                return new URL(u, document.baseURI).href;
            } catch {
                return u;
            }
        };
        const absIcons = (icons: { src?: string }[] | undefined) => {
            if (!Array.isArray(icons)) return;
            for (let i = 0; i < icons.length; i++) {
                const src = icons[i] && icons[i].src;
                if (src) icons[i].src = abs(src);
            }
        };
        if (m.start_url) m.start_url = abs(m.start_url);
        if (m.scope) m.scope = abs(m.scope);
        absIcons(m.icons);
        absIcons(m.screenshots);
        if (Array.isArray(m.shortcuts)) {
            for (let i = 0; i < m.shortcuts.length; i++) {
                const s = m.shortcuts[i];
                if (s && s.url) s.url = abs(s.url);
                if (s) absIcons(s.icons);
            }
        }
        if (m.share_target && m.share_target.action) m.share_target.action = abs(m.share_target.action);
        if (Array.isArray(m.file_handlers)) {
            for (let i = 0; i < m.file_handlers.length; i++) {
                const f = m.file_handlers[i];
                if (f && f.action) f.action = abs(f.action);
            }
        }
        let link = document.querySelector<HTMLLinkElement>('link[rel="manifest"]');
        if (!link) {
            link = document.createElement("link");
            link.rel = "manifest";
            document.head.appendChild(link);
        }
        link.href = "data:application/manifest+json," + encodeURIComponent(JSON.stringify(m));
        // A fallback only. A theme-color the PAGE declares is the page's own head and wins: overwriting it
        // here held for exactly one frame, until the next head morph put the page's value back — so the
        // browser's toolbar and tab-bar tint (Safari, Chrome on Android) blinked to the manifest colour and
        // back on every boot. It also clobbered the first tag of a light/dark `media` pair. The manifest
        // still carries theme_color for an installed app's window.
        if (m.theme_color && !document.querySelector('meta[name="theme-color"]')) {
            const meta = document.createElement("meta");
            meta.name = "theme-color";
            meta.content = m.theme_color;
            document.head.appendChild(meta);
        }
    }
};

// __raskInstall / __raskOrientation / __raskMedia / __raskPip live in the shared Rask.Core/Resources/rask-api.js and
// browser/globals.js so they also ship to the Server client — the declarative InstallTrigger /
// ScreenOrientationTrigger / MediaCaptureTrigger / PictureInPictureTrigger drive them inside the click gesture there.

// __raskFullscreen / __raskEyeDropper also moved to Rask.Core/Resources/rask-api.js (same reason — the
// declarative FullscreenTrigger / EyeDropperTrigger drive them on the Server client). The imperative
// imperative fullscreen is Rask.Web's, WASM-only.
