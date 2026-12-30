// The behaviour hooks: what an element asks the runtime to do by carrying a data-rask-* attribute, where a
// render cannot do it (it only writes attributes) and a round trip would be too late or would lose the gesture.
//
// One module per concern, each installing delegated listeners on the document and nothing per element.
// https://rask.sh/docs/guides/element-refs/ lists every attribute.
//
// This is the ENTRY of a script of its own (rask-hooks.js), not part of either host runtime: a page loads it
// when it first carries one of those attributes, and a page that never does never downloads it
// (rask-hook-loader.ts, which every page does load, decides). What it shares with the runtime — the
// attributes held against the morph, its place among the document's listeners — goes through rask-owned.ts.
//
// ONLY WHAT MOST SUCH PAGES NEED IS HERE. A behaviour that one component needs — a calendar, a list with a search, a
// chart — is a file of rask-hooks/, a script of its own that loads where that component is drawn
// (rask-hook-table.ts says how one is added).

import * as bound from "./rask-bound.js";
import * as focus from "./rask-focus.js";
import * as menuKeys from "./rask-menu-keys.js";
import * as owned from "./rask-owned.js";
import "./rask-hover.js";    // data-rask-tooltip, data-rask-hover
import "./rask-overlay.js";  // popover focus, data-rask-modal, data-rask-modal-open, invoker-command fallback
import "./rask-lock.js";     // data-rask-lock
import "./rask-place.js";    // data-rask-place
import "./rask-menu.js";     // data-rask-menu-pointer, data-rask-safe-area
import "./rask-field.js";    // data-rask-copy / -focus / -clear / -mask / -mask-money / -big-step
import "./rask-keys.js";     // data-rask-contain-keys, data-rask-listbox-button, data-rask-roving
import "./rask-focus.js";    // data-rask-focus-follows / -focus-target, aria-activedescendant, data-rask-press-keeps-focus, data-rask-reveal-focus
import "./rask-toggle.js";   // data-rask-toggle, aria-expanded on a popover's invokers
import "./rask-requires.js"; // data-rask-requires
import "./rask-toast.js";    // data-rask-dismiss-scope, data-rask-stack, data-rask-escape
import "./rask-persist.js";  // data-rask-persist, data-rask-uncheck-on-navigate
import "./rask-close-on-navigate.js"; // an open popover or modal dialog closes when the app navigates
import "./rask-scroll.js";   // data-rask-scroll-to
import "./rask-scroll-edges.js"; // data-rask-scroll-edges: a table's sticky column casts its shadow once scrolled under
import "./rask-switch.js";   // data-rask-switch
import "./rask-submit.js";   // data-rask-submit-keys
import "./rask-grow.js";     // data-rask-grow
import "./rask-lazy.js";     // data-rask-lazy
import "./rask-tabs.js";     // role="tablist": the arrow keys, data-rask-tabs
import "./rask-menu-keys.js"; // role="menu": the keys, the pick, focus following the cursor
import "./rask-phone.js";    // data-rask-phone
import "./rask-nav-spy.js";  // data-rask-nav-spy: a NavLink to a section of its page lights while it is read

// What the scripts of rask-hooks/ import from this folder: these copies, for each keeps state of its own (the listeners,
// the bound fields and their echoes), and a second one would keep it apart.
const shared: {[module: string]: unknown} = {
    "rask-bound": bound, "rask-focus": focus, "rask-menu-keys": menuKeys, "rask-owned": owned,
};
owned.seam.need = function (path) { return shared[path.replace(/^.*\/|\.js$/g, "")]; };
owned.seam.ran = owned.replayMissed;

// Last, when every hook is listening: what the reader did while this script was on its way.
owned.replayMissed();
