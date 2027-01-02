// A calendar kept in the browser (data-rask-calendar), as Flux UI's script keeps its own: the month shown, the
// day the keyboard is on, a range waiting for its end and the stretch the pointer draws to it, the date
// picker's popup and a choice held for its button.
//
// Held in the component, each was a round trip — a page of the month, an arrow, every day the pointer crossed
// while a range waited, the popup opening and closing. Here the months are drawn by this module, from what the
// page rendered (`data-rask-calendar`, JSON) and the value it holds, and the page hears the VALUE through the
// group's one bound field (rask-bound.ts), exactly when Flux's element announces one: a day picked, a range
// finished, a day of several added or taken out, a preset — and on a phone, or with a confirmation, only when
// the choice is confirmed.
//
// THE MARKUP. `data-rask-calendar` on the calendar's root, or on the date picker's around its trigger and its
// popup; its FIRST hidden input is the bound field: `yyyy-mm-dd` for a day, days joined by commas, a range as
// `start/end` and a preset's key after a third slash, nothing for none. Parts, by `data-rask-calendar-part`:
//   header    the bar with the steps and the selects, and months the grids: both the page's first paint only
//             (subtrees the page never diffs again), drawn from here on by this module
//   previous next today month year   the steps, the shortcut and the header's selects
//   narrow    a box the stylesheet makes two pixels wide on a phone, where one month is drawn
//   text      a date picker button's words; presets the list of preset ranges, each `[role=radio]` row with its
//             key as `value` and its range as `data-rask-calendar-range`; preset-select the phone's; confirm the
//             box around the button that confirms; clear the slot of the button that empties the picker
//   days      what the page draws in its days (below); turned the hidden field that asks it for other months
// The JSON says what to draw: the mode, today, the limits, the week, the culture's names and patterns, and the
// classes the page draws each state with.
//
// DAYS OF THE PAGE'S OWN. A page that draws more in a day than its number, a price, renders it for the months shown in a
// box nobody sees: an element for each day, `data-day`, whose content and class are the button's. The box says which
// months it has and changes with every render, `data-rask-calendar-days="<turn> <first day of a month>…"`. Turned to a
// month it lacks, the days are numbers until the page has answered `turned`, which is told that month's first day.
//
// THE RULES, measured on Flux's live calendar and date picker (2026-10-15):
//   * a step, a select and the paging keys page the month and announce nothing; Home / End / PageUp / PageDown
//     leave the focus to the page; the arrows walk the days, over what cannot be picked, paging with them;
//   * a day picked announces the value (`input` and `change`); the chosen day picked again clears it; of
//     several, a day is added or taken out; a range's first day announces NOTHING and waits, the pointer and
//     the arrows drawing the stretch to the day they are on, and its last day announces the range;
//   * a pick that finishes the choice closes a date picker's popup — unless it waits for confirmation, or the
//     popup is the phone's sheet, where the choice is held until the button; Cancel, Escape and a press outside
//     drop it on a desktop and keep it on a phone (the sheet opens again with it marked, a quirk kept);
//   * the closed button opens the popup on ArrowDown and ArrowUp.
//
// A DATETIME PICKER is this calendar with times (`time` in the JSON, rask-hooks/lib/datetime.ts): its value is
// `yyyy-mm-ddTHH:mm`, a range's two of them joined by a slash. Parts: times (the column of times beside the
// months, `[role=option]` rows with `data-time`), time (an end's time field, `data-rask-calendar-slot` 0 or 1: a
// button with its time-text, or typed parts), time-list (that field's list of rows), confirm (Select), error (a
// range's message). Measured on Flux's (2026-10-22):
//   * a day picked keeps the time chosen (or takes `default-time`) and, with a time, writes the value at once and
//     stays open; the chosen day picked again is no day; a time picked with a day writes the value and closes;
//     either one alone is held, and Select stays disabled until both are there;
//   * a range, typed times, `with-confirmation` and a phone hold everything for Select; a range whose end is not
//     after its start says so and cannot be selected; Cancel, Escape and a press outside drop what was held — on
//     a phone too;
//   * the column's rows walk on the vertical arrows (focus, over disabled rows, stopping at the ends) and to its
//     ends on Home / End; Enter and Space press a row; the tab stop is the row the column opened on.

import {announce, bind, boundOf} from "../rask-bound.js";
import {formatTime, hhmm, minutesOf, nowMinutes, startMinute, TimeConfig, timeOff, twelveHour, unperiod} from "./lib/datetime.js";
import {isAwaiting, isShown, listen, near, own, page, seam, setShown, whenQuiet} from "../rask-owned.js";

const ROOT = "[data-rask-calendar]";
// A typed date: a group of parts (rask-hooks/segments.ts), or the browser's own date field.
const TYPED = "[data-rask-segments], input[data-rask-date]";
// The calendar's own inputs over its months (`with-inputs`), which the reader types the choice into.
const INPUTS = "[data-rask-calendar-part=inputs]";
const PART = "data-rask-calendar-part";
const DAYS = "data-rask-calendar-days";
// A datetime picker's time field, and which end it is.
const TIME = "[data-rask-calendar-part=time]";
const SLOT = "data-rask-calendar-slot";
const DAY_MS = 86400000;

interface Look {
    cell: string; td: string; first: string; last: string; inRange: string; outside: string; unavailable: string;
    day: string; daySelected: string; dayStatic: string; dayStaticSelected: string; dayText: string; tooltipHost: string;
    todayDot: string; todayDotHidden: string; staticDot: string; staticDotHidden: string; dot: string; dotSelected: string;
    heading: string; headingHidden: string; headingText: string; folded: string; row: string; rowBelow: string;
    weekNumber: string; preset: string; presetChecked: string; placeholder: string;
}

interface Culture {
    months: string[]; monthsGenitive: string[]; monthsAbbreviated: string[]; monthsAbbreviatedGenitive: string[];
    days: string[]; daysAbbreviated: string[]; long: string; yearMonth: string; medium: string;
}

// The classes of shadcn's parts, by react-day-picker's names for them.
interface PlainLook {
    /** The box around a week\'s number. */
    weekNumberBox?: string;
    month: string; caption: string; label: string; dropdowns: string; dropdownRoot: string; dropdown: string; dropdownLabel: string; arrow: string;
    grid: string; week: string; weekNumber: string; day: string; start: string; middle: string; end: string; today: string; outside: string;
    disabled: string; hidden: string; button: string; outsideDays: boolean; years?: [number, number]; monthName: string; yearName: string;
}

interface Config {
    mode: "single" | "multiple" | "range";
    today: string;
    min?: string; max?: string; unavailable?: string[]; minRange?: number; maxRange?: number;
    openTo?: string; forceOpenTo?: boolean;
    startDay: number; months: number; fixedWeeks?: boolean; weekNumbers?: boolean; static?: boolean;
    selectableHeader?: boolean; picker?: boolean; confirms?: boolean;
    /** The chosen day pressed again stays chosen: nothing is no answer here. */
    required?: boolean;
    culture: Culture; look: Look;
    placeholder?: string; previous: string; next: string; separator?: string;
    /** Drawn as shadcn/ui's calendar: a cell holds its button and nothing more, and says its state as `data-*="true"`. */
    plain?: PlainLook;
    time?: TimeConfig;
}

interface Value {
    days: number[];          // a day or several, sorted; a range's start and end
    preset: string;          // a range's preset key, or ""
    times?: (number | null)[];   // a datetime picker's: each end's time, in minutes
}

interface State {
    config: Config;
    value: Value;            // what the page holds
    pending: Value | null;   // a choice waiting for the confirming button
    view: number | null;     // the first month shown, once paged
    cursor: number | null;
    anchor: number | null;
    hover: number | null;
    /** The tab stop does not ask for the focus: a paging key let it fall. */
    dropped: boolean;
    /** The month the page was last asked its days of. */
    asked: number | null;
}

const states = new WeakMap<Element, State>();

// ----- Days: whole days since 1970, in UTC, so no clock change moves one --------------------------------

/** The day `yyyy-mm-dd` names, or NaN. */
export function dayOf(text: string): number {
    const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(text);
    return m ? Date.UTC(+m[1], +m[2] - 1, +m[3]) / DAY_MS : NaN;
}

/** `yyyy-mm-dd`. */
export function isoOf(day: number): string {
    const d = new Date(day * DAY_MS);
    return pad(d.getUTCFullYear(), 4) + "-" + pad(d.getUTCMonth() + 1, 2) + "-" + pad(d.getUTCDate(), 2);
}

function pad(n: number, width: number): string {
    let s = String(n);
    while (s.length < width) s = "0" + s;
    return s;
}

function parts(day: number): {y: number; m: number; d: number; w: number} {
    const date = new Date(day * DAY_MS);
    return {y: date.getUTCFullYear(), m: date.getUTCMonth(), d: date.getUTCDate(), w: date.getUTCDay()};
}

function monthOf(y: number, m: number): number {
    return Date.UTC(y, m, 1) / DAY_MS;
}

/** The first of the month `by` months on from the month `day` is in. */
export function addMonths(day: number, by: number): number {
    const p = parts(day);
    return monthOf(p.y, p.m + by);
}

function daysIn(month: number): number {
    const p = parts(month);
    return parts(monthOf(p.y, p.m + 1) - 1).d;
}

/** The rows a month is drawn as, the neighbouring months' days filling the first and last (UiCalendarGrid.Weeks). */
export function weeksOf(month: number, startDay: number, fixed: boolean): number[][] {
    const lead = (parts(month).w - startDay + 7) % 7;
    const rows = fixed ? 6 : Math.floor((lead + daysIn(month) + 6) / 7);
    const first = month - lead;
    const out: number[][] = [];
    for (let r = 0; r < rows; r++) {
        const week: number[] = [];
        for (let s = 0; s < 7; s++) week.push(first + r * 7 + s);
        out.push(week);
    }
    return out;
}

/** The ISO week a row's Thursday falls in. */
export function isoWeek(week: number[]): number {
    const thursday = week.filter(function (d) { return parts(d).w === 4; })[0];
    const year = parts(thursday).y;
    const jan4 = Date.UTC(year, 0, 4) / DAY_MS;
    const firstThursday = jan4 + ((4 - parts(jan4).w + 7) % 7) - 7 * (((4 - parts(jan4).w + 7) % 7) > 3 ? 1 : 0);
    return Math.floor((thursday - firstThursday) / 7) + 1;
}

// ----- A .NET date pattern, as the page wrote its culture's ---------------------------------------------

/** `day` written with a .NET custom pattern (d dd ddd dddd M MM MMM MMMM y yy yyyy, quotes and backslash). */
export function formatDay(day: number, pattern: string, c: Culture): string {
    const p = parts(day);
    let out = "";
    for (let i = 0; i < pattern.length;) {
        const ch = pattern[i];
        if (ch === "'" || ch === "\"") {
            const end = pattern.indexOf(ch, i + 1);
            out += pattern.slice(i + 1, end < 0 ? pattern.length : end);
            i = end < 0 ? pattern.length : end + 1;
            continue;
        }
        if (ch === "\\") {
            out += pattern[i + 1] || "";
            i += 2;
            continue;
        }
        let n = 1;
        while (pattern[i + n] === ch) n++;
        if (ch === "d") {
            out += n === 1 ? p.d : n === 2 ? pad(p.d, 2) : n === 3 ? c.daysAbbreviated[p.w] : c.days[p.w];
        } else if (ch === "M") {
            const genitive = n >= 3 && genitiveAt(pattern, i, n);
            out += n === 1 ? p.m + 1 : n === 2 ? pad(p.m + 1, 2)
                : n === 3 ? (genitive ? c.monthsAbbreviatedGenitive : c.monthsAbbreviated)[p.m]
                : (genitive ? c.monthsGenitive : c.months)[p.m];
        } else if (ch === "y") {
            out += n <= 2 ? pad(p.y % 100, n) : pad(p.y, n);
        } else {
            out += pattern.slice(i, i + n);
        }
        i += n;
    }
    return out;
}

/**
 * Whether the month token at `index` is written in its genitive form — .NET's own rule
 * (DateTimeFormat.IsUseGenitiveForm), so the browser's redraw says what the first paint said: the nearest `d` before
 * the token, and else the nearest after, starts a run of one or two. Quotes are not skipped, as .NET does not skip them:
 * Catalan's "MMMM 'del' yyyy" writes "de gener del 2026" because of the d in 'del'.
 */
function genitiveAt(pattern: string, index: number, length: number): boolean {
    let i = index - 1;
    while (i >= 0 && pattern[i] !== "d") i--;
    if (i >= 0) {
        let repeat = 0;
        while (--i >= 0 && pattern[i] === "d") repeat++;
        if (repeat <= 1) return true;
    }
    i = index + length;
    while (i < pattern.length && pattern[i] !== "d") i++;
    if (i < pattern.length) {
        let repeat = 0;
        while (++i < pattern.length && pattern[i] === "d") repeat++;
        if (repeat <= 1) return true;
    }
    return false;
}

// ----- What the page holds ------------------------------------------------------------------------------

function readValue(text: string, config?: Config): Value {
    const t = text.trim();
    if (config && config.time) return readMoments(t);
    if (!t) return {days: [], preset: ""};
    if (t.indexOf("/") >= 0) {
        const [s, e, preset] = t.split("/");
        const a = dayOf(s), b = dayOf(e);
        return isNaN(a) || isNaN(b) ? {days: [], preset: ""} : {days: [a, b], preset: preset || ""};
    }
    const days = t.split(",").map(dayOf).filter(function (d) { return !isNaN(d); });
    days.sort(function (a, b) { return a - b; });
    return {days, preset: ""};
}

// A datetime picker's value: `yyyy-mm-ddTHH:mm`, a range's two joined by a slash; nothing while one is half there.
function readMoments(text: string): Value {
    const days: number[] = [], times: (number | null)[] = [];
    for (const part of text ? text.split("/") : []) {
        const [day, time] = part.split("T");
        const d = dayOf(day), m = minutesOf(time || "");
        if (isNaN(d) || isNaN(m)) return {days: [], preset: "", times: []};
        days.push(d);
        times.push(m);
    }
    return {days, preset: "", times};
}

function writeMoments(config: Config, v: Value): string {
    const count = config.mode === "range" ? 2 : 1;
    const times = v.times || [];
    if (v.days.length !== count) return "";
    const out: string[] = [];
    for (let i = 0; i < count; i++) {
        const m = times[i];
        if (m === null || m === undefined) return "";
        out.push(isoOf(v.days[i]) + "T" + hhmm(m));
    }
    return out.join("/");
}

function writeValue(config: Config, v: Value): string {
    if (config.time) return writeMoments(config, v);
    if (!v.days.length) return "";
    if (config.mode === "range") return isoOf(v.days[0]) + "/" + isoOf(v.days[1]) + (v.preset ? "/" + v.preset : "");
    return v.days.map(isoOf).join(",");
}

function configOf(root: Element): Config | null {
    try {
        return JSON.parse(root.getAttribute("data-rask-calendar") || "") as Config;
    } catch (e) {
        return null;
    }
}

function stateOf(root: Element): State | null {
    let state = states.get(root);
    if (!state) {
        const config = configOf(root);
        if (!config) return null;
        const bound = boundOf(root);
        const value = readValue(bound ? bound.getAttribute("value") || "" : "", config);
        states.set(root, state = {config, value, pending: null, view: null, cursor: null, anchor: null, hover: null, dropped: false, asked: null});
    }
    return state;
}

function part(root: Element, name: string): HTMLElement | null {
    const all = root.querySelectorAll<HTMLElement>("[" + PART + "=\"" + name + "\"]");
    for (let i = 0; i < all.length; i++) {
        if (all[i].closest(ROOT) === root) return all[i];
    }
    return null;
}

function popupOf(root: Element): HTMLElement | null {
    return root.querySelector<HTMLElement>("[popover]");
}

function narrow(root: Element): boolean {
    const box = part(root, "narrow");
    return !!box && box.getBoundingClientRect().width > 1.5;
}

// A choice is held for the popup's button: where the picker confirms, and on a phone, where Flux's always does.
function holds(root: Element, state: State): boolean {
    return !!state.config.picker && (!!state.config.confirms || narrow(root));
}

function shown(state: State): Value {
    return state.pending || state.value;
}

// A typed date picker's fields, the start before the end. What is typed in them is the picker's value as soon as
// it is whole, though a bound picker sends it only with the next action: the calendar reads them, not the page.
function typedFields(root: Element): Element[] {
    return ownFields(root).filter(function (g) { return !g.closest(INPUTS); });
}

// The calendar's own inputs (`with-inputs`), the start before the end.
function inputFields(root: Element): Element[] {
    return ownFields(root).filter(function (g) { return !!g.closest(INPUTS); });
}

// A datetime picker's typed times are no typed date.
function ownFields(root: Element): Element[] {
    return Array.prototype.filter.call(root.querySelectorAll(TYPED), function (g: Element) {
        return g.closest(ROOT) === root && !g.closest(TIME);
    });
}

// The parts of a typed date or time belong to rask-hooks/segments.ts, which the parts themselves load.
function partsValue(group: Element): string {
    return seam.segments ? seam.segments.value(group) : "";
}

function refillParts(group: Element, whole: string): void {
    if (seam.segments) seam.segments.refill(group, whole);
}

// What a typed field says: "yyyy-mm-dd", or "" while it holds no whole date.
function typedText(field: Element): string {
    return field instanceof HTMLInputElement ? field.value : partsValue(field);
}

// Shows `iso` in a typed field, telling no one.
function retype(field: Element, iso: string): void {
    if (!(field instanceof HTMLInputElement)) {
        refillParts(field, iso);
    } else if (field.value !== iso) {
        field.value = iso;
    }
}

// What the typed fields' parts say: their dates, or nothing for parts half filled or emptied; null with none.
function typedValue(root: Element, state: State, fields: Element[] = typedFields(root)): Value | null {
    if (!fields.length) return null;
    const days = fields.map(function (g) { return dayOf(typedText(g)); });
    const range = state.config.mode === "range";
    if (days.some(isNaN) || (range && (days.length < 2 || days[0] > days[1]))) return {days: [], preset: ""};
    const same = writeValue(state.config, {days, preset: ""}) === writeValue(state.config, {days: state.value.days, preset: ""});
    return {days: range ? days.slice(0, 2) : days.slice(0, 1), preset: same ? state.value.preset : ""};
}

// ----- What a day is ------------------------------------------------------------------------------------

function limits(config: Config): {min: number; max: number} {
    return {min: config.min ? dayOf(config.min) : -Infinity, max: config.max ? dayOf(config.max) : Infinity};
}

function unavailable(config: Config, day: number): boolean {
    return !!config.unavailable && config.unavailable.indexOf(isoOf(day)) >= 0;
}

// A waiting range with a limit rules out every day before its start and every day that makes it too short or long.
function blocks(state: State, day: number): boolean {
    const c = state.config;
    if (state.anchor === null || (c.minRange === undefined && c.maxRange === undefined) || day === state.anchor) return false;
    const count = day - state.anchor + 1;
    return day < state.anchor || count < (c.minRange || 1) || count > (c.maxRange || Infinity);
}

function blocked(state: State, day: number): boolean {
    const l = limits(state.config);
    return day < l.min || day > l.max || unavailable(state.config, day) || blocks(state, day);
}

interface Marks {
    selected: boolean; inRange: boolean; start: boolean; end: boolean; endPreview: boolean;
}

function marksOf(state: State, day: number): Marks {
    const v = shown(state);
    if (state.config.mode !== "range") {
        return {selected: v.days.indexOf(day) >= 0, inRange: false, start: false, end: false, endPreview: false};
    }
    if (state.anchor === null) {
        if (!v.days.length) return {selected: false, inRange: false, start: false, end: false, endPreview: false};
        const [s, e] = v.days;
        return {selected: day === s || day === e, inRange: day >= s && day <= e, start: day === s, end: day === e, endPreview: false};
    }
    const anchor = state.anchor;
    const hover = state.hover !== null && state.hover !== anchor ? state.hover : null;
    const ahead = hover !== null && hover > anchor;
    return {selected: day === anchor, inRange: ahead && day >= anchor && day <= hover!, start: day === anchor, end: false, endPreview: day === hover};
}

function firstChosen(state: State): number | null {
    if (state.anchor !== null) return state.anchor;
    const v = shown(state);
    return v.days.length ? v.days[0] : null;
}

function firstMonth(state: State): number {
    if (state.view !== null) return state.view;
    const c = state.config;
    const openTo = c.openTo ? dayOf(c.openTo) : null;
    const first = firstChosen(state);
    const opened = c.forceOpenTo ? (openTo !== null ? openTo : first) : (first !== null ? first : openTo);
    return addMonths(opened !== null ? opened : dayOf(c.today), 0);
}

function monthsShown(root: Element, state: State): number[] {
    const view = firstMonth(state);
    const count = narrow(root) ? 1 : Math.max(1, state.config.months);
    const out: number[] = [];
    for (let i = 0; i < count; i++) out.push(addMonths(view, i));
    return out;
}

// Where Tab lands: the keyboard's day, else the first chosen, else today, else the 1st.
function tabStop(state: State, months: number[], drawn: number[]): number {
    const wanted = [state.cursor, firstChosen(state), dayOf(state.config.today), months[0]];
    for (const d of wanted) {
        if (d !== null && drawn.indexOf(d) >= 0 && !blocked(state, d)) return d;
    }
    return months[0];
}

// ----- Drawing ------------------------------------------------------------------------------------------

function el(tag: string, cls?: string): HTMLElement {
    const e = page!.createElement(tag);
    if (cls) e.className = cls;
    return e;
}

function join(...classes: (string | false | null | undefined)[]): string {
    return classes.filter(function (c) { return !!c; }).join(" ");
}

function set(e: Element, name: string, value: string | null): void {
    if (value === null) {
        if (e.hasAttribute(name)) e.removeAttribute(name);
    } else if (e.getAttribute(name) !== value) {
        e.setAttribute(name, value);
    }
}

// One day's cell and button, for a new grid and again whenever the marks change.
// `lastRow`: the month's last week, whose last day a range running on into the next month leaves unrounded
// unless it starts or ends there (UiCalendarGrid.Last).
function paintDay(state: State, td: HTMLElement, month: number, day: number, slot: number, stop: number | null, lastRow: boolean): void {
    const c = state.config, look = c.look;
    if (c.plain) {
        paintPlainDay(state, c.plain, td, month, day, stop);
        return;
    }
    const marks = marksOf(state, day);
    const outside = parts(day).m !== parts(month).m;
    const off = unavailable(c, day);
    const isBlocked = blocked(state, day);
    const today = day === dayOf(c.today);
    td.className = join(look.td, (slot === 0 && !c.weekNumbers) || marks.start ? look.first : "",
        !(slot === 6 && lastRow && marks.inRange && !marks.start && !marks.end) && (slot === 6 || marks.end || marks.endPreview)
            ? look.last : "", marks.inRange && look.inRange,
        outside && !c.static && look.outside, off && look.unavailable, look.cell);
    const data: [string, boolean][] = [["outside", outside], ["today", today], ["unavailable", off], ["selected", marks.selected],
        ["start", marks.start], ["end", marks.end], ["in-range", marks.inRange], ["end-preview", marks.endPreview]];
    for (const [name, on] of data) set(td, "data-" + name, on ? "" : null);
    set(td, "aria-disabled", !c.static && isBlocked ? "true" : null);
    set(td, "aria-selected", marks.selected || marks.inRange ? "true" : c.mode === "range" ? null : "false");
    const button = td.querySelector<HTMLButtonElement>("button");
    const dot = dotOf(td);
    if (c.static) {
        const box = td.firstElementChild as HTMLElement | null;
        if (box) box.className = join(marks.selected ? look.dayStaticSelected : look.dayStatic, look.cell);
        if (dot) dot.className = join("mb-1", marks.selected ? look.dotSelected : look.dot);
        return;
    }
    if (dot) dot.className = marks.selected ? look.dotSelected : look.dot;
    if (button) {
        button.className = join(marks.selected ? look.daySelected : look.day, look.cell);
        button.disabled = isBlocked;
        set(button, "tabindex", day === stop ? "0" : "-1");
    }
}

// shadcn's day: the cell says selected, today, outside, disabled; the button which part of a range it is.
function paintPlainDay(state: State, look: PlainLook, td: HTMLElement, month: number, day: number, stop: number | null): void {
    const c = state.config, marks = marksOf(state, day);
    const outside = parts(day).m !== parts(month).m;
    const off = blocked(state, day), today = day === dayOf(c.today);
    // A range still waiting for its last day is drawn to the day the pointer or the arrows are on.
    const end = marks.end || marks.endPreview && marks.inRange;
    const start = marks.start && c.mode === "range", middle = marks.inRange && !start && !end;
    const chosen = marks.selected || marks.inRange;
    td.className = join(look.day, start && look.start, middle && look.middle, end && look.end, today && look.today,
        outside && look.outside, off && look.disabled, outside && !look.outsideDays && look.hidden);
    const truth: [Element | null, string, boolean][] = [[td, "data-selected", chosen], [td, "data-today", today], [td, "data-outside", outside], [td, "data-disabled", off]];
    const button = td.querySelector<HTMLButtonElement>("button");
    truth.push([button, "data-selected-single", chosen && !start && !middle && !end], [button, "data-range-start", start],
        [button, "data-range-middle", middle], [button, "data-range-end", end]);
    for (const [on, name, is] of truth) if (on) set(on, name, is ? "true" : null);
    set(td, "aria-selected", chosen ? "true" : "false");
    set(td, "aria-disabled", off ? "true" : null);
    if (button) {
        button.disabled = off;
        set(button, "tabindex", day === stop && !(outside && !look.outsideDays) ? "0" : "-1");
    }
}

function plainDay(state: State, look: PlainLook, month: number, day: number, stop: number | null): HTMLElement {
    const td = el("td"), button = el("button", look.button) as HTMLButtonElement;
    td.setAttribute("role", "gridcell");
    td.setAttribute("data-date", isoOf(day));
    button.type = "button";
    button.setAttribute("data-slot", "button");
    button.setAttribute("data-day", isoOf(day));
    button.setAttribute("aria-label", formatDay(day, state.config.culture.long, state.config.culture));
    button.textContent = String(parts(day).d);
    td.appendChild(button);
    paintPlainDay(state, look, td, month, day, stop);
    return td;
}

// A month under its caption: its name, or lists to choose the month and the year from. The lists are the browser's own, over the words.
function plainMonth(state: State, look: PlainLook, month: number, first: boolean, head: Element | null, stop: number | null): HTMLElement {
    const c = state.config, box = el("div", look.month), title = formatDay(month, c.culture.yearMonth, c.culture);
    const caption = el("div", look.caption);
    if (look.years && first) {
        const lists = el("div", look.dropdowns), at = parts(month), years: [string, string][] = [];
        for (let y = look.years[0]; y <= look.years[1]; y++) years.push([String(y), String(y)]);
        const months = c.culture.monthsAbbreviated.slice(0, 12).map(function (name, i): [string, string] { return [String(i + 1), name]; });
        lists.appendChild(plainList(look, "month", months, String(at.m + 1)));
        lists.appendChild(plainList(look, "year", years, String(at.y)));
        caption.appendChild(lists);
    } else {
        const label = el("span", look.label);
        label.setAttribute("role", "status");
        label.setAttribute("aria-live", "polite");
        label.textContent = title;
        caption.appendChild(label);
    }
    box.appendChild(caption);
    const table = el("table", look.grid), body = el("tbody");
    table.setAttribute("role", "grid");
    table.setAttribute("aria-label", title);
    if (head) table.appendChild(head.cloneNode(true));
    for (const week of weeksOf(month, c.startDay, !!c.fixedWeeks)) {
        const tr = el("tr", look.week);
        if (c.weekNumbers) {
            const number = el("td", look.weekNumber), inner = el("div", look.weekNumberBox);
            inner.textContent = String(isoWeek(week));
            number.appendChild(inner);
            tr.appendChild(number);
        }
        for (const day of week) tr.appendChild(plainDay(state, look, month, day, stop));
        body.appendChild(tr);
    }
    table.appendChild(body);
    box.appendChild(table);
    return box;
}

function plainList(look: PlainLook, name: string, choices: [string, string][], chosen: string): HTMLElement {
    const root = el("span", look.dropdownRoot), list = el("select", look.dropdown) as HTMLSelectElement, label = el("span", look.dropdownLabel);
    root.setAttribute("data-disabled", "false");
    list.setAttribute(PART, name);
    list.setAttribute("aria-label", name === "month" ? look.monthName : look.yearName);
    for (const [value, words] of choices) {
        const option = el("option") as HTMLOptionElement;
        option.value = value;
        option.textContent = words;
        list.appendChild(option);
        if (value === chosen) label.textContent = words;
    }
    list.value = chosen;
    label.setAttribute("aria-hidden", "true");
    label.insertAdjacentHTML("beforeend", look.arrow);
    root.appendChild(list);
    root.appendChild(label);
    return root;
}

// The dot under today's number: in the button's text box, or in a static day's box.
function dotOf(td: Element): HTMLElement | null {
    const box = td.querySelector("button") ? td.querySelector("button")!.firstElementChild : td.firstElementChild;
    const holder = box ? box.firstElementChild : null;
    return holder ? holder.firstElementChild as HTMLElement | null : null;
}

function dayCell(state: State, month: number, day: number, slot: number, stop: number | null, lastRow: boolean): HTMLElement {
    const c = state.config, look = c.look;
    const td = el("td");
    td.setAttribute("role", "gridcell");
    td.setAttribute("data-date", isoOf(day));
    const name = formatDay(day, c.culture.long, c.culture);
    const today = day === dayOf(c.today);
    const number = String(parts(day).d);
    if (c.static) {
        td.setAttribute("aria-label", name);
        const box = el("div");
        const dotBox = el("div", today ? look.staticDot : look.staticDotHidden);
        dotBox.appendChild(el("div"));
        box.appendChild(dotBox);
        box.appendChild(page!.createTextNode(number));
        td.appendChild(box);
    } else {
        const host = el("div", look.tooltipHost);
        const button = el("button") as HTMLButtonElement;
        button.type = "button";
        button.setAttribute("aria-label", name);
        const text = el("div", look.dayText);
        const dotBox = el("div", today ? look.todayDot : look.todayDotHidden);
        dotBox.appendChild(el("div"));
        const n = el("div");
        n.textContent = number;
        text.appendChild(dotBox);
        text.appendChild(n);
        button.appendChild(text);
        host.appendChild(button);
        td.appendChild(host);
    }
    paintDay(state, td, month, day, slot, stop, lastRow);
    return td;
}

function monthGrid(root: Element, state: State, month: number, folded: boolean, head: Element | null, stop: number | null): HTMLElement {
    const c = state.config, look = c.look;
    const grid = el("div", folded ? look.folded : undefined);
    grid.setAttribute("role", "grid");
    grid.setAttribute("data-month", "");
    // The header's lists name the first month; every month after it keeps its title.
    const heading = el("div", c.selectableHeader && !folded ? look.headingHidden : look.heading);
    const text = el("div", look.headingText);
    text.textContent = formatDay(month, c.culture.yearMonth, c.culture);
    heading.appendChild(text);
    grid.appendChild(heading);
    const table = el("table");
    if (head) table.appendChild(head.cloneNode(true));
    const body = el("tbody");
    const weeks = weeksOf(month, c.startDay, !!c.fixedWeeks);
    weeks.forEach(function (week, at) {
        const tr = el("tr", at === 0 ? look.row : look.rowBelow);
        if (c.weekNumbers) {
            const wn = el("td", join("p-0 relative", look.weekNumber, look.cell));
            wn.textContent = String(isoWeek(week));
            tr.appendChild(wn);
        }
        week.forEach(function (day, slot) { tr.appendChild(dayCell(state, month, day, slot, stop, at === weeks.length - 1)); });
        body.appendChild(tr);
    });
    table.appendChild(body);
    grid.appendChild(table);
    return grid;
}

function drawn(root: Element): HTMLElement[] {
    const grids = part(root, "months");
    return grids ? Array.prototype.slice.call(grids.querySelectorAll("[role=grid]")) : [];
}

function drawnDays(state: State, months: number[]): number[] {
    const out: number[] = [];
    for (const m of months) for (const w of weeksOf(m, state.config.startDay, !!state.config.fixedWeeks)) out.push(...w);
    return out;
}

// Two months side by side draw the days between them twice: the tab stop is the day in its own month, else
// the first month that draws it.
function hostMonth(state: State, months: number[], stop: number): number {
    for (const m of months) if (parts(m).y === parts(stop).y && parts(m).m === parts(stop).m) return m;
    for (const m of months) if (weeksOf(m, state.config.startDay, !!state.config.fixedWeeks).some(function (w) { return w.indexOf(stop) >= 0; })) return m;
    return months[0];
}

/** The months drawn again: a page, a pick, a value the page wrote. `focus` puts the focus on the tab stop. */
function draw(root: Element, focus: boolean = false): void {
    const state = stateOf(root);
    const grids = part(root, "months");
    if (!state || !grids) return;
    const months = monthsShown(root, state);
    const days = drawnDays(state, months);
    const stop = tabStop(state, months, days);
    const host = hostMonth(state, months, stop);
    const head = grids.querySelector("thead");
    const rendered = drawn(root);
    const same = rendered.length === months.length && rendered.every(function (g, i) {
        return g.querySelector("[data-date]") !== null && sameMonth(g, months[i], state);
    });
    if (same) {
        rendered.forEach(function (g, i) {
            g.querySelectorAll<HTMLElement>("td[data-date]").forEach(function (td) {
                const day = dayOf(td.getAttribute("data-date") || "");
                const slot = Array.prototype.indexOf.call(td.parentElement!.querySelectorAll("td[data-date]"), td);
                paintDay(state, td, months[i], day, slot, months[i] === host ? stop : null, !td.parentElement!.nextElementSibling);
            });
        });
    } else {
        const plain = state.config.plain;
        const fresh = months.map(function (m, i) { return plain ? plainMonth(state, plain, m, i === 0, head, m === host ? stop : null) : monthGrid(root, state, m, i > 0, head, m === host ? stop : null); });
        // A list the reader is on is drawn anew with its month: the focus goes to the new one.
        const on = root.ownerDocument.activeElement;
        const list = plain && on instanceof HTMLSelectElement && grids.contains(on) ? on.getAttribute(PART) : null;
        while (grids.firstChild) grids.removeChild(grids.firstChild);
        fresh.forEach(function (g) { grids.appendChild(g); });
        const again = list ? part(root, list) : null;
        if (again) again.focus();
    }
    dress(root, state, months);
    drawHeader(root, state, months);
    drawInputs(root, state);
    drawTimes(root, state);
    if (focus) {
        const button = grids.querySelector<HTMLElement>("button[tabindex='0']");
        if (button) button.focus();
    }
}

// What the page draws in the days, put in them; a month it has not drawn is asked for.
function dress(root: Element, state: State, months: number[]): void {
    const own = part(root, "days"), grids = part(root, "months"), look = state.config.plain;
    if (!own || !grids || !look) return;
    const has = (own.getAttribute(DAYS) || "").split(" ").slice(1).map(dayOf);
    grids.querySelectorAll<HTMLElement>("td[data-date]").forEach(function (td) {
        const button = td.querySelector("button");
        const drawn = td.hasAttribute("data-outside") ? null : own.querySelector("[data-day='" + td.getAttribute("data-date") + "']");
        if (!button) return;
        const content = drawn ? drawn.innerHTML : String(parts(dayOf(td.getAttribute("data-date")!)).d);
        if (button.innerHTML !== content) button.innerHTML = content;
        set(button, "class", drawn ? drawn.className : look.button);
    });
    const turned = part(root, "turned") as HTMLInputElement | null;
    if (turned && state.asked !== months[0] && months.some(function (m) { return has.indexOf(m) < 0; })) {
        state.asked = months[0];
        turned.value = isoOf(months[0]);
        turned.dispatchEvent(new Event("input", {bubbles: true}));
        turned.dispatchEvent(new Event("change", {bubbles: true}));
    } else if (months.every(function (m) { return has.indexOf(m) >= 0; })) {
        state.asked = null;
    }
}

// The calendar's own inputs show what is chosen — but not the one being typed in, which is the reader's.
function drawInputs(root: Element, state: State): void {
    const days = shown(state).days;
    inputFields(root).forEach(function (g, i) {
        if (g.contains(root.ownerDocument.activeElement)) return;
        retype(g, days.length > i ? isoOf(days[i]) : "");
    });
}

// The grid of `month` as it is drawn: its first day of the month says which.
function sameMonth(grid: Element, month: number, state: State): boolean {
    const lead = (parts(month).w - state.config.startDay + 7) % 7;
    const first = grid.querySelector("td[data-date]");
    return !!first && dayOf(first.getAttribute("data-date") || "") === month - lead;
}

function drawHeader(root: Element, state: State, months: number[]): void {
    const c = state.config, l = limits(c);
    const previous = part(root, "previous") as HTMLButtonElement | null;
    const next = part(root, "next") as HTMLButtonElement | null;
    if (previous) step(previous, l.min !== -Infinity && months[0] - 1 < l.min, c.previous);
    if (next) step(next, l.max !== Infinity && addMonths(months[months.length - 1], 1) > l.max, c.next);
    const p = parts(months[0]);
    const month = part(root, "month") as HTMLSelectElement | null;
    const year = part(root, "year") as HTMLSelectElement | null;
    if (month) month.value = String(p.m + 1);
    if (year) year.value = String(p.y);
}

function step(button: HTMLButtonElement, off: boolean, label: string): void {
    button.disabled = off;
    set(button, "aria-disabled", off ? "true" : null);
    set(button, "aria-label", label);
}

// The date picker's button says what is chosen: the day, the range, or the preset that named it.
function drawText(root: Element, state: State): void {
    const text = part(root, "text");
    const words = text ? text.firstElementChild as HTMLElement | null : null;
    if (!words) return;
    const c = state.config, v = state.value;
    if (c.time) {
        drawMoments(root, state, words, c.time);
        return;
    }
    let said = "";
    if (v.days.length) {
        if (c.mode === "range" && v.preset && v.preset !== "custom") {
            const row = presetRow(root, v.preset);
            said = row ? (row.textContent || "").trim() : "";
        } else {
            said = v.days.map(function (d) { return formatDay(d, c.culture.medium, c.culture); }).join(c.separator || " – ");
        }
    }
    // Flux's: the date in a div, the placeholder in a span (UiDatePickerButton writes the same).
    const shownText = said ? el("div") : el("span", c.look.placeholder);
    if (said) shownText.setAttribute("dir", "auto");
    else shownText.setAttribute("data-ui-date-picker-placeholder", "");
    shownText.textContent = said || c.placeholder || "";
    words.replaceWith(shownText);
    const clear = part(root, "clear");
    if (clear) {
        own(clear, "class");
        clear.classList.toggle("hidden", !v.days.length);
        clear.classList.toggle("flex", !!v.days.length);
    }
}

// A datetime picker's button: "Oct 27, 2026 at 10:30 AM" (ja "2026年10月29日 14:00", one text), or a range's ends — the year dropped while both are in
// this one, and one day's range written once, the period too: "Oct 22, 2:00 – 4:30 PM".
function drawMoments(root: Element, state: State, words: HTMLElement, t: TimeConfig): void {
    const c = state.config, v = state.value, times = v.times || [];
    const written = writeValue(c, v) !== "";
    const clear = part(root, "clear");
    if (clear) {
        own(clear, "class");
        clear.classList.toggle("hidden", !written);
        clear.classList.toggle("flex", written);
    }
    if (!written) {
        const placeholder = el("span", t.emptyClass);
        placeholder.setAttribute("data-ui-datetime-picker-placeholder", "");
        placeholder.textContent = c.placeholder || "";
        words.replaceWith(placeholder);
        return;
    }
    const time = function (m: number, pattern: string = t.pattern): string { return formatTime(m, pattern, t.am, t.pm, t.timeSeparator); };
    let before: string, between: string, after: string;
    if (c.mode !== "range") {
        const date = formatDay(v.days[0], c.culture.medium, c.culture), at = time(times[0]!);
        const whole = t.join.indexOf("{0}") >= 0;
        before = whole ? t.join.split("{1}").join(date).split("{0}").join(at) : date;
        between = whole ? "" : t.join;
        after = whole ? "" : at;
    } else {
        const [s, e] = v.days, [a, b] = [times[0]!, times[1]!];
        const year = parts(dayOf(c.today)).y;
        const pattern = parts(s).y === year && parts(e).y === year ? t.monthDay : c.culture.medium;
        const day = function (d: number): string { return formatDay(d, pattern, c.culture); };
        const samePeriod = twelveHour(t.pattern) && (a < 720) === (b < 720);
        before = day(s) + t.comma + (s === e && samePeriod ? time(a, unperiod(t.pattern)) : time(a));
        between = c.separator || " – ";
        after = (s === e ? "" : day(e) + t.comma) + time(b);
    }
    const box = el("div", t.wordsClass);
    box.setAttribute("dir", "auto");
    box.appendChild(page!.createTextNode(before));
    if (between) {
        const middle = el("span", t.atClass);
        middle.textContent = between;
        box.appendChild(middle);
        box.appendChild(page!.createTextNode(after));
    }
    words.replaceWith(box);
}

function presetRow(root: Element, key: string): HTMLElement | null {
    const list = part(root, "presets");
    return list ? list.querySelector<HTMLElement>("[role=radio][value=\"" + key + "\"]") : null;
}

// The preset that names the range is checked; the tab stop is it, or the first row while Custom is.
function drawPresets(root: Element, state: State): void {
    const list = part(root, "presets");
    const v = shown(state);
    const rows = list ? Array.prototype.slice.call(list.querySelectorAll("[role=radio]")) as HTMLElement[] : [];
    let named = "custom";
    for (const row of rows) {
        const key = row.getAttribute("value") || "";
        const range = readValue(row.getAttribute("data-rask-calendar-range") || "");
        if (key !== "custom" && v.days.length
            && (v.preset === key || (!v.preset && range.days[0] === v.days[0] && range.days[1] === v.days[1]))) {
            named = key;
            break;
        }
    }
    rows.forEach(function (row, at) {
        const key = row.getAttribute("value");
        const on = key === named;
        const stop = named === "custom" ? at === 0 : on;
        row.className = on ? state.config.look.presetChecked : state.config.look.preset;
        set(row, "aria-checked", on ? "true" : "false");
        set(row, "tabindex", stop ? "0" : "-1");
        set(row, "data-checked", on ? "" : null);
        set(row, "data-active", stop ? "" : null);
    });
    const select = part(root, "preset-select") as HTMLSelectElement | null;
    if (select) select.value = named;
}

// ----- Choosing ----------------------------------------------------------------------------------------

function commit(root: Element, state: State, value: Value): void {
    state.value = value;
    state.pending = null;
    announce(root, writeValue(state.config, value));
    drawText(root, state);
    // A typed picker's fields show the choice at once, and carry it with the page's next action.
    typedFields(root).forEach(function (g, i) {
        retype(g, value.days.length ? isoOf(value.days[Math.min(i, value.days.length - 1)]) : "");
    });
}

// A choice: the page's at once, or held for the button where the picker holds it. One that finishes the choice
// closes the picker's popup when nothing holds it.
function choose(root: Element, state: State, value: Value, finishes: boolean): void {
    if (holds(root, state)) {
        state.pending = value;
    } else {
        commit(root, state, value);
        if (finishes && state.config.picker) setShown(popupOf(root), false);
    }
    draw(root);
    drawPresets(root, state);
}

function pick(root: Element, state: State, day: number): void {
    if (blocked(state, day)) return;
    // The months stay where they are: a day taken out does not page back to today.
    state.view = monthsShown(root, state)[0];
    state.cursor = day;
    const v = shown(state);
    const mode = state.config.mode;
    const time = state.config.time;
    if (time && mode === "single") {
        pickMomentDay(root, state, v, day, time);
    } else if (time && state.anchor !== null && day >= state.anchor) {
        // A range's last day: its times are kept, or the defaults, and the whole waits for Select range.
        const start = state.anchor;
        state.anchor = state.hover = null;
        choose(root, state, {days: [start, day], preset: "", times: endTimes(v, time)}, true);
    } else if (mode === "single") {
        const again = v.days[0] === day && !state.config.required;
        choose(root, state, {days: again ? [] : [day], preset: ""}, !again);
    } else if (mode === "multiple") {
        const next = v.days.filter(function (d) { return d !== day; });
        if (next.length === v.days.length) next.push(day);
        next.sort(function (a, b) { return a - b; });
        choose(root, state, {days: next, preset: ""}, false);
    } else if (state.anchor === null || day < state.anchor) {
        // A range's first day waits for its last, and the page hears nothing of it.
        state.anchor = day;
        state.hover = null;
        draw(root);
    } else {
        const start = state.anchor;
        state.anchor = state.hover = null;
        choose(root, state, {days: [start, day], preset: ""}, true);
    }
}

// ----- A datetime picker's times ------------------------------------------------------------------------

function endTimes(v: Value, time: TimeConfig): (number | null)[] {
    const times = v.times || [], defaults = time.defaults || [];
    return [0, 1].map(function (i) {
        const kept = times[i];
        return kept !== null && kept !== undefined ? kept : defaults[i] !== undefined ? defaults[i] : null;
    });
}

// A moment's day: with a time it is the value at once, and the popup stays; the chosen day again is no day.
function pickMomentDay(root: Element, state: State, v: Value, day: number, time: TimeConfig): void {
    if (v.days[0] === day) {
        state.pending = {days: [], preset: "", times: (v.times || []).slice()};
        draw(root);
        return;
    }
    const next: Value = {days: [day], preset: "", times: [endTimes(v, time)[0]]};
    if (!holds(root, state) && next.times![0] !== null) {
        commit(root, state, next);
        draw(root);
    } else {
        state.pending = next;
        draw(root);
    }
}

// A time picked for one end: with the day there, a moment's is the value at once and closes the popup.
function pickTime(root: Element, state: State, slot: number, minute: number | null): void {
    const v = shown(state);
    const times = (v.times || []).slice();
    times[slot] = minute;
    const next: Value = {days: v.days.slice(), preset: "", times};
    if (state.config.mode !== "range" && !holds(root, state) && next.days.length && minute !== null) {
        commit(root, state, next);
        setShown(popupOf(root), false);
    } else {
        state.pending = next;
    }
    draw(root);
}

// Each end's day and time, when the picker holds a whole value with its end after its start.
function whole(state: State): boolean {
    const v = shown(state), t = state.config.time!;
    if (state.anchor !== null || writeValue(state.config, v) === "") return false;
    const times = v.times || [];
    const off = v.days.some(function (d, i) { return timeOff(t, d, times[i]!, isoOf); });
    return !off && !endsTooSoon(state);
}

// A range whose end is not after its start.
function endsTooSoon(state: State): boolean {
    const v = shown(state), times = v.times || [];
    if (state.config.mode !== "range" || state.anchor !== null || v.days.length !== 2) return false;
    const [a, b] = [times[0], times[1]];
    return a !== null && a !== undefined && b !== null && b !== undefined && v.days[1] * 1440 + b <= v.days[0] * 1440 + a;
}

function rowsOf(host: Element | null): HTMLElement[] {
    return host ? Array.prototype.slice.call(host.querySelectorAll("[role=option][data-time]")) : [];
}

function slotOf(el: Element): number {
    return Number(el.getAttribute(SLOT) || "0");
}

// The column, the time fields and their lists, Select and a range's message, for what is chosen now.
function drawTimes(root: Element, state: State): void {
    const t = state.config.time;
    if (!t) return;
    const v = shown(state), times = v.times || [];
    root.querySelectorAll<HTMLElement>("[" + PART + "=times], [" + PART + "=time-list]").forEach(function (list) {
        const slot = slotOf(list);
        const day = state.anchor !== null ? null : v.days[slot] !== undefined ? v.days[slot] : null;
        const chosen = times[slot] !== undefined ? times[slot]! : null;
        const rows = rowsOf(list);
        const listed = rows.map(function (r) { return minutesOf(r.getAttribute("data-time") || ""); });
        const start = startMinute(listed, chosen, t.openTo, nowMinutes(), function (m) { return timeOff(t, day, m, isoOf); });
        const column = list.getAttribute(PART) === "times";
        rows.forEach(function (row, i) {
            const m = listed[i];
            const on = m === chosen;
            (row as HTMLButtonElement).disabled = timeOff(t, day, m, isoOf);
            set(row, "aria-selected", on ? "true" : "false");
            set(row, "data-selected", on ? "" : null);
            set(row, "data-rask-time-start", m === start ? "" : null);
            if (column) {
                set(row, "tabindex", m === start ? "0" : "-1");
            } else {
                const check = row.querySelector("[data-checked] svg");
                if (check) check.classList.toggle("hidden", !on);
            }
        });
    });
    root.querySelectorAll<HTMLElement>(TIME).forEach(function (field) {
        const slot = slotOf(field), chosen = times[slot];
        const words = field.querySelector<HTMLElement>("[" + PART + "=time-text]");
        if (words) drawTimeWords(words, chosen === undefined ? null : chosen, t);
        const group = field.querySelector("[data-rask-segments]");
        if (group && !group.contains(root.ownerDocument.activeElement)) {
            refillParts(group, chosen === null || chosen === undefined ? "" : hhmm(chosen));
        }
    });
    const confirm = part(root, "confirm") as HTMLButtonElement | null;
    if (confirm) confirm.disabled = !whole(state);
    const error = part(root, "error");
    if (error) error.hidden = !endsTooSoon(state);
}

// A time field's button says its time, or "Time".
function drawTimeWords(words: HTMLElement, chosen: number | null, t: TimeConfig): void {
    const shownWords = words.firstElementChild as HTMLElement | null;
    if (!shownWords) return;
    if (chosen === null) {
        if (shownWords.hasAttribute("data-ui-time-picker-placeholder")) return;
        const placeholder = el("span", t.placeholderClass);
        placeholder.setAttribute("data-ui-time-picker-placeholder", "");
        placeholder.textContent = t.placeholder;
        shownWords.replaceWith(placeholder);
        return;
    }
    const text = formatTime(chosen, t.pattern, t.am, t.pm, t.timeSeparator);
    if (shownWords.hasAttribute("data-ui-time-picker-placeholder")) {
        const box = el("div");
        box.setAttribute("dir", "auto");
        box.textContent = text;
        shownWords.replaceWith(box);
    } else if (shownWords.textContent !== text) {
        shownWords.textContent = text;
    }
}

// The column opens with its start row two rows down from its top, as Flux scrolls it.
function scrollTimes(root: Element): void {
    const list = part(root, "times");
    const row = list ? list.querySelector<HTMLElement>("[data-rask-time-start]") : null;
    if (list && row) list.scrollTop = Math.max(0, row.offsetTop - 2 * row.offsetHeight);
}

// The column's arrows, Home and End: the focus walks the rows that can be picked and stops at either end.
function walkTimes(e: KeyboardEvent): void {
    const row = near(e.target, "[" + PART + "=times] [role=option]");
    const list = row ? near(row, "[" + PART + "=times]") : null;
    if (!row || !list) return;
    const rows = rowsOf(list).filter(function (r) { return !(r as HTMLButtonElement).disabled; });
    const at = rows.indexOf(row);
    const to = e.key === "ArrowDown" ? rows[at + 1] : e.key === "ArrowUp" ? rows[at - 1]
        : e.key === "Home" ? rows[0] : e.key === "End" ? rows[rows.length - 1] : undefined;
    if (e.key === "ArrowDown" || e.key === "ArrowUp" || e.key === "Home" || e.key === "End") {
        e.preventDefault();
        if (to) to.focus();
    }
}

// The next day that way which can be picked; none when the limits end the walk first.
function nextDay(state: State, from: number, by: number): number | null {
    const l = limits(state.config);
    for (let day = from + by, tries = 0; tries < 62; day += by, tries++) {
        if (day < l.min || day > l.max) return null;
        if (!blocked(state, day)) return day;
    }
    return null;
}

// The same day `by` months on, or that month's last where it has no such day.
function sameDay(day: number, by: number): number {
    const month = addMonths(day, by);
    return month + Math.min(parts(day).d, daysIn(month)) - 1;
}

function key(root: Element, state: State, e: KeyboardEvent): void {
    const by = e.key === "ArrowLeft" ? -1 : e.key === "ArrowRight" ? 1 : e.key === "ArrowUp" ? -7 : e.key === "ArrowDown" ? 7 : 0;
    const months = monthsShown(root, state);
    if (by) {
        const days = drawnDays(state, months);
        const from = tabStop(state, months, days);
        const to = nextDay(state, from, by);
        if (to === null) return;
        state.cursor = to;
        if (state.anchor !== null) state.hover = to;
        if (state.config.plain ? months.indexOf(addMonths(to, 0)) < 0 : days.indexOf(to) < 0) {
            // Out of the drawn weeks: the view follows the day, by as little as shows it.
            state.view = to < months[0] ? addMonths(to, 0) : addMonths(to, 1 - months.length);
        }
        draw(root, true);
        return;
    }
    if (state.config.plain) {
        // shadcn's: Home and End go to the ends of the week, the paging keys to the same day of another month, of another year with Shift.
        const from = tabStop(state, months, drawnDays(state, months));
        const inWeek = (parts(from).w - state.config.startDay + 7) % 7;
        const by = e.shiftKey ? 12 : 1;
        const to = e.key === "Home" ? from - inWeek : e.key === "End" ? from + 6 - inWeek
            : e.key === "PageUp" || e.key === "PageDown" ? sameDay(from, e.key === "PageUp" ? -by : by) : null;
        if (to === null) return;
        const lands = blocked(state, to) ? nextDay(state, to, to < from ? 1 : -1) : to;
        if (lands === null) return;
        state.cursor = lands;
        if (state.anchor !== null) state.hover = lands;
        if (months.indexOf(addMonths(lands, 0)) < 0) state.view = addMonths(lands, 0);
        draw(root, true);
        return;
    }
    // Flux pages a month on all four, with or without Shift, and lets go of the focus.
    const page = e.key === "Home" || e.key === "PageUp" ? -1 : e.key === "End" || e.key === "PageDown" ? 1 : 0;
    if (page) {
        state.view = addMonths(months[0], page);
        draw(root);
    }
}

// ----- Listening ---------------------------------------------------------------------------------------

function rootOf(target: EventTarget | null): HTMLElement | null {
    return near(target, ROOT);
}

function partOf(target: EventTarget | null): HTMLElement | null {
    return near(target, "[" + PART + "]");
}

if (page && typeof MutationObserver === "function") {
    new MutationObserver(function (records) {
        for (const record of records) {
            const root = (record.target as Element).closest(ROOT), state = root ? stateOf(root) : null;
            if (root && state) dress(root, state, monthsShown(root, state));
        }
    }).observe(page.documentElement, {subtree: true, attributes: true, attributeFilter: [DAYS]});
}

bind(ROOT, function (root) {
    const state = stateOf(root);
    return state ? writeValue(state.config, state.value) : "";
}, function (root, rendered) {
    // The page wrote a value of its own: the clear button, a typed date, its own code. Another value shows its month.
    const state = stateOf(root);
    if (!state) return;
    const value = readValue(rendered, state.config);
    if (writeValue(state.config, value) !== writeValue(state.config, state.value)) {
        // Another value shows its month; a day taken away (by a press or by the page) leaves the months where the reader is.
        state.view = value.days.length ? (state.config.forceOpenTo ? addMonths(value.days[0], 0) : null) : monthsShown(root, state)[0];
    }
    state.value = value;
    state.pending = null;
    state.anchor = state.hover = null;
    draw(root);
    drawText(root, state);
    drawPresets(root, state);
});

if (page) {
    listen("click", function (e) {
        const root = rootOf(e.target);
        const state = root ? stateOf(root) : null;
        if (!root || !state) return;
        const day = state.config.static ? null : near(e.target, "td[data-date] button");
        const at = partOf(e.target);
        const name = at ? at.getAttribute(PART) : null;
        if (day && name === "months") {
            pick(root, state, dayOf(day.closest("td")!.getAttribute("data-date") || ""));
        } else if (name === "previous" || name === "next") {
            const button = near(e.target, "button") as HTMLButtonElement | null;
            if (button && !button.disabled) {
                state.view = addMonths(monthsShown(root, state)[0], name === "next" ? 1 : -1);
                state.cursor = null;
                draw(root);
            }
        } else if (name === "today") {
            const today = dayOf(state.config.today);
            const months = monthsShown(root, state);
            if (months.some(function (m) { return parts(m).y === parts(today).y && parts(m).m === parts(today).m; })) {
                pick(root, state, today);
            } else {
                state.view = addMonths(today, 0);
                state.cursor = null;
                draw(root);
            }
        } else if (name === "presets") {
            const row = near(e.target, "[role=radio]");
            const range = row ? readValue(row.getAttribute("data-rask-calendar-range") || "") : null;
            if (row && range && range.days.length && row.getAttribute("value") !== "custom") {
                state.anchor = state.hover = null;
                state.view = null;
                choose(root, state, {days: range.days, preset: row.getAttribute("value") || ""}, true);
            }
        } else if (name === "confirm") {
            if (state.pending && (!state.config.time || whole(state))) commit(root, state, state.pending);
        } else if ((name === "times" || name === "time-list") && at) {
            const row = near(e.target, "[role=option][data-time]") as HTMLButtonElement | null;
            if (row && !row.disabled) pickTime(root, state, slotOf(at), minutesOf(row.getAttribute("data-time") || ""));
        }
    }, true);

    // A time typed into a datetime picker's field: whole, it is that end's time; half typed, the end has none.
    const typedTime = function (e: Event): void {
        const root = rootOf(e.target);
        const state = root ? stateOf(root) : null;
        const field = near(e.target, TIME);
        const group = near(e.target, "[data-rask-segments]");
        if (!root || !state || !field || !group || !state.config.time) return;
        const minute = minutesOf(partsValue(group));
        const chosen = (shown(state).times || [])[slotOf(field)];
        const next = isNaN(minute) ? null : minute;
        if (next !== (chosen === undefined ? null : chosen)) pickTime(root, state, slotOf(field), next);
    };
    listen("input", typedTime, true);
    listen("change", typedTime, true);

    listen("change", function (e) {
        const root = rootOf(e.target);
        const state = root ? stateOf(root) : null;
        const at = partOf(e.target);
        if (!root || !state || !at || !(e.target instanceof HTMLSelectElement)) return;
        const name = at.getAttribute(PART);
        const p = parts(monthsShown(root, state)[0]);
        if (name === "month") {
            state.view = monthOf(p.y, Number(e.target.value) - 1);
        } else if (name === "year") {
            state.view = monthOf(Number(e.target.value), p.m);
        } else if (name === "preset-select") {
            const row = presetRow(root, e.target.value);
            const range = row ? readValue(row.getAttribute("data-rask-calendar-range") || "") : null;
            if (range && range.days.length && e.target.value !== "custom") {
                choose(root, state, {days: range.days, preset: e.target.value}, true);
            }
            return;
        } else {
            return;
        }
        state.cursor = null;
        draw(root);
    }, true);

    // A whole date typed into the calendar's own inputs is a choice, as a pick is: its month shows, and the popup
    // stays open. Half typed, or a range's end before its start, it chooses nothing yet.
    const typedIn = function (e: Event): void {
        const root = rootOf(e.target);
        const state = root ? stateOf(root) : null;
        if (!root || !state || !near(e.target, INPUTS)) return;
        const typed = typedValue(root, state, inputFields(root));
        if (!typed || !typed.days.length || writeValue(state.config, typed) === writeValue(state.config, shown(state))) return;
        const bounds = limits(state.config);
        if (typed.days.some(function (d) { return d < bounds.min || d > bounds.max || unavailable(state.config, d); })) return;
        state.anchor = state.hover = state.cursor = null;
        state.view = null;
        choose(root, state, typed, false);
    };
    listen("input", typedIn, true);
    listen("change", typedIn, true);

    listen("keydown", function (e) {
        const root = rootOf(e.target);
        const state = root ? stateOf(root) : null;
        if (!root || !state || e.ctrlKey || e.altKey || e.metaKey) return;
        const at = partOf(e.target);
        if (at && at.getAttribute(PART) === "months" && near(e.target, "td[data-date] button")) {
            key(root, state, e);
        } else if (at && at.getAttribute(PART) === "times") {
            walkTimes(e);
        } else if ((e.key === "ArrowDown" || e.key === "ArrowUp") && near(e.target, "[popovertarget]")) {
            // The closed button opens the popup on the vertical arrows.
            const popup = popupOf(root);
            if (popup && !isShown(popup)) setShown(popup, true);
        }
    }, true);

    // The pointer draws the stretch a waiting range would end on.
    listen("mouseover", function (e) {
        const root = rootOf(e.target);
        const state = root ? stateOf(root) : null;
        const day = near(e.target, "td[data-date] button") as HTMLButtonElement | null;
        if (!root || !state || state.anchor === null || !day || day.disabled) return;
        const date = dayOf(day.closest("td")!.getAttribute("data-date") || "");
        if (state.hover !== date) {
            state.hover = date;
            draw(root);
        }
    }, true);

    // The popup opens on the month it was left on, as Flux's does — the chosen day's while nobody paged — drawn for
    // the width it opened at, measured once it shows; closing drops a choice nobody confirmed — but not on a phone,
    // whose sheet opens again with it. The chosen day is what the typed fields hold, sent or not: one typed since
    // shows its month; half filled, nothing is chosen and it opens on today.
    listen("beforetoggle", function (e) {
        const popup = e.target;
        const root = popup instanceof HTMLElement ? rootOf(popup) : null;
        const state = root ? stateOf(root) : null;
        if (!root || !state || popupOf(root) !== popup) return;
        if ((e as ToggleEvent).newState === "open") {
            const typed = typedValue(root, state);
            if (typed && writeValue(state.config, typed) !== writeValue(state.config, state.value)) {
                state.value = typed;
                state.pending = null;
                state.view = null;
            }
            state.cursor = state.anchor = state.hover = null;
            // Drawn before it shows as well, so it is placed (rask-place.ts) at the height it opens at.
            draw(root);
        } else {
            // A datetime picker drops what was held on a phone too.
            if (!narrow(root) || state.config.time) state.pending = null;
            state.anchor = state.hover = null;
            draw(root);
        }
    }, true);
    listen("toggle", function (e) {
        const popup = e.target;
        const root = popup instanceof HTMLElement ? rootOf(popup) : null;
        const state = root ? stateOf(root) : null;
        if (!root || !state || popupOf(root) !== popup || (e as ToggleEvent).newState !== "open") return;
        draw(root);
        drawPresets(root, state);
        scrollTimes(root);
    }, true);

    // A DAY TYPED BESIDE A CALENDAR (`data-rask-day-typed` on a text field, in one group with the button that opens it):
    // the down arrow opens the calendar with the focus on the day typed. The page reads the text, in the reader's own
    // form, so what was typed is sent first — the field is left for its button — and the calendar opens once the page
    // has answered and the calendar is on that day.
    let opens: (() => void) | null = null;
    whenQuiet(function () {
        const open = opens;
        opens = null;
        if (open) open();
    });
    listen("keydown", function (e) {
        opens = null;
        const field = near(e.target, "[data-rask-day-typed]");
        const button = field && field.closest("[role=group]")?.querySelector<HTMLElement>("button[popovertarget]:not(:disabled)");
        const panel = button && page!.getElementById(button.getAttribute("popovertarget") || "");
        if (e.key !== "ArrowDown" || e.ctrlKey || e.metaKey || e.shiftKey || !panel || isShown(panel)) return;
        e.preventDefault();
        const open = function (): void {
            setShown(panel, true);
            const day = panel.querySelector<HTMLElement>(ROOT + " button[tabindex='0']");
            if (day) day.focus();
        };
        button!.focus();
        // The change leaves at the end of this task.
        setTimeout(function () { if (isAwaiting()) opens = open; else open(); }, 0);
    }, true);
}
