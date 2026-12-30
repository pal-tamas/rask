// The behaviour hooks: what an element asks the runtime to do by carrying a data-rask-* attribute, where a
// render cannot do it (it only writes attributes) and a round trip would be too late or would lose the gesture.
//
// One module per concern, each installing delegated listeners on the document and nothing per element.
// https://rask.sh/docs/guides/element-refs/ lists every attribute.
//
// This is the ENTRY of a bundle of its own (rask-hooks.js), not part of either host runtime: a page loads it
// when it first carries one of those attributes, and a page that never does never downloads it
// (rask-hook-loader.ts, which every page does load, decides). What it shares with the runtime — the
// attributes held against the morph, its place among the document's listeners — goes through rask-owned.ts.

import {replayMissed} from "./rask-owned.js";
import "./rask-hover.js";    // data-rask-tooltip, data-rask-hover
import "./rask-overlay.js";  // popover focus, data-rask-modal, data-rask-modal-open, invoker-command fallback
import "./rask-lock.js";     // data-rask-lock
import "./rask-place.js";    // data-rask-place
import "./rask-menu.js";     // data-rask-menu-pointer, data-rask-safe-area
import "./rask-field.js";    // data-rask-copy / -focus / -clear / -mask / -mask-money / -big-step
import "./rask-keys.js";     // data-rask-contain-keys, data-rask-listbox-button, data-rask-roving
import "./rask-focus.js";    // data-rask-focus-follows / -focus-target, aria-activedescendant, data-rask-press-keeps-focus, data-rask-reveal-focus
import "./rask-toggle.js";   // data-rask-toggle, aria-expanded on a popover's invokers
import "./rask-drag.js";     // data-rask-drag, data-rask-drag-inset
import "./rask-requires.js"; // data-rask-requires
import "./rask-plot.js";     // data-rask-plot / -plot-area / -plot-row / -plot-tooltip, data-rask-measure
import "./rask-otp.js";      // data-rask-otp
import "./rask-segments.js"; // data-rask-segments, data-rask-segment
import "./rask-toast.js";    // data-rask-dismiss-scope, data-rask-stack, data-rask-escape
import "./rask-leave.js";    // data-rask-confirm-leave
import "./rask-confirm-dialog.js"; // data-rask-confirm asked in Ui.Confirm (data-rask-confirm-dialog)
import "./rask-persist.js";  // data-rask-persist, data-rask-uncheck-on-navigate
import "./rask-close-on-navigate.js"; // an open popover or modal dialog closes when the app navigates
import "./rask-carousel.js"; // data-rask-carousel
import "./rask-scroll.js";   // data-rask-scroll-to
import "./rask-scroll-edges.js"; // data-rask-scroll-edges: a table's sticky column casts its shadow once scrolled under
import "./rask-switch.js";   // data-rask-switch
import "./rask-submit.js";   // data-rask-submit-keys
import "./rask-grow.js";     // data-rask-grow
import "./rask-lazy.js";     // data-rask-lazy
import "./rask-tabs.js";     // role="tablist": the arrow keys, data-rask-tabs
import "./rask-command.js";  // data-rask-command
import "./rask-menu-keys.js"; // role="menu": the keys, the pick, focus following the cursor
import "./rask-time-list.js"; // data-rask-time-list
import "./rask-phone.js";    // data-rask-phone
import "./rask-list.js";     // data-rask-list: a list of options' cursor, keys, search and open state
import "./rask-color.js";    // data-rask-color: a colour picker's colour, keys, typing and palette
import "./rask-calendar.js"; // data-rask-calendar: a calendar's months, keys, picks and a date picker's popup
import "./rask-skeleton.js"; // data-rask-skeleton: a table's skeleton rows from the press until its rows are back
import "./rask-nav-spy.js";  // data-rask-nav-spy: a NavLink to a section of its page lights while it is read
import "./rask-virtual.js";  // data-rask-virtual: a measured virtual list's box held steady, its tail followed, scrolled to a row

import "./rask-bar.js";      // data-rask-bar: a row of buttons that is one tab stop, and a bar of menus
import "./rask-pressed.js";  // data-rask-pressed: a button that stays pressed says so before its answer
import "./rask-slider.js";   // data-rask-slider: a slider's thumbs drawn where its range inputs are

// Last, when every hook is listening: what the reader did while this bundle was on its way.
replayMissed();
