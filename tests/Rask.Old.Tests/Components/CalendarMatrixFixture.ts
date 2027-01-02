// Runs the browser's copy of what a calendar and a datetime picker write on their first paint — rask-hooks/calendar.ts's
// month rows and formatDay, rask-hooks/lib/datetime.ts's formatTime and unperiod — over the case table the C# test built, and
// reports each case's answer as a list of words, in the table's order.
//
//   args[0]  the table: "days" | "times" | "weeks"
//   args[1]  its cases, as JSON
//   args[2]  what the page hands the script for them: the calendar's `culture` (days), the datetime picker's
//            periods and time separator (times)
//
// CalendarScriptMatrixTests runs this on Jint and holds every answer to the one .NET wrote.
import {args, report} from "../../Rask.TestSupport/ScriptFixtures/fixture.js";
import {dayOf, formatDay, isoOf, isoWeek, weeksOf} from "../../../src/Rask.Core/Resources/rask-hooks/calendar.js";
import {formatTime, unperiod} from "../../../src/Rask.Core/Resources/rask-hooks/lib/datetime.js";

interface DayCase { iso: string; pattern: string; }
interface TimeCase { minutes: number; pattern: string; unperiod: boolean; }
interface WeekCase { month: string; startDay: number; fixedWeeks: boolean; }
interface TimeWords { am: string; pm: string; timeSeparator: string; }

type Culture = Parameters<typeof formatDay>[2];

const table = args[0] ?? "";
const cases = JSON.parse(args[1] ?? "[]") as unknown[];
const given = JSON.parse(args[2] ?? "null") as unknown;

function days(): string[][] {
    const culture = given as Culture;
    return (cases as DayCase[]).map((c) => [formatDay(dayOf(c.iso), c.pattern, culture)]);
}

function times(): string[][] {
    const words = given as TimeWords;
    return (cases as TimeCase[]).map((c) =>
        [formatTime(c.minutes, c.unperiod ? unperiod(c.pattern) : c.pattern, words.am, words.pm, words.timeSeparator)]);
}

function weeks(): string[][] {
    return (cases as WeekCase[]).map((c) =>
        weeksOf(dayOf(c.month), c.startDay, c.fixedWeeks).map((week) => isoWeek(week) + ":" + week.map(isoOf).join(" ")));
}

const run: Record<string, () => string[][]> = {days, times, weeks};
if (!(table in run)) {
    throw new Error("no table '" + table + "': days, times or weeks");
}
report(run[table]());
