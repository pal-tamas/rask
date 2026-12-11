// The data channel's client: a page's calls to the server over its live connection in data mode, and their answers.
//
// Transport-blind. The connection — the WebSocket, or the SSE stream plus POSTs — is handed in as a `send` once it is
// open and taken away when it ends; what comes down it is handed to `receive`. That keeps every rule here a plain
// function of plain inputs, which a script fixture can drive through a drop, a resend and a reply cut into parts.
//
// The wire (docs/architecture/live-rendering.md, "Data mode"):
//   up    {"type":"call","id","op","args","key"}  {"type":"query","id","op","args"}  {"type":"cancel","id"}
//   down  {"type":"ready","session","contract"}  {"type":"reply","id",ok|refused|fault|unknown}
//         {"type":"part","id","seq","of","data"}  {"type":"rebuild","contract"}
//
// A call is held (rask-resend.ts, createPending) from the moment it is made until it is answered or cancelled, and
// everything held goes again, in order, each time the server says `ready` — the first time and after every drop. A
// write carries a key drawn once, so the server answers a write it already ran from memory instead of running it again.

import { createPending } from "./rask-resend.js";

/** What a call answered. `cancelled` is the page's own: the server never answers a cancelled call. */
export type Reply =
    | { ok: unknown }
    | { refused: { kind: string; sentence: string } }
    | { fault: { reference: string } }
    | { unknown: true }
    | { cancelled: true };

/** One call in flight. */
export interface Call {
    readonly id: number;
    readonly reply: Promise<Reply>;
    /** Stops waiting: the server is told, the call is not sent again, and `reply` answers `{cancelled: true}`. */
    cancel(): void;
}

export interface ChannelOptions {
    /** The contract the page was built against; the server tells a page with another one to rebuild. */
    readonly contract: string;
    /** The page cookie, echoed in the hello: the own-page proof. */
    proof(): string | null;
    /** A fresh key for a write; `crypto.randomUUID()` unless given. */
    newKey?(): string;
    /** The largest frame the page wants; a larger reply comes in parts. */
    readonly limit?: number;
    /** The server answers another contract: the page has to load the new build. */
    rebuild(serverContract: string): void;
}

export interface Channel {
    /** The socket's hello: `mode:"data"`, the proof, the contract, and the channel to come back to. */
    hello(): string;
    /** The same, as the headers an SSE stream's GET carries. */
    helloHeaders(): Record<string, string>;
    /** A connection opened: what is held goes on it once the server says `ready`. */
    opened(send: (message: string) => void): void;
    /** The connection ended: nothing is sent until the next one is ready. */
    closed(): void;
    /** A frame the server sent. */
    receive(message: string): void;
    /** A call that may write: runs after the writes made before it, once per key. */
    call(op: string, args: unknown): Call;
    /** A read: runs at once, beside everything. */
    query(op: string, args: unknown): Call;
    /** The channel the server named, which the next hello asks to come back to. */
    readonly session: string | null;
    /** How many calls wait for an answer. */
    readonly waiting: number;
}

interface Parts {
    of: number;
    count: number;
    pieces: string[];
}

export function createChannel(options: ChannelOptions): Channel {
    const pending = createPending();
    const answers = new Map<number, (reply: Reply) => void>();
    const parts = new Map<number, Parts>();
    let nextId = 0;
    let session: string | null = null;
    let send: ((message: string) => void) | null = null;
    let ready = false;

    const newKey = options.newKey ?? (() => crypto.randomUUID());

    function start(type: "call" | "query", op: string, args: unknown): Call {
        const id = ++nextId;
        const frame: Record<string, unknown> = {type, id, op, args: args ?? null};
        if (type === "call") frame.key = newKey();
        const message = JSON.stringify(frame);

        const reply = new Promise<Reply>((resolve) => answers.set(id, resolve));
        pending.add(id, message);
        if (ready && send) send(message);

        return {
            id,
            reply,
            cancel() {
                if (!pending.settle(id)) return;
                parts.delete(id);
                if (ready && send) send(JSON.stringify({type: "cancel", id}));
                answer(id, {cancelled: true});
            },
        };
    }

    function answer(id: number, reply: Reply): void {
        const resolve = answers.get(id);
        answers.delete(id);
        if (resolve) resolve(reply);
    }

    function replied(frame: Record<string, unknown>): void {
        const id = frame.id;
        // A reply for a call no longer held — cancelled, or answered on the connection before — is said once only.
        if (typeof id !== "number" || !pending.settle(id)) return;
        parts.delete(id);
        if ("ok" in frame) answer(id, {ok: frame.ok});
        else if (frame.refused && typeof frame.refused === "object") answer(id, {refused: frame.refused as {kind: string; sentence: string}});
        else if (frame.fault && typeof frame.fault === "object") answer(id, {fault: frame.fault as {reference: string}});
        else answer(id, {unknown: true});
    }

    function piece(frame: Record<string, unknown>): void {
        const {id, seq, of, data} = frame;
        if (typeof id !== "number" || typeof seq !== "number" || typeof of !== "number" || typeof data !== "string") return;
        if (!pending.has(id) || seq < 0 || seq >= of) return;

        let held = parts.get(id);
        if (!held || held.of !== of) {
            held = {of, count: 0, pieces: new Array<string>(of)};
            parts.set(id, held);
        }

        if (held.pieces[seq] === undefined) {
            held.pieces[seq] = data;
            held.count++;
        }

        if (held.count === of) {
            parts.delete(id);
            receive(held.pieces.join(""));
        }
    }

    function receive(message: string): void {
        let frame: unknown;
        try {
            frame = JSON.parse(message);
        } catch {
            return;
        }

        if (!frame || typeof frame !== "object") return;
        const f = frame as Record<string, unknown>;
        switch (f.type) {
            case "ready":
                if (typeof f.session === "string") session = f.session;
                ready = true;
                if (send) for (const held of pending.again()) send(held);
                break;
            case "reply":
                replied(f);
                break;
            case "part":
                piece(f);
                break;
            case "rebuild":
                ready = false;
                options.rebuild(typeof f.contract === "string" ? f.contract : "");
                break;
        }
    }

    function helloFields(): Record<string, unknown> {
        const fields: Record<string, unknown> = {proof: options.proof() ?? "", contract: options.contract};
        if (session) fields.session = session;
        if (options.limit) fields.limit = options.limit;
        return fields;
    }

    return {
        hello() {
            return JSON.stringify({type: "hello", mode: "data", ...helloFields()});
        },
        helloHeaders() {
            const fields = helloFields();
            const headers: Record<string, string> = {
                "Rask-Mode": "data",
                "rask-page": String(fields.proof),
                "Rask-Contract": options.contract,
            };
            if (session) headers["Rask-Session"] = session;
            if (options.limit) headers["Rask-Limit"] = String(options.limit);
            return headers;
        },
        opened(next) {
            send = next;
            ready = false;
        },
        closed() {
            send = null;
            ready = false;
            // A reply cut short by the drop comes whole again: the call is sent again.
            parts.clear();
        },
        receive,
        call: (op, args) => start("call", op, args),
        query: (op, args) => start("query", op, args),
        get session() {
            return session;
        },
        get waiting() {
            return pending.size;
        },
    };
}
