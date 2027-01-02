// The page's word on a control the browser turns by itself: a row's selected tab, a disclosure open or closed.
//
// The control's attribute says `<turn> <word>`. A new turn is the page changing it itself; the same turn is the answer to
// what the reader did, which may come late and is not shown.

function wordOf(said: string | null): [string, string | null] {
    const cut = said ? said.indexOf(" ") : -1;
    return cut < 0 ? ["", null] : [said!.slice(0, cut), said!.slice(cut + 1)];
}

/**
 * What a control does with the page's word on it: `null` when it is the answer to something the reader did (taken out
 * of `told`, with every answer owed before it), else the word to show.
 */
export function pageSays(before: string | null, after: string | null, told: string[]): string | null {
    const [turn, name] = wordOf(after);
    if (name === null) {
        return null;
    }
    const echo = turn === wordOf(before)[0] ? told.indexOf(name) : -1;
    if (echo >= 0) {
        told.splice(0, echo + 1);
        return null;
    }
    told.length = 0;
    return name;
}
