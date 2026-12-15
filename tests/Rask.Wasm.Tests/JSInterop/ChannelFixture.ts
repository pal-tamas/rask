// Drives rask-channel.ts — the data channel's client — through what a real connection does to it: a hello, a drop,
// a reconnect, replies cut into parts, a cancel, another contract. Prints what it sent and what each call answered,
// as JSON for ChannelTests.

import {nextTask, report} from "../../Rask.TestSupport/ScriptFixtures/fixture.js";
import {createChannel, type Channel, type Reply} from "../../../src/Rask.Core/Resources/rask-channel.js";
import {createPending} from "../../../src/Rask.Core/Resources/rask-resend.js";

const results: Record<string, unknown> = {};

interface Wire {
    channel: Channel;
    sent: string[];
    rebuilt: string[];
    connect(): void;
}

function wire(limit?: number): Wire {
    let keys = 0;
    const sent: string[] = [];
    const rebuilt: string[] = [];
    const channel = createChannel({
        contract: "c1",
        proof: () => "page-proof",
        newKey: () => "k" + ++keys,
        limit,
        rebuild: (contract) => rebuilt.push(contract),
    });
    return {
        channel,
        sent,
        rebuilt,
        connect() {
            channel.opened((m) => sent.push(m));
            sent.push(channel.hello());
        },
    };
}

const settled = (call: { reply: Promise<Reply> }, into: Record<string, unknown>, name: string): void => {
    void call.reply.then((r) => {
        into[name] = r;
    });
};

async function main(): Promise<void> {
    // The hello says data mode, the proof and the contract; nothing leaves before the server says ready.
    {
        const w = wire(4096);
        w.connect();
        const early = w.channel.call("Save", {n: 1});
        const beforeReady = w.sent.length;
        w.channel.receive(JSON.stringify({type: "ready", session: "s1", contract: "c1"}));
        results.hello = {
            hello: JSON.parse(w.sent[0]),
            sentBeforeReady: beforeReady,
            afterReady: w.sent.slice(1).map((m) => JSON.parse(m)),
            session: w.channel.session,
            headers: w.channel.helloHeaders(),
            id: early.id,
        };
    }

    // A drop: what was not answered goes again on the next connection, in the order it was made, with the same id and
    // key, after the next ready — and the next hello asks for the same channel back.
    {
        const w = wire();
        const answers: Record<string, unknown> = {};
        w.connect();
        w.channel.receive(JSON.stringify({type: "ready", session: "s1", contract: "c1"}));
        const first = w.channel.call("Save", {n: 1});
        const second = w.channel.query("List", {page: 2});
        const third = w.channel.call("Delete", {n: 3});
        settled(first, answers, "first");
        settled(second, answers, "second");
        w.channel.receive(JSON.stringify({type: "reply", id: first.id, ok: "saved"}));
        w.channel.closed();
        const madeWhileDown = w.channel.call("Rename", {n: 4});
        w.sent.length = 0;
        w.connect();
        w.channel.receive(JSON.stringify({type: "ready", session: "s1", contract: "c1"}));
        // The same answer twice — the resend's and the original's — settles the call once.
        w.channel.receive(JSON.stringify({type: "reply", id: second.id, ok: [1, 2]}));
        w.channel.receive(JSON.stringify({type: "reply", id: second.id, ok: "late duplicate"}));
        await nextTask();
        results.resend = {
            hello: JSON.parse(w.sent[0]),
            again: w.sent.slice(1).map((m) => JSON.parse(m)),
            answers,
            waiting: w.channel.waiting,
            ids: [third.id, madeWhileDown.id],
        };
    }

    // Every kind of answer, and an op the server does not know.
    {
        const w = wire();
        const answers: Record<string, unknown> = {};
        w.connect();
        w.channel.receive(JSON.stringify({type: "ready", session: "s1", contract: "c1"}));
        const calls = ["ok", "refused", "fault", "unknown"].map((name) => {
            const c = w.channel.call("Op", {});
            settled(c, answers, name);
            return c;
        });
        w.channel.receive(JSON.stringify({type: "reply", id: calls[0].id, ok: null}));
        w.channel.receive(JSON.stringify({type: "reply", id: calls[1].id, refused: {kind: "Conflict", sentence: "Taken."}}));
        w.channel.receive(JSON.stringify({type: "reply", id: calls[2].id, fault: {reference: "K7WQ2MZP"}}));
        w.channel.receive(JSON.stringify({type: "reply", id: calls[3].id, unknown: true}));
        // Frames that are not frames are passed over.
        w.channel.receive("not json");
        w.channel.receive("42");
        w.channel.receive(JSON.stringify({type: "reply", id: "1", ok: 1}));
        await nextTask();
        results.kinds = {answers, waiting: w.channel.waiting};
    }

    // A cancelled call is told to the server, never sent again, and answers cancelled; cancelling twice says it once.
    {
        const w = wire();
        const answers: Record<string, unknown> = {};
        w.connect();
        w.channel.receive(JSON.stringify({type: "ready", session: "s1", contract: "c1"}));
        const read = w.channel.query("Slow", {});
        settled(read, answers, "read");
        read.cancel();
        read.cancel();
        w.channel.receive(JSON.stringify({type: "reply", id: read.id, ok: "too late"}));
        const sentAfterCancel = w.sent.slice(1).map((m) => JSON.parse(m));
        w.channel.closed();
        w.sent.length = 0;
        w.connect();
        w.channel.receive(JSON.stringify({type: "ready", session: "s1", contract: "c1"}));
        await nextTask();
        results.cancel = {sent: sentAfterCancel, again: w.sent.slice(1), answers, waiting: w.channel.waiting};
    }

    // A reply in parts, out of order and with a repeated piece, is one reply; parts of a call not held are dropped; a
    // drop mid-reply discards the pieces so far.
    {
        const w = wire(128);
        const answers: Record<string, unknown> = {};
        w.connect();
        w.channel.receive(JSON.stringify({type: "ready", session: "s1", contract: "c1"}));
        const big = w.channel.query("Big", {});
        settled(big, answers, "big");
        const text = JSON.stringify({type: "reply", id: big.id, ok: "é😀".repeat(40)});
        const cut = [text.slice(0, 30), text.slice(30, 61), text.slice(61)];
        const partOf = (seq: number): string => JSON.stringify({type: "part", id: big.id, seq, of: 3, data: cut[seq]});
        w.channel.receive(partOf(2));
        w.channel.receive(partOf(0));
        w.channel.receive(partOf(0));
        const beforeLast = w.channel.waiting;
        w.channel.receive(partOf(1));

        const torn = w.channel.query("Big", {});
        settled(torn, answers, "torn");
        const tornText = JSON.stringify({type: "reply", id: torn.id, ok: "whole"});
        w.channel.receive(JSON.stringify({type: "part", id: torn.id, seq: 0, of: 2, data: tornText.slice(0, 10)}));
        w.channel.closed();
        w.connect();
        w.channel.receive(JSON.stringify({type: "ready", session: "s1", contract: "c1"}));
        w.channel.receive(JSON.stringify({type: "part", id: torn.id, seq: 1, of: 2, data: tornText.slice(10)}));
        const tornAfterHalf = w.channel.waiting;
        w.channel.receive(JSON.stringify({type: "part", id: torn.id, seq: 0, of: 2, data: tornText.slice(0, 10)}));
        // Out of range and stray pieces change nothing.
        w.channel.receive(JSON.stringify({type: "part", id: 999, seq: 0, of: 1, data: "{}"}));
        w.channel.receive(JSON.stringify({type: "part", id: torn.id, seq: 5, of: 2, data: "x"}));
        await nextTask();
        results.parts = {answers, waitingBeforeLast: beforeLast, tornAfterHalf, waiting: w.channel.waiting, expected: "é😀".repeat(40)};
    }

    // Another contract: the page is told to rebuild, and nothing held is sent on that connection.
    {
        const w = wire();
        w.connect();
        w.channel.call("Save", {});
        w.channel.receive(JSON.stringify({type: "rebuild", contract: "c2"}));
        results.rebuild = {rebuilt: w.rebuilt, sent: w.sent.length, waiting: w.channel.waiting};
    }

    // The pending table on its own: insertion order, settle once.
    {
        const p = createPending();
        p.add(3, "c3");
        p.add(1, "c1");
        p.add(2, "c2");
        const settledOnce = p.settle(1);
        const settledTwice = p.settle(1);
        results.pending = {again: p.again(), size: p.size, settledOnce, settledTwice, has2: p.has(2), has1: p.has(1)};
    }

    report(results);
}

void main();
