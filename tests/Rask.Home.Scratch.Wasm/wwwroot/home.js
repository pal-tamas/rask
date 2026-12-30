// The lines that did it light up, in order: what is watched is the running app's own page (a field refused, a row that came).
(() => {
  let begun = null;
  const look = () => { const now = document.querySelector("[data-show]"); if (now && now !== begun && now.querySelector("[data-app]")) { begun = now; begin(now); } };
  new MutationObserver(look).observe(document.documentElement, {childList: true, subtree: true});
  look();
})();

function begin(show) {
  const still = matchMedia("(prefers-reduced-motion: reduce)");
  const kind = show.dataset.show, stage = show.querySelector("[data-app]"), caption = show.querySelector(".caption"), strip = show.querySelector(".strip");
  const make = (tag, text) => Object.assign(document.createElement(tag), {textContent: text});
  const lines = k => show.querySelectorAll(`.ln[data-k="${k}"]`);
  const STEP = 430, REST = 2600;
  let run = 0, idle;

  const wait = ms => new Promise(r => setTimeout(r, ms));
  const dark = () => show.querySelectorAll("[data-lit],[data-warm]").forEach(l => { l.removeAttribute("data-lit"); l.removeAttribute("data-warm"); });
  // Lines already passed stay a little lit until the way is told.
  const pass = () => show.querySelectorAll("[data-lit]").forEach(l => { l.removeAttribute("data-lit"); l.setAttribute("data-warm", ""); });
  const seen = k => [...lines(k)].every(l => { const r = l.getBoundingClientRect(); return r.top > 96 && r.bottom < innerHeight - 8; });

  function light(k, told) {
    pass();
    const at = lines(k);
    if (!at.length) return;
    at.forEach(l => l.setAttribute("data-lit", ""));
    const file_ = at[0].closest("[data-pane=todo],.other") ? "Todo.cs" : "TodosPage.cs";
    const words = [...at].map(l => l.textContent.trim()).join(" ").replace(/\( /g, "(");
    if (strip) {
      if (!told) return;
      const row = make("div", "");
      row.append(make("span", at[0].dataset.says), make("small", file_));
      strip.replaceChildren(make("code", words.replace(/^((public|static|sealed|partial|new|record) )+/, "")), row);
      strip.toggleAttribute("data-on", true);
    } else if (caption) {
      caption.replaceChildren(make("b", file_), "  " + at[0].dataset.says);
    }
    const pane = at[0].closest("[data-pane]");
    if (pane && getComputedStyle(show.querySelector(".tabs")).display !== "none") {
      file(pane.dataset.pane);
      const mid = at[0].offsetTop - pane.offsetTop - pane.clientHeight / 2 + at.length * 11;
      pane.scrollTo({top: Math.max(0, mid), behavior: still.matches ? "instant" : "smooth"});
    }
  }

  function file(name) {
    show.querySelectorAll("[data-pane]").forEach(p => p.toggleAttribute("data-on", p.dataset.pane === name));
    show.querySelectorAll("[data-file]").forEach(t => t.setAttribute("aria-selected", String(t.dataset.file === name)));
  }

  async function play(keys) {
    if (kind === "b") return; // its lines are lit by the scroll
    const mine = ++run;
    clearTimeout(idle);
    dark();
    // The strip brings a line to the reader where the line itself is out of sight.
    const told = keys.some(k => !seen(k));
    if (!told) strip?.removeAttribute("data-on");
    for (const k of keys) {
      if (mine !== run) return;
      light(k, told);
      await wait(STEP);
    }
    if (mine === run) idle = setTimeout(() => { if (mine === run) { dark(); strip?.removeAttribute("data-on"); } }, REST);
  }

  // What the app did, read off the app.
  show.addEventListener("input", e => { if (e.target.closest("[data-app]") && e.target.type === "text") { if (!lines("field")[0]?.hasAttribute("data-lit")) play(["field"]); } });
  show.addEventListener("change", e => { if (e.target.matches("[data-app] [type=checkbox]")) play(["tick", "ticked", "read", "list", "left"]); });
  // Rows that were planted, or came from somewhere else, are not the reader's doing.
  let touched = false, refused = false;
  for (const at of ["focusin", "pointerdown"]) stage.addEventListener(at, () => { touched = true; });
  new MutationObserver(changes => {
    if (!touched) return;
    const field = stage.querySelector("[data-slot=field]");
    const now = field?.dataset.invalid === "true";
    if (now && !refused) play(["rule", "field"]);
    refused = now;
    for (const c of changes) {
      for (const n of c.addedNodes) if (n.nodeType === 1 && n.matches("[data-slot=item]")) { n.setAttribute("data-fresh", ""); play(["save", "create", "read", "list", "left"]); return; }
      for (const n of c.removedNodes) if (n.nodeType === 1 && n.matches("[data-slot=item]")) { play(["remove", "gone", "read", "list", "left"]); return; }
    }
  }).observe(stage, {childList: true, subtree: true, attributes: true, attributeFilter: ["data-invalid"]});

  // The other way round: a line, and what it does.
  const PART = {field: "[data-slot=field]", rule: "[data-slot=field]", title: "[data-slot=field]", submit: "form>[data-slot=button]", list: "[data-slot=item-group]", row: "[data-slot=item]", left: ":scope>:last-child", tick: "[data-slot=item] label", ticked: "[data-slot=item] label", done: "[data-slot=item] label", remove: "[data-slot=item] [data-slot=button]", gone: "[data-slot=item] [data-slot=button]", form: "form"};
  show.addEventListener("click", e => {
    const line = e.target.closest("button.ln");
    if (line) {
      const mine = ++run;
      clearTimeout(idle);
      dark();
      light(line.dataset.k, true);
      stage.querySelectorAll("[data-glow]").forEach(g => g.removeAttribute("data-glow"));
      const part = PART[line.dataset.k] && stage.querySelector(PART[line.dataset.k]);
      part?.setAttribute("data-glow", "");
      setTimeout(() => part?.removeAttribute("data-glow"), 1100);
      idle = setTimeout(() => { if (mine === run) { dark(); strip?.removeAttribute("data-on"); } }, 3200);
    }
    const tab = e.target.closest("[data-file]");
    if (tab) file(tab.dataset.file);
    if (e.target.closest(".theme")) window.Rask.dark = !window.Rask.dark;
  });
  show.querySelector(".fold")?.addEventListener("change", e => show.querySelector("[data-woven]").toggleAttribute("data-folded", !e.target.checked));

  if (kind !== "b") return;
  // (b) The scroll does it: each step, once, by the app's own field and button.
  const steps = [...show.querySelectorAll(".step")];
  let done = -1, busy = Promise.resolve(), hands = false;
  stage.addEventListener("pointerdown", e => { if (e.isTrusted) hands = true; });
  stage.addEventListener("keydown", e => { if (e.isTrusted) hands = true; });
  const input = () => stage.querySelector("input[type=text]");
  const put = v => { const i = input(); Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "value").set.call(i, v); i.dispatchEvent(new Event("input", {bubbles: true})); };
  const typed = async words => { for (let n = 1; n <= words.length; n++) { if (hands) return; put(words.slice(0, n)); await wait(still.matches ? 0 : 22); } };
  const ACT = {
    type: () => typed("Buy bread, butter, milk, tea and a big cake"),
    leave: async () => { input().dispatchEvent(new Event("change", {bubbles: true})); input().dispatchEvent(new FocusEvent("blur")); await wait(300); },
    fix: async () => { await typed("Buy bread"); input().dispatchEvent(new Event("change", {bubbles: true})); await wait(200); stage.querySelector("form>[data-slot=button]").click(); await wait(300); },
  };
  const eye = new IntersectionObserver(seen => {
    for (const s of seen) if (s.isIntersecting) {
      const at = steps.indexOf(s.target);
      steps.forEach(x => x.toggleAttribute("data-now", x === s.target));
      ++run; dark();
      s.target.querySelectorAll(".ln").forEach(l => l.setAttribute("data-lit", ""));
      for (let n = done + 1; n <= at; n++) { const act = ACT[steps[n].dataset.act]; if (act && !hands) busy = busy.then(act); }
      done = Math.max(done, at);
    }
  }, {rootMargin: innerWidth < 1000 ? "-60% 0px -28% 0px" : "-45% 0px -45% 0px"});
  // Not before the reader moves: the app stands still until then.
  addEventListener("scroll", () => steps.forEach(s => eye.observe(s)), {once: true, passive: true});
}
