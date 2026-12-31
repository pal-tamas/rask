// A questionnaire: one question at a time, its answers, what is asked for before the next one, the keys. All of it is shadcn's own code
// (lib/questionnaire.tsx, generated: the components of @shadcn/react, run by lib/react-components.ts); this file is where they stand.
//
// Each element of it says `data-rask-questionnaire="<component> <props as JSON>"`, the form `Root`. A control the page holds says
// `"held":true`: what it holds is read off the control, which the page writes. Two hidden fields, there where the page listens, hear
// the question shown (`data-rask-questionnaire-now`, in the form) and an answer coming or going (`data-rask-questionnaire-status`, in an
// item); `data-rask-questionnaire-state`, in the progress, hears its numbers as JSON. The progress says its words by
// `data-rask-questionnaire-words="Question {0} of {1}"`.

import {page} from "../rask-owned.js";
import * as components from "./lib/questionnaire.js";
import {parts, Parts, React} from "./lib/react-components.js";

const PART = "data-rask-questionnaire";
const ROOT = "form[" + PART + "]";

const running = new Map<HTMLElement, Parts>();

function tell(within: Element, field: string, value: string): void {
    const input = Array.from(within.children).find(function (el) { return el.hasAttribute(field); }) as HTMLInputElement | undefined;
    if (input && input.value !== value) {
        input.value = value;
        input.dispatchEvent(new Event("change", {bubbles: true}));
    }
}

// One function for each element, whatever it says: a component takes another one for a change.
const told = new WeakMap<Element, (value: string) => void>();

function telling(el: Element, field: string): (value: string) => void {
    if (!told.has(el)) told.set(el, function (value) { tell(el, field, value); });
    return told.get(el)!;
}

// What the page wrote on an element itself, its id and its names, which its component is told of as props. What it is at first is drawn too.
const STATE = /^aria-(?:hidden|invalid|value(?:min|max|now|text))$/;
const wrote = new WeakMap<Element, {[name: string]: string}>();

function writtenOn(el: Element): {[name: string]: string} {
    let names = wrote.get(el);
    if (!names) {
        names = {};
        for (const {name, value} of Array.from(el.attributes)) if (name === "id" || name.startsWith("aria-") && !STATE.test(name)) names[name] = value;
        wrote.set(el, names);
    }
    return names;
}

// The questions as they were read, the same object while the page says the same.
const read = new WeakMap<Element, {said: string; props: {[name: string]: any}}>();

function saidBy(el: HTMLElement): {component: (props: object) => unknown; props: object} | null {
    const said = el.getAttribute(PART)!;
    const name = said.split(" ", 1)[0];
    const component = (components as unknown as {[name: string]: (props: object) => unknown})["Questionnaire" + name];
    let kept = read.get(el);
    if (!kept || kept.said !== said) {
        kept = {said, props: {...writtenOn(el), ...JSON.parse(said.slice(name.length + 1) || "{}")}};
        read.set(el, kept);
    }
    const {held, ...props} = kept.props;
    if (name === "Root") props.onItemChange = telling(el, "data-rask-questionnaire-now");
    if (name === "Item") props.onStatusChange = telling(el, "data-rask-questionnaire-status");
    if (name === "Choice" && held) props.checked = el.querySelector("input")!.checked;
    if (name === "Input" && held) props.value = (el as HTMLInputElement).value;
    if (name === "Progress") {
        const words = el.getAttribute("data-rask-questionnaire-words");
        return {
            component(own) {
                return component({...own, render(drawn: {[name: string]: any}, state: {current: number; total: number}) {
                    const line = state.total && words ? words.replace("{0}", String(state.current)).replace("{1}", String(state.total)) : undefined;
                    tell(el, "data-rask-questionnaire-state", JSON.stringify(state));
                    return React.createElement("div", {...drawn, "aria-valuetext": line, children: drawn.children === true ? undefined : line});
                }});
            },
            props,
        };
    }
    return {component, props};
}

if (page && typeof MutationObserver === "function") {
    const doc = page;
    const all = function (): void {
        running.forEach(function (one, root) {
            if (!root.isConnected) {
                running.delete(root);
                one.stop();
            }
        });
        doc.querySelectorAll<HTMLElement>(ROOT).forEach(function (root) {
            const one = running.get(root);
            if (one) one.again(); else start(root);
        });
    };
    const start = function (root: HTMLElement): void {
        running.set(root, parts(root, "[" + PART + "]", saidBy));
        // What is refused goes no further: the page is told of a form whose questions are answered.
        root.addEventListener("submit", function (e) { if (e.defaultPrevented) e.stopPropagation(); });
        // A control the page holds has changed: its component is asked again, once the page has had its say.
        // A tick is told by `input` and then by `change`, and what is queued by the first runs before the second: asked again there, the
        // component would write the tick away it has not heard of yet.
        ["input", "change"].forEach(function (type) {
            root.addEventListener(type, function (e) {
                if (type === "input" && e.target instanceof HTMLInputElement && /^(?:checkbox|radio)$/.test(e.target.type)) return;
                queueMicrotask(function () { running.get(root)?.again(); });
            });
        });
    };
    if (doc.readyState === "loading") doc.addEventListener("DOMContentLoaded", all); else all();
    new MutationObserver(all).observe(doc.documentElement, {subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: [PART, "checked", "value"]});
}
