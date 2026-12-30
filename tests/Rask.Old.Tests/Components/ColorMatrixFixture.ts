// Runs rask-hooks/color.ts's arithmetic — the colour of three channels, of the area's and sliders' HSV, of the browser's
// computed text, and each way it is written — over the case table the C# test built, and reports each case's answer
// as a list of words and numbers, in the table's order.
//
//   args[0]  the table: "channels" | "hsv" | "computed"
//   args[1]  its cases, as JSON (a hue of null is NaN, which JSON cannot hold)
//   args[2]  the formats, as data-rask-color names them
//
// ColorScriptMatrixTests runs this on Jint and holds every answer to UiColorValue's.
import {args, report} from "../../Rask.TestSupport/ScriptFixtures/fixture.js";
import {cssOf, formatOf, fromComputed, fromRgb, hexOf} from "../../../src/Rask.Core/Resources/rask-hooks/color.js";
import type {Hsv} from "../../../src/Rask.Core/Resources/rask-hooks/color.js";

interface ChannelCase { r: number; g: number; b: number; a: number; }
interface HsvCase { h: number | null; s: number; v: number; a: number; }
interface ComputedCase { computed: string; }

type Answer = (string | number)[];

const table = args[0] ?? "";
const cases = JSON.parse(args[1] ?? "[]") as unknown[];
const formats = JSON.parse(args[2] ?? "[]") as string[];

function written(c: Hsv): Answer {
    return [...formats.map((format) => formatOf(c, format)), cssOf(c), hexOf(c)];
}

// NaN goes out as JSON's null, which the C# reads back as NaN.
function read(c: Hsv): Answer {
    return [c.h, c.s, c.v, c.a, ...written(c)];
}

const run: Record<string, () => Answer[]> = {
    channels: () => (cases as ChannelCase[]).map((c) => read(fromRgb(c.r, c.g, c.b, c.a))),
    hsv: () => (cases as HsvCase[]).map((c) => written({h: c.h === null ? NaN : c.h, s: c.s, v: c.v, a: c.a})),
    computed: () => (cases as ComputedCase[]).map((c) => read(fromComputed(c.computed))),
};
if (!(table in run)) {
    throw new Error("no table '" + table + "': channels, hsv or computed");
}
report(run[table]());
