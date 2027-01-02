// What the app's first frame does to the fields of a page the publish wrote: one the app never listens to stays as the reader left it, one it listens to shows
// what the app holds. The C# test (TakeOverTests) runs this on Jint.

import {report} from "../../Rask.TestSupport/ScriptFixtures/fixture.js";
import {morph} from "../../../src/Rask.Core/Resources/rask-morph.js";
import {asDom, installStubGlobals, type StubControl} from "./stub-dom.js";

// `around` is what stands around the field in the frame: a fieldset with a handler of its own hears the field too.
function makeInput(attrs: Record<string, string>, around: Record<string, string> = {}): StubControl {
    const a = new Map(Object.entries(attrs));
    const hears = (selector: string) => [...a.keys(), ...Object.keys(around)].some(name => selector.includes(`[${name}]`));
    return {
        closest: (selector: string) => hears(selector) ? {} : null,
        nodeType: 1, nodeValue: null, nodeName: "INPUT", tagName: "INPUT", parentNode: null, previousSibling: null, nextSibling: null, firstChild: null,
        textContent: "", value: a.get("value") ?? "", checked: a.has("checked"),
        hasAttribute: (n: string) => a.has(n), getAttribute: (n: string) => a.get(n) ?? null,
        setAttribute: (n: string, v: string) => a.set(n, String(v)), removeAttribute: (n: string) => a.delete(n),
        get attributes() { return [...a.entries()].map(([name, value]) => ({name, value})); }
    };
}

installStubGlobals({activeElement: {nodeType: 1, nodeName: "BODY", tagName: "BODY"}, createElement: () => makeInput({})});

// The reader turns the box, or types; then the frame comes, which says what the publish said where it is not told otherwise.
function box(attrs: Record<string, string>, takeOver: boolean, frame = attrs, around: Record<string, string> = {}): boolean {
    const live = makeInput({type: "checkbox", ...attrs});
    live.checked = !live.checked;
    morph(asDom(live), asDom(makeInput({type: "checkbox", ...frame}, around)), false, takeOver);
    return live.checked;
}

function field(attrs: Record<string, string>, takeOver: boolean, frame = attrs): string {
    const live = makeInput({type: "text", value: "", ...attrs});
    live.value = "typed";
    morph(asDom(live), asDom(makeInput({type: "text", value: "", ...frame})), false, takeOver);
    return live.value;
}

const heard = {"data-rask-on-change": "h0"};

report({
    tickedStays: box({}, true),
    untickedStays: !box({checked: ""}, true),
    laterFrameRules: !box({}, false),
    heardBoxIsTheApps: !box(heard, true),
    heardAroundIsTheApps: !box({}, true, {}, heard),
    newsWins: box({checked: ""}, true, {}) === false && box({}, true, {checked: ""}) === true,
    textStays: field({}, true) === "typed",
    heardTextIsTheApps: field(heard, true) === "",
    newTextWins: field({}, true, {value: "the app's"}) === "the app's"
});
