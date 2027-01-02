// Script fixture for the parts of the runtime's behaviour hooks that are pure: how a mask shapes text and
// where it leaves the caret, which characters a one-time-code cell accepts, the safe-area triangle towards a
// submenu, and the registry of attributes a hook holds against the morph.
//
// Everything a browser has to prove — pointers, focus, the top layer — is in RuntimeHook*Tests of
// Rask.Server.E2E.Tests. The C# test (RuntimeHookShapingTests) runs this on Jint and asserts what it reports.

import {report} from "../../Rask.TestSupport/ScriptFixtures/fixture.js";
import {COPIED_MS} from "../../../src/Rask.Core/Resources/rask-field.js";
import {maskPattern} from "../../../src/Rask.Core/Resources/rask-hooks/mask.js";
import {maskMoney, readsAsMoney, settleMoney} from "../../../src/Rask.Core/Resources/rask-hooks/money.js";
import {otpChars} from "../../../src/Rask.Core/Resources/rask-hooks/otp.js";
import {safeArea} from "../../../src/Rask.Core/Resources/rask-menu.js";
import {disown, own, ownsAttr, ownsChecked} from "../../../src/Rask.Core/Resources/rask-owned.js";
import {listsKey, rove} from "../../../src/Rask.Core/Resources/rask-keys.js";
import {scrollBy} from "../../../src/Rask.Core/Resources/rask-focus.js";
import {dragFraction, dragText} from "../../../src/Rask.Core/Resources/rask-hooks/lib/drag.js";
import {provides} from "../../../src/Rask.Core/Resources/rask-requires.js";
import {daysIn, pastedDate, pivotYear, segmentDigit, yearDigit} from "../../../src/Rask.Core/Resources/rask-hooks/segments.js";
import {beside, lineOf, nearestRow, sameBox, sizeText} from "../../../src/Rask.Core/Resources/rask-hooks/plot.js";
import {progressOf} from "../../../src/Rask.Core/Resources/rask-upload.js";
import {framed, landing} from "../../../src/Rask.Core/Resources/rask-place.js";
import {filtered, fold} from "../../../src/Rask.Core/Resources/rask-hooks/list.js";
import {stepFrom, typeAhead} from "../../../src/Rask.Core/Resources/rask-menu-keys.js";
import {places, released} from "../../../src/Rask.Core/Resources/rask-hooks/slides.js";
import {handedBack} from "../../../src/Rask.Core/Resources/rask-hover.js";

// Flux UI's own select: the seven options of its listbox, and the three of its "create" combobox.
const plain = (label: string) => ({label, keywords: null as string | null, keep: false});
const industries = ["Photography", "Design services", "Web development", "Accounting", "Legal services", "Consulting", "Other"].map(plain);
const projects = ["Branding", "Analytics", "Security"].map(plain);
const shown = (text: string, rows: {label: string; keywords: string | null; keep: boolean}[]): string[] =>
    rows.filter((_, i) => !filtered(text, rows, null).hidden[i]).map((row) => row.label);
const names = industries.map((row) => row.label);

// A 192 by 290 panel under a 126 by 40 trigger at (x, y) in a 1920 by 1080 viewport: Flux's first popover.
function lands(x: number, y: number, place = "bottom start 5 0", w = 192, h = 290, vw = 1920, vh = 1080, rtl = false): (number | null)[] {
    const to = landing(place, {x, y, w: 126, h: 40}, w, h, vw, vh, rtl);
    return [to.x, to.y, to.cap];
}

// A menu button and the menu it opens, as handedBack sees them: a row inside the popover, a button on the page.
const trigger = {} as Node;
const row = {} as Node;
const menu = {contains: (node: Node) => node === row} as unknown as Element;
const inMenu = {closest: () => menu} as unknown as Pick<Element, "closest">;
const onPage = {closest: () => null} as unknown as Pick<Element, "closest">;

const phone = "(999) 999-9999";
const a = {} as Element;
const b = {} as Element;

own(a, "data-open");
const held = ownsAttr(a, "data-open");
const otherName = ownsAttr(a, "class");
const otherElement = ownsAttr(b, "data-open");
disown(a, "data-open");
own(b, "checked");

report({
    copiedMs: COPIED_MS,
    pattern: {
        noisy: maskPattern("7a16x1234567890", phone),
        one: maskPattern("7", phone).value,
        three: maskPattern("716", phone).value,
        four: maskPattern("7161", phone).value,
        // "5" typed at index 3 of "(716) 123-4567": the caret was after it, at 4.
        inserted: maskPattern("(7156) 123-4567", phone, 4),
        letters: maskPattern("ab12cd", "aa-99").value,
        either: maskPattern("a1-b2!", "****").value,
        empty: maskPattern("", phone).value,
    },
    money: {
        steps: ["1", "123", "1234", "1234567", "1234567.", "1234567.8", "1234567.891"].map((t) => maskMoney(t, "").value),
        noisy: maskMoney("-12a.5.6", "").value,
        // "9" typed after the first digit of "1,234,567.89": the caret was after it, at 2.
        inserted: maskMoney("19,234,567.89", "", 2),
        european: maskMoney("1234567,891", ",.2").value,
        dots: ["12.5", "1 234.5", "0.05", ".5", "1.234", "1.234,56", "1.234.567", "-2.5", "12."].map((typed) => maskMoney(typed, ", 2").value)
            .concat(maskMoney("12.5", ",.2").value, maskMoney("12.5", ", 0").value),
        // What may be shaped though it came at once, and what stands as it came, in Hungarian and in English.
        reads: [
            ["12,34", "12.34", "1 234 567,8", "1\u00a0234,5", "-12,5", ",5", " 7 ", "1234567", "1.234,5", "1.234.567"].map((text) => readsAsMoney(text, ", 2=")),
            ["12,345", "1.23,5", "12 34", "\u221212,5", "12,5 Ft", "1,5E+05", "12-5", "-", "abc"].map((text) => readsAsMoney(text, ", 2=")),
            ["1,234.5", "12.34", "1234"].map((text) => readsAsMoney(text, "")),
            ["12,34", "1 234", "1.234,5", "1.5e3"].map((text) => readsAsMoney(text, "")),
        ],
        // Left as it was brought, no zero is added behind it.
        unsettled: ["12,345", "12,5 Ft"].map((text) => settleMoney(text, ", 2=")),
        whole: maskMoney("1234.5", ".,0").value,
        zeros: maskMoney("007", "").value,
        settled: [["10 000,5", ", 2="], ["10 000", ", 2="], ["10 000,", ", 2="], ["-3,456", ", 2="], ["7", ", 0="], ["", ", 2="], ["-", ", 2="], ["10 000,50", ", 10-"], ["10 000,0", ", 10-"], ["0,050", ", 10-"], ["1.50", ".,2"]]
            .map((t) => settleMoney(t[0], t[1])),
    },
    otp: {
        numeric: otpChars("98 76-5a4321", null, 6),
        alpha: otpChars("a1b2c3", "alpha", 6),
        alphanumeric: otpChars("a1-b2", "alphanumeric", 6),
    },
    // A flyout to the right of the pointer, and one to the left of it.
    area: {
        right: safeArea(100, 50, {left: 200, right: 400, top: 40, bottom: 140}),
        left: safeArea(300, 50, {left: 0, right: 200, top: 40, bottom: 140}),
    },
    keys: {
        listed: ["ArrowLeft", " ", "Home", "Enter", "a"].map((k) => listsKey("Arrows Space Home", k)),
        // Three radios: forward off the end, back off the start, and a group with none.
        rove: [rove(2, 1, 3), rove(0, -1, 3), rove(1, 1, 3), rove(0, 1, 0)],
        // A 100 px view at 200–300: a row above it, inside it, below it, and one taller than the view.
        scroll: [scrollBy(170, 200, 200, 300), scrollBy(230, 260, 200, 300), scrollBy(290, 320, 200, 300), scrollBy(250, 400, 200, 300)],
    },
    list: {
        fold: [fold("Österreich"), fold("CAFÉ au lait")],
        // Anywhere in the words, whatever the case; "é" finds every "e"; nothing typed hides nothing.
        search: [shown("CO", industries), shown("é", industries), shown("", industries), shown("zz", industries)],
        keywords: shown("apple", [{label: "Fruit", keywords: "apple orange pear", keep: false}, {label: "Drinks", keywords: "coffee tea juice", keep: false}]),
        kept: shown("zz", [plain("Design"), {label: "Something else", keywords: null, keep: true}]),
        // The create row of a list that waits for two letters: too short, long enough, an option's own name
        // (whatever its case and accents), and nothing typed. Then a list that always offers it, and one with none.
        create: ["n", "ne", "security", "Sécurity", ""].map((text) => filtered(text, projects, 2).create)
            .concat(filtered("", projects, -1).create, filtered("new", projects, null).create),
        // Over what is disabled, and stopping at either end; from no row (-1, or one past the last) to the nearest end.
        step: [stepFrom([false, true, false], 0, 1), stepFrom([false, true, false], 2, 1), stepFrom([false, false], -1, 1),
            stepFrom([false, false, true], 3, -1), stepFrom([true, false], 1, -1)],
        // A letter looks from the row after the cursor, the same letter again goes on, and letters typed
        // together are a prefix looked for from the cursor itself; a row that is off is nobody's.
        ahead: [typeAhead("l", "l", -1, names), typeAhead("le", "e", 4, names), typeAhead("d", "d", 1, names), typeAhead("dd", "d", 1, names),
            typeAhead("zz", "z", 0, names), typeAhead("a", "a", -1, names.map((name) => name === "Accounting" ? null : name))],
    },
    drag: {
        // A 220 px surface from 100 with an inset of 10: before the track, a quarter in, past its end; and no room at all.
        fractions: [dragFraction(90, 100, 220, 10), dragFraction(160, 100, 220, 10), dragFraction(400, 100, 220, 10), dragFraction(5, 0, 10, 5)],
        text: [dragText(1 / 3), dragText(2), dragText(-1)],
    },
    requires: [provides({EyeDropper: 1}, "EyeDropper"), provides({}, "EyeDropper"), provides({"a.b": 1}, "a.b"), provides({x: 1}, null)],
    progress: [progressOf(0, 0), progressOf(1, 8), progressOf(999, 1000), progressOf(5, 4)],
    slides: {
        one: places([0, 100, 200, 300, 400].map(function (start) { return {start, size: 100}; }), 100, "center"),
        three: places([0, 100, 200, 300, 400].map(function (start) { return {start, size: 100}; }), 300, "center"),
        few: places([0, 100, 200, 300, 400].map(function (start) { return {start, size: 100}; }).slice(0, 2), 300, "start"),
        none: places([], 300, "center"),
        slow: released([0, 100, 200], 0, 60, 0, 100),
        fast: released([0, 100, 200], 0, 20, 1, 100),
        back: released([0, 100, 200], 2, 190, -1, 100),
        past: released([0, 100, 200], 2, 200, 3, 100),
    },
    plot: {
        // Rows at 0, 0.5 and 1: just before a midpoint, exactly on it, just after it; and no rows.
        nearest: [nearestRow([0, 0.5, 1], 0.24), nearestRow([0, 0.5, 1], 0.25), nearestRow([0, 0.5, 1], 0.26), nearestRow([], 0.5)],
        // An 80 px box 10 px from a point, in a 400 px frame: after it while it fits, before it when it would not.
        beside: [beside(50, 80, 10, 400), beside(310, 80, 10, 400), beside(311, 80, 10, 400)],
        size: sizeText(300.004, 99.996),
        // A text's lines, a row each: a row's own, an empty one, a row past the last, and no row.
        lines: [lineOf("a\n\nc", 0), lineOf("a\n\nc", 1), lineOf("a\n\nc", 2), lineOf("a\n\nc", 3), lineOf("a\n\nc", -1)],
        // A field that says 313.33 by 104.44: the same box to a hundredth, to under half a pixel, and not.
        same: [sameBox("313.33 104.44", 313.34, 104.44), sameBox("313.33 104.44", 313.8, 104.44), sameBox("313.33 104.44", 313.83, 104.44), sameBox("313.33 104.44", 313.33, 104), sameBox("", 313.33, 104.44)],
    },
    segments: {
        // A first digit: 3 can only be March and is done; 1 waits. A second digit: 12 is done, and 13 starts again at 3.
        month: [segmentDigit("month", "", "3"), segmentDigit("month", "", "1"), segmentDigit("month", "1", "2"), segmentDigit("month", "1", "3")].map((r) => r.text + (r.done ? "." : "")),
        // "00" is January for a month, and still waiting for a day.
        zeros: [segmentDigit("month", "0", "0"), segmentDigit("day", "0", "0")].map((r) => r.text + (r.done ? "." : "")),
        hour: [segmentDigit("hour", "", "2"), segmentDigit("hour", "", "3"), segmentDigit("hour", "2", "3"), segmentDigit("minute", "", "6")].map((r) => r.text + (r.done ? "." : "")),
        year: ["2", "20", "202"].reduce((all: string[], typed) => all.concat(yearDigit(typed, "6").text + (yearDigit(typed, "6").done ? "." : "")), []),
        pivot: [pivotYear("26", 2026), pivotYear("46", 2026), pivotYear("47", 2026), pivotYear("5", 2026), pivotYear("202", 2026)],
        days: [daysIn(2), daysIn(2, 2025), daysIn(2, 2024), daysIn(2, 1900), daysIn(4), daysIn(12)],
        pasted: [pastedDate("2026-03-14", ["month", "day", "year"]), pastedDate("3/14/2026", ["month", "day", "year"]), pastedDate("14.03.2026", ["day", "month", "year"]), pastedDate("13/40/2026", ["month", "day", "year"]), pastedDate("tomorrow", ["month", "day", "year"])]
            .map((d) => d ? d["year"] + "-" + d["month"] + "-" + d["day"] : null),
    },
    // Every number is where Flux UI's own popover landed with its trigger held there (2026-10-13; the 5 px a panel
    // keeps from the edge counts in what fits since Flux 2.22, measured 2026-11-27).
    place: {
        fits: lands(800, 400),
        // No room under it: over it. And the last place it still fits under: its bottom edge 5 px over the viewport's.
        over: [lands(800, 840), lands(800, 740), lands(800, 741)],
        // Past the right edge: its end on the trigger's end. Within 5 px of the edge: turned the same.
        end: lands(1774, 400),
        near: lands(1727, 400),
        corner: lands(1694, 940),
        // An end-aligned one at the left edge turns to the start; a centred one is only slid.
        start: lands(40, 400, "bottom end 5 0"),
        centred: lands(10, 400, "bottom center 5 0"),
        // The offset is counted from the edge the panel is aligned to, so it turns with the alignment.
        offset: [lands(800, 400, "bottom start 5 32"), lands(1789, 400, "bottom start 5 32")],
        // Beside the trigger: to the other side when there is no room, and slid up from the bottom edge.
        beside: [lands(800, 400, "right center 5 0"), lands(1789, 400, "right center 5 0"), lands(800, 1035, "right center 5 0")],
        // Taller than the room: the roomier side, and that room less 5 px as its height.
        tall: [lands(800, 400, "bottom start 5 0", 192, 1292), lands(800, 540, "bottom start 5 0", 192, 1292), lands(800, 400, "right start 5 0", 192, 1292)],
        // A row's ⋯ menu of eighteen actions (Ui.RowActions: bottom end, offset -25) on a 390 by 600 phone, from a
        // row at the top, in the middle and at the bottom: under it or over it, never past either edge.
        rowMenu: [70, 300, 560].map((y) => landing("bottom end 5 -25", {x: 352, y, w: 32, h: 32}, 192, 692, 390, 600, false))
            .map((to) => [to.x, to.y, to.cap]),
        // What padding and border add to a held height: under content-box their sum, under border-box nothing.
        frame: [framed("content-box", ["5px", "5px", "1px", "1px"]), framed("border-box", ["5px", "5px", "1px", "1px"])],
        // A pixel taller than the room over it, 5 px from the edge: it no longer fits there and turns under the
        // trigger. As tall as the room: held to it. A pixel shorter: not.
        brim: [lands(800, 300, "top start 5 0", 192, 291), lands(800, 300, "top start 5 0", 192, 290), lands(800, 300, "top start 5 0", 192, 289)],
        // Wider than the viewport: its start edge 5 px in, the rest past the other edge.
        wide: lands(800, 400, "bottom start 5 0", 2534, 307),
        phone: [lands(259, 300, "bottom start 5 0", 192, 290, 390, 844), lands(100, 300, "bottom start 5 0", 480, 307, 390, 844)],
        // Right to left the start edge is the right one.
        rtl: lands(800, 400, "bottom start 5 0", 192, 290, 1920, 1080, true),
        // A menu at the pointer: a point for an anchor.
        pointer: [landing("bottom end 5 0", {x: 600, y: 300, w: 0, h: 0}, 200, 100, 1920, 1080, false),
            landing("bottom end 5 0", {x: 100, y: 1060, w: 0, h: 0}, 200, 100, 1920, 1080, false),
            // Taller than the viewport: held to the room under the pointer, as Flux 2.22's context menu is; and one
            // not to be held runs past the edge.
            landing("bottom end 5 0", {x: 600, y: 300, w: 0, h: 0}, 200, 1500, 1920, 1080, false),
            landing("bottom end 5 0", {x: 600, y: 300, w: 0, h: 0}, 200, 1500, 1920, 1080, false, true)].map((to) => [to.x, to.y, to.cap]),
    },
    owned: {held, otherName, otherElement, released: !ownsAttr(a, "data-open"), checked: ownsChecked(b)},
    // Focus on a tooltip's trigger: out of the menu it opened (a pick, Escape), from nowhere after a press (a click
    // outside, handed back by script); then the navigated cases — from nowhere after a key (the first Tab into a page,
    // a shortcut's focus()), a Tab from a button on the page, and a move between two rows of one popover.
    handed: [handedBack(trigger, inMenu, "press"), handedBack(trigger, inMenu, "key"), handedBack(trigger, null, "press"),
        handedBack(trigger, null, "key"), handedBack(trigger, onPage, "key"), handedBack(row, inMenu, "key")],
});
