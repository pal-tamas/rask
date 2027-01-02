// Which script an attribute asks for: every behaviour hook's file, and the attributes that load it.
//
// `""` is rask-hooks.js, what most pages with a menu, a popup or a form ask for. Every other name is a file of
// rask-hooks/ — `calendar` is rask-hooks/calendar.ts, served as rask-hooks/calendar.js — that only the pages drawing
// such a component load, after the first one (rask-hook-loader.ts). A NEW BEHAVIOUR is a file there and a line
// here and in HookBundleTag.cs, which writes the same scripts into a first response; the builds take every file
// of the folder by themselves. `HookBundleContractTests` holds the folder, this table, the server's and the
// attributes each file names together.
//
// A file of rask-hooks/ imports the modules above the folder and never another file of it: what stands above is
// rask-hooks.js's own copy, handed over (`shared` in rask-hooks.ts), and what stands in rask-hooks/lib/ is built in.
//
// An attribute a hook only reads ON or INSIDE such an element (`data-rask-hover-if`, `data-rask-segment`,
// `data-rask-plot-row`) is not listed. Written without the `data-rask-`: every page downloads this. The order is
// the order the scripts run in.
export const HOOKS: {[script: string]: string} = {
    "": "tooltip hover"                                            // rask-hover
        + " modal modal-open"                                      // rask-overlay
        + " lock"                                                  // rask-lock
        + " menu-pointer safe-area"                                // rask-menu
        + " copy clear clear-keys focus view big-step"               // rask-field
        + " contain-keys listbox-button roving"                    // rask-keys
        + " focus-follows press-keeps-focus reveal-focus"          // rask-focus
        + " toggle"                                                // rask-toggle
        + " requires"                                              // rask-requires
        + " dismiss-scope stack escape"                            // rask-toast
        + " persist uncheck-on-navigate"                           // rask-persist
        + " scroll-to"                                             // rask-scroll
        + " switch"                                                // rask-switch
        + " submit-keys"                                           // rask-submit
        + " grow"                                                  // rask-grow
        + " lazy",                                                 // rask-lazy
    disclosure: "disclosure",
    plot: "plot measure",
    otp: "otp",
    segments: "segments",
    leave: "confirm-leave",
    "confirm-dialog": "confirm-dialog",
    carousel: "carousel carousel-controls",
    command: "command",
    "time-list": "time-list",
    phone: "phone",
    list: "list",
    "own-pick": "list-own",
    color: "color drag",
    calendar: "calendar",
    skeleton: "skeleton",
    "scroll-edges": "scroll-edges",
    "nav-spy": "nav-spy",
    virtual: "virtual",
    bar: "bar",
    pressed: "pressed",
    slider: "slider",
    sidebar: "sidebar",
    indeterminate: "indeterminate",
    resizable: "resizable",
    slides: "slides",
    mask: "mask",
    money: "mask-money",
    toaster: "toaster",
    drawer: "drawer",
    navigation: "navigation",
    messages: "messages",
    questionnaire: "questionnaire",
    chart: "chart",
    dropzone: "dropzone",
    shortcut: "shortcut",
    rows: "", // no attribute's: rask-row-focus.ts asks for it when a row goes that held focus
};

/**
 * The scripts of rask-hooks/alone/: parts of the runtime no attribute asks for and that lean on nothing, not on
 * rask-hooks.js either. The runtime fetches one by its name where it is needed (`fetchAlone` in rask-hook-loader.ts).
 */
export const ALONE = ["rtc", "dev"];

/**
 * What the platform named, which rask-hooks.js answers to: any popover (rask-overlay closes it when focus leaves), an
 * invoker command (the fallback), a listbox's active option (rask-focus), and three roles: a checkbox that is a
 * switch (Enter toggles it), a tablist (the arrow keys walk its tabs) and a menu (its keys, its pick, its focus).
 */
export const PLATFORM = "popover commandfor aria-activedescendant role";
