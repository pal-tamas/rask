// Script fixture for the whole page a connection is sent when it replaces one (MorphCatchUpTests).
//
// The fields stand where the reader left them: typed into or ticked, never sent, focus elsewhere. Each is morphed
// against a render that repeats what was rendered for it before, and against one that changed it — once as a
// catch-up, once as any other whole page.

import {report} from "../../Rask.TestSupport/ScriptFixtures/fixture.js";
import {morph} from "../../../src/Rask.Core/Resources/rask-morph.js";
import {asDom, installStubGlobals, type StubControl} from "./stub-dom.js";

function makeInput(attrs: Record<string, string>): StubControl {
    const a = new Map(Object.entries(attrs));
    const el = {
        nodeType: 1,
        nodeValue: null,
        nodeName: "INPUT",
        tagName: "INPUT",
        parentNode: null,
        previousSibling: null,
        nextSibling: null,
        firstChild: null,
        textContent: "",
        value: a.get("value") ?? "",
        checked: a.has("checked"),
        hasAttribute: (n: string) => a.has(n),
        getAttribute: (n: string) => a.get(n) ?? null,
        setAttribute: (n: string, v: string) => a.set(n, String(v)),
        removeAttribute: (n: string) => a.delete(n),
        get attributes() {
            return [...a.entries()].map(([name, value]) => ({name, value}));
        }
    };
    return el as unknown as StubControl;
}

installStubGlobals({
    activeElement: {nodeType: 1, nodeName: "BUTTON", tagName: "BUTTON"},
    createElement: () => makeInput({})
});

function typed(catchUp: boolean, rendered: string): string {
    const note = makeInput({id: "note", value: ""});
    note.value = "half a thought";
    morph(asDom(note), asDom(makeInput({id: "note", value: rendered})), catchUp);
    return note.value;
}

// Rendered ticked, unticked by the reader.
function ticked(catchUp: boolean, rendered: boolean): boolean {
    const box = makeInput({id: "box", type: "checkbox", checked: ""});
    box.checked = false;
    morph(asDom(box), asDom(makeInput(rendered ? {id: "box", type: "checkbox", checked: ""} : {id: "box", type: "checkbox"})), catchUp);
    return box.checked;
}

// A select rendered on "a", on which the reader chose "b"; what it holds after the page is morphed in. `news`: this render marks "c". The stub has no children to
// walk, so the attribute that says so moves the mark, as the walk over the options would.
function chosen(catchUp: boolean, takeOver: boolean, attrs: Record<string, string>, news: boolean): string {
    const marked = new Set(["a"]);
    const options = ["a", "b", "c"].map(value => ({value, selected: value === "b", disabled: false, hasAttribute: (n: string) => n === "selected" && marked.has(value)}));
    const make = (own: Record<string, string>) => {
        const select = makeInput(own) as unknown as Record<string, unknown>;
        const set = select.setAttribute as (n: string, v: string) => void;
        return Object.defineProperties(select, {
            nodeName: {value: "SELECT"}, tagName: {value: "SELECT"}, closest: {value: () => "data-rask-on-change" in own ? {} : null}, options: {value: options}, multiple: {value: false},
            setAttribute: {value: (n: string, v: string) => { if (n === "data-news") { marked.clear(); marked.add("c"); } set(n, v); }},
            selectedIndex: {get: () => options.findIndex(o => o.selected), set: (i: number) => options.forEach((o, at) => { o.selected = at === i; })}
        }) as unknown as StubControl;
    };
    morph(asDom(make(attrs)), asDom(make(news ? {...attrs, "data-news": ""} : attrs)), catchUp, takeOver);
    return options.filter(o => o.selected).map(o => o.value).join();
}

const heard = {"data-rask-on-change": "h0"};

report({
    selectCatchUpRepeats: chosen(true, false, heard, false),
    selectCatchUpChanges: chosen(true, false, heard, true),
    selectPageRepeats: chosen(false, false, {}, false),
    selectTakeOverRepeats: chosen(false, true, {}, false),
    selectTakeOverChanges: chosen(false, true, {}, true),
    selectTakeOverHeard: chosen(false, true, heard, false),
    catchUpRepeats: typed(true, ""),
    catchUpChanges: typed(true, "from the server"),
    pageRepeats: typed(false, ""),
    catchUpRepeatsTick: ticked(true, true),
    pageRepeatsTick: ticked(false, true)
});
