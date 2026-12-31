// What a developer sees and no reader does: the error panel with the build's own errors, and the hot-reload pill. The runtime
// asks for it by name on a page in development (rask-dev.ts), so a page in production never downloads it.

import {pollDevStatus, showDevError} from "./lib/dev-error.js";
import {showHotReloadPill} from "./lib/hot-reload.js";

window.__raskDev = {error: showDevError, poll: pollDevStatus, pill: showHotReloadPill};
