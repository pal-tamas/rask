// Development error overlay — the panel that says what broke, *over* the running app (#607), in both runtimes
// (rask.js, rask.wasm.js). Unlike the reconnect overlay it does not block: the app stays yours to poke at.
//
// Fetched in development only (rask-dev.ts, which holds the gate and the page's status URL).
//
// Its markup is rendered in C# (DevErrorPanel, src/Rask.Hosting.Shared/Dev) — heading, title, message, the stack
// with its VS Code source links, buttons, styles — with every app string HTML-encoded there, which is what makes
// inserting it here safe. This file keeps only what lives in the browser: placing the panel, the count across faults,
// Stack and Dismiss, the console line, and the build-status poll.

var devErrorPanel: HTMLElement | null = null;
var devErrorCount = 0;
var devErrorLastLogged = "";

function panelText(panel: HTMLElement, selector: string): string {
    var el = panel.querySelector(selector);
    return el ? el.textContent || "" : "";
}

// Shows (or replaces) the panel from its server-rendered markup: the payload's devError, or a failed build's.
export function showDevError(html: string): void {
    var template = document.createElement("template");
    template.innerHTML = html;
    var panel = template.content.firstElementChild;
    if (!(panel instanceof HTMLElement) || !panel.hasAttribute("data-rask-dev-error")) return;

    // A build failure is one condition re-reported every 700ms, so it does not count; app faults do — that is how
    // you notice a handler throwing on every click.
    var kind = panel.getAttribute("data-rask-dev-error");
    devErrorCount = kind === "build" ? 0 : devErrorCount + 1;
    var count = panel.querySelector<HTMLElement>(".rask-deverr__count");
    if (count) {
        count.textContent = String(devErrorCount);
        count.hidden = devErrorCount < 2;
    }

    const detail = panel.querySelector<HTMLElement>(".rask-deverr__detail");
    const toggle = panel.querySelector<HTMLElement>("[data-rask-dev-error-stack]");
    if (toggle) toggle.addEventListener("click", function () {
        if (!detail) return;
        detail.hidden = !detail.hidden;
        toggle.textContent = detail.hidden ? "Stack" : "Hide stack";
    });
    var dismiss = panel.querySelector("[data-rask-dev-error-dismiss]");
    if (dismiss) dismiss.addEventListener("click", function () { hideDevError(); });

    // A new child of <html> each time (data-rask-managed keeps the morph off it), which also tells the devtools
    // to add their button.
    if (devErrorPanel && devErrorPanel.parentNode) devErrorPanel.replaceWith(panel);
    else document.documentElement.appendChild(panel);
    devErrorPanel = panel;

    // Also to the console, where it survives Dismiss; deduped, because the build poll repeats itself.
    var heading = panelText(panel, ".rask-deverr__kind");
    var title = panelText(panel, ".rask-deverr__title");
    var message = panelText(panel, ".rask-deverr__msg");
    var signature = kind + " " + title + " " + message;
    if (signature !== devErrorLastLogged && typeof console !== "undefined" && console.error) {
        devErrorLastLogged = signature;
        // Through "%s", so a title or message carrying %c, %o or %s is printed as written, never read as a format.
        console.error("%s", "[Rask] " + heading + ": " + title + (message ? ": " + message : ""),
            panelText(panel, ".rask-deverr__detail"));
    }
}

function hideDevError() {
    if (!devErrorPanel) return;
    devErrorPanel.hidden = true;
    devErrorCount = 0;
    devErrorLastLogged = "";
}

// ---- build status (#603) ----
// A dropped socket cannot tell "restarting" from "no longer compiles", and the app that died cannot say. `rask dev`
// stamps the URL of an endpoint IT owns onto the page (data-rask-dev-status), asked after the server is gone.

/** What the dev-status endpoint reports: only `state` and the rendered panel are read here. */
interface DevStatus { state?: string; html?: string; }

var devStatusPolling = false;
var devStatusShowing = false;
var devStatusShown = "";

// Resolves to the status, or null when the endpoint is unreachable.
function fetchDevStatus(url: string): Promise<DevStatus | null> {
    return fetch(url, { cache: "no-store", mode: "cors" })
        .then(function (r) { return r.ok ? r.json() : null; })
        .catch(function () { return null; });
}

// Polls while the build is broken, showing its panel instead of the reconnect overlay; stops once it compiles
// (`onResolved`) and the ordinary reconnect takes over. A `rask dev` too old to send the panel counts as not failing.
export function pollDevStatus(url: string, onFailed: () => void, onResolved: () => void): void {
    if (devStatusPolling) return;
    devStatusPolling = true;

    var tick = function () {
        fetchDevStatus(url).then(function (status) {
            if (!status || status.state !== "failed" || typeof status.html !== "string") {
                devStatusPolling = false;
                devStatusShown = "";
                if (devStatusShowing) {
                    devStatusShowing = false;
                    hideDevError();
                    onResolved();
                }
                return;
            }

            if (!devStatusShowing) {
                devStatusShowing = true;
                onFailed();
            }

            // Only when the errors changed, so an opened stack stays open and a dismissed panel stays dismissed.
            if (status.html !== devStatusShown) {
                devStatusShown = status.html;
                showDevError(status.html);
            }
            setTimeout(tick, 700);
        });
    };

    tick();
}
