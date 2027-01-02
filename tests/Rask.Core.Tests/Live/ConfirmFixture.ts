// Script fixture for rask-confirm.ts — whether an action that asks first (`.Confirm`) may go.
//
// The browser's dialogs are stood in for by a window whose confirm() and prompt() answer what the fixture says
// and remember what they were asked. The C# test (ConfirmClientTests) runs this on Jint and asserts what it reports.

import {report} from "../../Rask.TestSupport/ScriptFixtures/fixture.js";

class Stub {
    clicks = 0;
    readonly submittedBy: unknown[] = [];
    isConnected = true;

    constructor(readonly attributes: Record<string, string>) {
    }

    getAttribute(name: string): string | null { return name in this.attributes ? this.attributes[name] : null; }

    click(): void { this.clicks++; }

    requestSubmit(by?: unknown): void { this.submittedBy.push(by ?? null); }
}

const asked: string[] = [];
let answer: boolean | string | null = true;
const page = globalThis as unknown as Record<string, unknown>;
page.window = globalThis;
page.confirm = function (question: string) { asked.push("confirm:" + question); return answer === true; };
page.prompt = function (question: string) { asked.push("prompt:" + question); return answer; };

const {confirmed, submitConfirmed} = await import("../../../src/Rask.Core/Resources/rask-confirm.js");
const el = (attributes: Record<string, string>) => new Stub(attributes) as unknown as Element;
const settled = () => new Promise<void>(function (resolve) { setTimeout(resolve, 400); });

// Whether a press of an element with these attributes goes: at once, or — said yes to in the browser's dialog, which
// held the page — pressed again once the page has caught up: no page lands here, so at the end of the window.
async function goes(attributes: Record<string, string>): Promise<boolean> {
    const stub = new Stub(attributes);
    const now = confirmed(stub as unknown as Element);
    await settled();
    return now || stub.clicks === 1;
}

const plain = confirmed(el({}));
const askedOfPlain = asked.length;

answer = true;
const accepted = await goes({"data-rask-confirm": "Delete the partner?"});
answer = false;
const dismissed = await goes({"data-rask-confirm": "Delete the partner?"});

// A yes in the browser's dialog: the press it held is not sent; the same button is pressed once the page settled.
answer = true;
const held = new Stub({"data-rask-confirm": "Delete the well?"});
const heldPressGoes = confirmed(held as unknown as Element);
const pressedBeforeTheTaskEnds = held.clicks;
await settled();
const pressedAgainAfterYes = held.clicks;

const prompt = {"data-rask-confirm": "Type the name", "data-rask-confirm-expect": "Acme"};
answer = "Acme";
const typedExactly = await goes(prompt);
answer = "acme";
const typedInAnotherCase = await goes(prompt);
answer = null;
const promptCancelled = await goes(prompt);

asked.length = 0;
answer = false;
const form = el({"data-rask-confirm": "Send the order?"});
const button = el({"data-rask-confirm": "Really?"});
const formSaidNo = submitConfirmed(form, button);
const askedWhenTheFormSaidNo = asked.slice();
asked.length = 0;
answer = true;
const bothSaidYes = submitConfirmed(form, button);
const askedWhenBothSaidYes = asked.slice();
const noSubmitter = submitConfirmed(el({}), null);

// With Ui.Confirm on the page the hook answers through the seam: the browser is not asked, and a yes makes the
// action again — the same press, or the same submit by the same button.
type Again = () => void;
const seam = (globalThis as unknown as {__raskHookSeam: Record<string, unknown>}).__raskHookSeam;
const inDialog: string[] = [];
const agains: Again[] = [];
seam.confirm = function (_el: Element, question: string, expect: string | null, again: Again) {
    inDialog.push(question + "|" + expect);
    agains.push(again);
    return false;
};
asked.length = 0;
const press = new Stub({"data-rask-confirm": "Delete it?", "data-rask-confirm-expect": "Acme"});
const pressWaitsForTheDialog = confirmed(press as unknown as Element);
agains[0]();
await settled();
const pressedAgain = press.clicks;
const order = new Stub({"data-rask-confirm": "Send the order?"});
const sender = new Stub({});
const submitWaitsForTheDialog = submitConfirmed(order as unknown as Element, sender as unknown as Element);
agains[1]();
await settled();
const resubmittedBySameButton = order.submittedBy.length === 1 && order.submittedBy[0] === sender;
const browserAskedWithDialog = asked.slice();
seam.confirm = function () { return null; };
answer = true;
const withoutDialogBrowserAsks = await goes({"data-rask-confirm": "No dialog here?"});
const browserAskedWithoutDialog = asked.slice();
// A button that runs a handler: the host is told which handler of which page the question is about — before the
// browser's own dialog, which stops the page — and a yes over a button that has left is asked of the host by its question.
const sent: Record<string, unknown>[] = [];
const {setHost} = await import("../../../src/Rask.Core/Resources/rask-host.js");
const {pageApplied} = await import("../../../src/Rask.Core/Resources/rask-batch.js");
setHost({send: function (event) { sent.push(event as Record<string, unknown>); }, inRoot: () => true});
const handled = {"data-rask-confirm": "Delete the row?", "data-rask-on-click": "h1"};
let toldBeforeAsking = 0;
page.confirm = function () { toldBeforeAsking = sent.length; return true; };
const row = new Stub(handled);
confirmed(row as unknown as Element);
row.isConnected = false;
await settled();
const nativeSent = sent.map(function (event) { return event.type + ":" + event.id + ":" + (event.asks ?? event.asked); });
const pressedAfterItLeft = row.clicks;

// In the kit's dialog a question over a page that stays as it is sends nothing; the first page drawn under it does.
sent.length = 0;
let open = true;
page.document = {querySelector: () => ({closest: () => ({open})})};
seam.confirm = function () { return false; };
confirmed(new Stub(handled) as unknown as Element);
const sentWhileQuiet = sent.length;
pageApplied({});
pageApplied({v: 3});
const sentOnceDrawn = sent.map(function (event) { return event.type; });
sent.length = 0;
confirmed(new Stub(handled) as unknown as Element);
open = false;
pageApplied({v: 4});
const sentAfterNo = sent.length;
delete seam.confirm;

report({
    toldBeforeAsking,
    nativeSent,
    pressedAfterItLeft,
    sentWhileQuiet,
    sentOnceDrawn,
    sentAfterNo,
    inDialog,
    pressWaitsForTheDialog,
    pressedAgain,
    submitWaitsForTheDialog,
    resubmittedBySameButton,
    browserAskedWithDialog,
    withoutDialogBrowserAsks,
    browserAskedWithoutDialog,
    plain,
    askedOfPlain,
    accepted,
    dismissed,
    heldPressGoes,
    pressedBeforeTheTaskEnds,
    pressedAgainAfterYes,
    typedExactly,
    typedInAnotherCase,
    promptCancelled,
    formSaidNo,
    askedWhenTheFormSaidNo,
    bothSaidYes,
    askedWhenBothSaidYes,
    noSubmitter,
});
