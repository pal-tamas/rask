// Script fixture for rask-hooks/leave.ts — when a form that asks before it is left (data-rask-confirm-leave)
// counts as unsaved.
//
// The guard listens on the document as it is imported, so the page it finds is made first: a document that
// keeps its listeners and its forms, a window that says what listens for `beforeunload`, and an observer the
// fixture fires by hand, as the browser would after a render changed an attribute. The C# test
// (ConfirmLeaveClientTests) runs this on Jint and asserts what it reports.

import {report} from "../../Rask.TestSupport/ScriptFixtures/fixture.js";

type Heard = (e: Raised) => void;

// An event as the guard reads one: what it was raised on, and whether a listener refused it.
interface Raised {
    target: unknown;
    key?: string;
    cancelable: boolean;
    defaultPrevented: boolean;
    preventDefault(): void;
    stopImmediatePropagation(): void;
}

const heard: Record<string, Heard[]> = {};
const onWindow = new Set<string>();
const heardOnWindow: Record<string, Heard[]> = {};
let observed: (() => void) | null = null;

// An element as the guard reads one: its attributes, and the elements it is inside.
class Stub {
    // A dialog's: whether it is showing, and how many times something closed it.
    open = false;
    closed = 0;
    // A field's: what it was drawn with and what it holds.
    defaultValue = "";
    value = "";

    constructor(readonly tag: string, readonly attributes: Record<string, string>, readonly parent: Stub | null = null) {
    }

    // The guarded forms inside this one.
    querySelectorAll(selector: string): Stub[] {
        return forms.filter((form) => form !== this && form.matches(selector) && form.inside(this));
    }

    querySelector(): Stub | null { return null; }

    inside(other: Stub): boolean { return this.parent === other || (!!this.parent && this.parent.inside(other)); }

    dispatchEvent(): boolean { return true; }

    close(): void { this.open = false; this.closed++; }

    hasAttribute(name: string): boolean { return name in this.attributes; }

    getAttribute(name: string): string | null { return name in this.attributes ? this.attributes[name] : null; }

    removeAttribute(name: string): void { delete this.attributes[name]; }

    // `form[a]` or `[a]`: the nearest element, this one included, of that tag (when one is named) that
    // carries every attribute named.
    matches(selector: string): boolean {
        const tag = selector.match(/^\w+/);
        const named = selector.match(/[\w-]+(?=])/g) || [];
        return (!tag || tag[0] === this.tag) && named.every((name) => name in this.attributes);
    }

    closest(selector: string): Stub | null {
        return this.matches(selector) ? this : this.parent ? this.parent.closest(selector) : null;
    }
}

const forms: Stub[] = [];
const byId: Record<string, Stub> = {};

const page = globalThis as unknown as Record<string, unknown>;
page.window = globalThis;
page.Element = Stub;
page.location = {href: "https://app.test/edit"};
page.addEventListener = function (type: string, listener: Heard) { onWindow.add(type); (heardOnWindow[type] ||= []).push(listener); };
page.removeEventListener = function (type: string) { onWindow.delete(type); };
let answer = false;
let asked = 0;
page.confirm = function () { asked++; return answer; };
page.MutationObserver = class {
    constructor(changed: () => void) { observed = changed; }
    observe(): void { /* fired by the fixture */ }
};
page.document = {
    documentElement: new Stub("html", {}),
    addEventListener(type: string, listener: Heard) { (heard[type] ||= []).push(listener); },
    querySelectorAll(selector: string) { return forms.filter((form) => form.matches(selector)); },
    querySelector(selector: string) { return forms.find((form) => form.matches(selector)) || null; },
    getElementById(id: string) { return byId[id] || null; },
};

const {unsavedMessage} = await import("../../../src/Rask.Core/Resources/rask-hooks/leave.js");

const doc = page.document as Document;

// Raised on `target`, as every listener on the window, then on the document, hears it; true when one refused it.
function raise(type: string, target: Stub, key?: string): boolean {
    let stopped = false;
    const event: Raised = {
        target, key, cancelable: true, defaultPrevented: false,
        preventDefault() { this.defaultPrevented = true; },
        stopImmediatePropagation() { stopped = true; },
    };
    for (const listener of [...(heardOnWindow[type] || []), ...(heard[type] || [])]) {
        if (stopped) break;
        listener(event);
    }
    return event.defaultPrevented;
}

// The reader types `text` into a field (or back to what it was drawn with) and the browser raises `input`.
function typed(field: Stub, text = "changed"): Stub {
    field.value = text;
    raise("input", field);
    return field;
}

function guarded(message: string, inside: Stub | null = null): Stub {
    const form = new Stub("form", {"data-rask-confirm-leave": message}, inside);
    forms.push(form);
    return form;
}

// The page drew the form again: an attribute came or went, and the browser tells whoever watches.
function render(form: Stub, name: string, value: string | null): void {
    if (value === null) delete form.attributes[name]; else form.attributes[name] = value;
    if (observed) observed();
}

// Nothing typed, nothing chosen: nothing to lose.
let form = guarded("Leave the yard?");
const untouched = unsavedMessage(doc);

// A list the page draws: the pick raised no `input`, and the page says so on the form.
render(form, "data-rask-edited", "");
const afterAPick = unsavedMessage(doc);
const closingTheTabAsks = onWindow.has("beforeunload");

// The submit the page accepted carried the pick: the mark goes with the render that says saved.
raise("submit", form);
render(form, "data-rask-saved", "1");
render(form, "data-rask-edited", null);
const afterTheSave = unsavedMessage(doc);

// Typed into as well, and saved: both are saved. A pick after that is unsaved again.
forms.length = 0;
form = guarded("Leave the yard?");
const name = new Stub("input", {}, form);
typed(name);
const afterTyping = unsavedMessage(doc);
render(form, "data-rask-edited", "");
raise("submit", form);
render(form, "data-rask-saved", "1");
render(form, "data-rask-edited", null);
const typedAndPickedThenSaved = unsavedMessage(doc);
render(form, "data-rask-edited", "");
const pickedAgain = unsavedMessage(doc);

// Typed and typed back to what the form opened with: nothing is lost, and the tab does not ask.
forms.length = 0;
form = guarded("Leave the yard?");
const revert = new Stub("input", {}, form);
revert.defaultValue = "Notes";
revert.value = "Notes";
typed(revert, "Notes and more");
const beforeTypingBack = unsavedMessage(doc);
typed(revert, "Notes");
const afterTypingBack = unsavedMessage(doc);

// A submit the page refused changes nothing on the form: the pick is still unsaved.
forms.length = 0;
form = guarded("Leave the yard?");
render(form, "data-rask-edited", "");
raise("submit", form);
const afterARefusedSubmit = unsavedMessage(doc);

// A list's search field and a calendar's month are in the form and are none of its data: they say so, on the
// field or around it, and what is typed or chosen there loses nothing. The field beside them still counts.
forms.length = 0;
form = guarded("Leave the yard?");
const search = new Stub("input", {"data-rask-unguarded": ""}, new Stub("div", {}, form));
const month = new Stub("select", {}, new Stub("div", {"data-rask-unguarded": ""}, form));
typed(search);
month.value = "x"; raise("change", month);
const afterSearching = unsavedMessage(doc);
const {unasked} = await import("../../../src/Rask.Core/Resources/rask-owned.js");
unasked(function () { typed(new Stub("input", {}, form)); });
const afterTheRuntimeWroteAField = unsavedMessage(doc);
typed(new Stub("input", {}, form));
const afterTypingBesideTheSearch = unsavedMessage(doc);

// A form that does not ask is not asked about, whatever the page says of it.
forms.length = 0;
forms.push(new Stub("form", {"data-rask-edited": ""}));
const aFormThatDoesNotAsk = unsavedMessage(doc);

// A form in a modal: closing the modal is leaving it. Untouched, Escape closes it unasked.
forms.length = 0;
const dialog = new Stub("dialog", {});
dialog.open = true;
form = guarded("Leave the yard?", dialog);
const escapeUntouchedRefused = raise("keydown", new Stub("input", {}, form), "Escape");

// Typed into: Escape and a press outside ask, and the reader who stays keeps the dialog and the edits.
typed(new Stub("input", {}, form));
const inTheDialog = unsavedMessage(dialog as unknown as Element);
const escapeRefused = raise("keydown", new Stub("input", {}, form), "Escape");
const pressOutsideRefused = raise("cancel", dialog);
const askedWhileStaying = asked;
const stillOpen = dialog.open;

// The reader lets it go: it closes, and nothing it held is asked about again.
answer = true;
raise("cancel", dialog);
const closedOnceLetGo = dialog.closed;
dialog.open = true;
const afterLettingGo = unsavedMessage(doc);

// Typed into again, then closed by the page (a render, not the reader): a form in a closed dialog holds nothing.
typed(new Stub("input", {}, form));
dialog.open = false;
const inAClosedDialog = unsavedMessage(doc);

// Cancel (Mégse) is the reader's answer: pressed, the form it stands in is let go, and nothing asks.
forms.length = 0;
form = guarded("Leave the yard?");
typed(new Stub("input", {}, form));
const beforeCancel = unsavedMessage(doc);
raise("click", new Stub("a", {"data-rask-discard": ""}, new Stub("div", {}, form)));
const afterCancel = unsavedMessage(doc);

// A value only the page heard chosen (`data-rask-edited`), even after a submit it refused: Cancel lets that go too.
forms.length = 0;
form = guarded("Leave the yard?");
render(form, "data-rask-edited", "");
raise("submit", form);
const pickedBeforeCancel = unsavedMessage(doc);
raise("click", new Stub("a", {"data-rask-discard": ""}, new Stub("div", {}, form)));
const pickedAfterCancel = unsavedMessage(doc);

// In a dialog, Cancel closes it without asking.
forms.length = 0;
const cancelDialog = new Stub("dialog", {});
cancelDialog.open = true;
byId.x = cancelDialog;
form = guarded("Leave the yard?", cancelDialog);
typed(new Stub("input", {}, form));
const askedBeforeDialogCancel = asked;
const dialogCancelRefused = raise("click", new Stub("button", {"data-rask-discard": "", "commandfor": "x", "command": "close"}, cancelDialog));
const askedByDialogCancel = asked - askedBeforeDialogCancel;

report({
    beforeCancel,
    afterCancel,
    pickedBeforeCancel,
    pickedAfterCancel,
    dialogCancelRefused,
    askedByDialogCancel,
    escapeUntouchedRefused,
    inTheDialog,
    escapeRefused,
    pressOutsideRefused,
    askedWhileStaying,
    stillOpen,
    closedOnceLetGo,
    afterLettingGo,
    inAClosedDialog,
    untouched,
    afterAPick,
    closingTheTabAsks,
    afterTheSave,
    afterTyping,
    typedAndPickedThenSaved,
    pickedAgain,
    afterARefusedSubmit,
    beforeTypingBack,
    afterTypingBack,
    aFormThatDoesNotAsk,
    afterSearching,
    afterTheRuntimeWroteAField,
    afterTypingBesideTheSearch,
});
