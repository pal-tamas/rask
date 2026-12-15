// Script fixture for a press that POSTs — `data-rask-post`, the frame's sign-out (rask-post.ts): asked first through
// rask-confirm.ts, then posted as a plain form carrying the page's proof.
//
// The browser's confirm() is stood in for, a button is a stub whose click() is a fresh press through the same guard,
// and the document is a stub that keeps the form it is handed and counts its submits. No `URL` on the script host, so
// one is written here that knows just the two shapes pressed. The C# test (PostPressClientTests) runs this on Jint
// and asserts what it reports.

import {report} from "../../Rask.TestSupport/ScriptFixtures/fixture.js";

class StubElement {
}

const asked: string[] = [];
let answer = true;
const page = globalThis as unknown as Record<string, unknown>;
page.window = globalThis;
page.Element = StubElement;
page.confirm = function (question: string) { asked.push(question); return answer; };
page.location = {href: "https://app.test/drivers", origin: "https://app.test"};

class StubUrl {
    readonly origin: string;
    readonly href: string;

    constructor(raw: string, base: string) {
        const absolute = /^https?:\/\/[^/]+/.exec(raw);
        this.origin = absolute ? absolute[0] : /^https?:\/\/[^/]+/.exec(base)![0];
        this.href = absolute ? raw : this.origin + raw;
    }
}

page.URL = StubUrl;

const {setHost} = await import("../../../src/Rask.Core/Resources/rask-host.js");
setHost({send: () => undefined, inRoot: () => true});
const {post, postPress} = await import("../../../src/Rask.Core/Resources/rask-post.js");

type Press = { target: unknown; button: number; defaultPrevented: boolean; preventDefault(): void };

function press(target: unknown): Press {
    return {
        target, button: 0, defaultPrevented: false,
        preventDefault() { this.defaultPrevented = true; },
    };
}

class Poster extends StubElement {
    readonly tagName = "BUTTON";
    readonly isConnected = true;
    // Where each press that went posted to.
    readonly posted: string[] = [];

    constructor(readonly attributes: Record<string, string>) {
        super();
    }

    getAttribute(name: string): string | null { return name in this.attributes ? this.attributes[name] : null; }

    hasAttribute(name: string): boolean { return name in this.attributes; }

    closest(selector: string): Poster | null {
        return selector.indexOf("data-rask-post") >= 0 && this.hasAttribute("data-rask-post") ? this : null;
    }

    click(): void {
        const url = postPress(press(this) as unknown as MouseEvent);
        if (url) this.posted.push(url.href);
    }
}

const settled = () => new Promise<void>(function (resolve) { setTimeout(resolve, 400); });

// What a press on `button` posts: at once, or by the press a yes makes again once the page caught up.
async function posts(button: Poster): Promise<{ now: string | null; later: string[]; prevented: boolean }> {
    const first = press(button);
    const url = postPress(first as unknown as MouseEvent);
    await settled();
    return {now: url ? url.href : null, later: button.posted, prevented: first.defaultPrevented};
}

const plain = await posts(new Poster({"data-rask-post": "/kilepes"}));
const askedOfPlain = asked.length;

answer = false;
const refused = await posts(new Poster({"data-rask-post": "/kilepes", "data-rask-confirm": "Sign out?"}));
const askedWhenRefused = asked.slice();

asked.length = 0;
answer = true;
const accepted = await posts(new Poster({"data-rask-post": "/kilepes", "data-rask-confirm": "Sign out?"}));
const askedWhenAccepted = asked.slice();

const elsewhere = await posts(new Poster({"data-rask-post": "https://evil.test/steal"}));
const disabled = await posts(new Poster({"data-rask-post": "/kilepes", disabled: ""}));

// The form the browser submits: built on a stub document that keeps what it is handed.
interface Built { tag: string; method?: string; action?: string; hidden?: boolean; type?: string; name?: string; value?: string; children: Built[]; submitted: number }

const appended: Built[] = [];

function built(tag: string): Built & { appendChild(child: Built): void; submit(): void } {
    const node = {
        tag, children: [] as Built[], submitted: 0,
        appendChild(child: Built) { node.children.push(child); },
        submit() { node.submitted++; },
    };
    return node as Built & { appendChild(child: Built): void; submit(): void };
}

const doc = {
    createElement: built,
    body: {appendChild(child: Built) { appended.push(child); }},
};

post(doc as unknown as Document, new StubUrl("/kilepes", "https://app.test/") as unknown as URL, "proof-123");
const form = appended[0];
const field = form.children[0];

post(doc as unknown as Document, new StubUrl("/kilepes", "https://app.test/") as unknown as URL, null);
const withoutCookie = appended[1].children[0];

report({
    plainNow: plain.now,
    plainPrevented: plain.prevented,
    askedOfPlain,
    refusedNow: refused.now,
    refusedLater: refused.later,
    askedWhenRefused,
    acceptedNow: accepted.now,
    acceptedLater: accepted.later,
    askedWhenAccepted,
    elsewhereNow: elsewhere.now,
    disabledNow: disabled.now,
    disabledPrevented: disabled.prevented,
    formTag: form.tag,
    formMethod: form.method,
    formAction: form.action,
    formHidden: form.hidden,
    formSubmitted: form.submitted,
    fieldType: field.type,
    fieldName: field.name,
    fieldValue: field.value,
    fieldsInForm: form.children.length,
    valueWithoutCookie: withoutCookie.value,
});
