// The lines that did it light up, in order. What is watched is the running app's own page: a field refused, a row that came.
// It is there before the app: a line can be pressed while the app still loads, and what the app then draws over the page is begun with again.
(() => {
  let begun = null, again = null;
  const look = () => {
    const show = document.querySelector("[data-show]");
    if (show && show !== begun && show.querySelector("[data-app] form")) { begun = show; again = begin(show); }
  };
  new MutationObserver(look).observe(document.documentElement, {childList: true, subtree: true});
  // The mark of a page nobody has taken over yet: with it goes what this script had put on the page.
  const waits = new MutationObserver(() => {
    if (document.documentElement.hasAttribute("data-rask-prerendered")) return;
    waits.disconnect();
    look();
    again?.();
  });
  // How much of the app is here: a slow line takes its time, and a wheel that only turns says nothing.
  const tick = setInterval(() => {
    if (!document.documentElement.hasAttribute("data-rask-prerendered")) { clearInterval(tick); return; }
    const here = performance.getEntriesByType("resource").reduce((sum, r) => sum + (r.name.includes("/_framework/") ? r.encodedBodySize : 0), 0);
    const count = document.querySelector("[data-show] .count");
    if (count && here > 0 && document.querySelector("[data-show] .loading")) count.textContent = (here / 1e6).toFixed(1) + " MB";
  }, 300);
  if (document.documentElement.hasAttribute("data-rask-prerendered")) waits.observe(document.documentElement, {attributes: true, attributeFilter: ["data-rask-prerendered"]});
  look();
})();

function begin(show) {
  const TIME = 200, EASE = "cubic-bezier(.22,.8,.24,1)", STEP = 640;
  const still = matchMedia("(prefers-reduced-motion: reduce)");
  const wide = matchMedia("(min-width: 768px)"), both = matchMedia("(min-width: 1280px)");
  const one = s => show.querySelector(s);
  const stage = one(".stage"), app = one(".app"), twin = one(".twin"), saying = one(".saying"), count = one(".count"), way = one(".way");
  const line = k => one(`.ln[data-k="${k}"]`);
  let run = 0, pressed = null;

  // Where a line is told in the app, too. A row that is gone has no place any more.
  const last = () => [...app.querySelectorAll("[data-slot=item]")].at(-1);
  let row = null;
  const its = s => { if (row === false) return null; const at = row?.isConnected ? row : last(); return s ? at?.querySelector(s) : at; };
  const PART = {
    field: () => app.querySelector("[data-slot=field]"), rule: () => app.querySelector("[data-slot=field]"), title: () => app.querySelector("[data-slot=field]"), model: () => app.querySelector("[data-slot=field]"),
    form: () => app.querySelector("form"), submit: () => app.querySelector("form>[data-slot=button]"), save: () => app.querySelector("form>[data-slot=button]"),
    list: () => app.querySelector("ul"), left: () => app.lastElementChild, row: () => its(), create: () => its(),
    tick: () => its(), done: () => its(), complete: () => its(), reopen: () => its(), remove: () => its("[data-slot=button]"), gone: () => its("[data-slot=button]"),
  };

  // A light that is on glides to its next place; one that was off comes up where it is needed.
  function put(light, x, y, w, h) {
    if (!light.hasAttribute("data-on")) { light.setAttribute("data-set", ""); }
    light.style.transform = `translate(${x}px,${y}px)`;
    light.style.width = w + "px";
    light.style.height = h + "px";
    void light.offsetWidth;
    light.removeAttribute("data-set");
    light.setAttribute("data-on", "");
  }

  function over(part) {
    if (!part) { twin.removeAttribute("data-on"); return; }
    const box = app.getBoundingClientRect(), at = part.getBoundingClientRect(), slid = part.closest("li")?.getAnimations?.() ?? [];
    // To where it will stand, not to where it still slides through.
    const off = slid.length ? new DOMMatrix(getComputedStyle(part.closest("li")).transform).m42 : 0;
    const out = part.matches("ul,[data-slot=item]") ? 0 : 6;
    put(twin, at.left - box.left - out, at.top - box.top - off - out, at.width + 2 * out, at.height + 2 * out);
  }

  let rolling = 0;
  function roll(pane, to) {
    cancelAnimationFrame(rolling);
    const from = pane.scrollTop, end = Math.max(0, Math.min(to, pane.scrollHeight - pane.clientHeight));
    if (still.matches || Math.abs(end - from) < 1) { pane.scrollTop = end; return; }
    const t0 = performance.now();
    const go = t => { const k = Math.min(1, (t - t0) / TIME), e = 1 - (1 - k) ** 3; pane.scrollTop = from + (end - from) * e; if (k < 1) rolling = requestAnimationFrame(go); };
    rolling = requestAnimationFrame(go);
  }

  function say(words, at) {
    count.textContent = at ?? "";
    const old = saying.lastElementChild;
    if (old?.textContent === words) return;
    const now = Object.assign(document.createElement("span"), {textContent: words});
    // One that is on its way out goes at once: what is said last is what counts.
    while (saying.children.length > 1) saying.firstElementChild.remove();
    saying.append(now);
    if (still.matches || !old) { old?.remove(); return; }
    now.animate([{opacity: 0, transform: "translateY(6px)"}, {opacity: 0, offset: .3}, {opacity: 1, transform: "none"}], {duration: TIME, easing: EASE});
    old.animate([{opacity: 1}, {opacity: 0, transform: "translateY(-6px)"}], {duration: TIME * .4, easing: "ease-out", fill: "forwards"}).finished.then(() => old.remove(), () => old.remove());
  }

  function light(k, at) {
    const to = line(k);
    if (!to) return;
    show.querySelectorAll("[data-lit]").forEach(l => { l.removeAttribute("data-lit"); l.setAttribute("data-past", ""); });
    to.setAttribute("data-lit", "");
    const pane = to.closest(".pane"), beam = pane.querySelector(".beam"), file = pane.closest(".file");
    show.querySelectorAll(".beam").forEach(b => { if (b !== beam) b.removeAttribute("data-on"); });
    if (!both.matches && file.hidden) document.getElementById(file.getAttribute("aria-labelledby"))?.click();
    put(beam, 0, to.offsetTop, to.offsetWidth, to.offsetHeight);
    // In the middle, and never with half a line at the top.
    const top = to.offsetTop, room = pane.clientHeight, high = to.firstElementChild.offsetHeight, pad = parseFloat(getComputedStyle(pane).paddingTop);
    const lines = Math.round((top - (room - to.offsetHeight) / 2) / high);
    if (!both.matches || top < pane.scrollTop || top + to.offsetHeight > pane.scrollTop + room - 50) { const most = Math.floor((pane.scrollHeight - room - pad) / high); roll(pane, lines > 0 ? Math.min(lines, most) * high + pad : 0); }
    over(PART[k]?.());
    say(to.dataset.says, at);
    tell(k);
  }

  // On a wide screen the whole way stands there: what is to come faint, and each step to be pressed again.
  const mark = Object.assign(document.createElement("div"), {className: "mark"});
  mark.setAttribute("aria-hidden", "true");
  const name = k => line(k).closest(".file").matches(".file-todo") ? "Todo.cs" : "TodosPage.cs";
  function lay(keys) {
    mark.removeAttribute("data-on");
    way.replaceChildren(mark, ...keys.map(k => {
      const step = Object.assign(document.createElement("button"), {type: "button"});
      step.dataset.step = k;
      step.dataset.ahead = "";
      step.append(Object.assign(document.createElement("span"), {textContent: line(k).dataset.says}), Object.assign(document.createElement("small"), {textContent: name(k)}));
      return step;
    }));
  }

  function tell(k) {
    let before = true;
    for (const step of way.querySelectorAll("button")) {
      const here = step.dataset.step === k;
      if (here) { before = false; step.removeAttribute("data-ahead"); step.setAttribute("aria-current", "step"); if (wide.matches) put(mark, 0, step.offsetTop, step.offsetWidth, step.offsetHeight); }
      else { step.removeAttribute("aria-current"); if (before) step.removeAttribute("data-ahead"); }
    }
  }

  const clear = () => show.querySelectorAll("[data-lit],[data-past]").forEach(l => { l.removeAttribute("data-lit"); l.removeAttribute("data-past"); });

  async function play(keys, again) {
    const mine = ++run;
    clear();
    if (!again) lay(keys);
    else way.querySelectorAll("[data-ahead]").forEach(s => s.removeAttribute("data-ahead"));
    show.toggleAttribute("data-telling", keys.length > 1);
    for (const [n, k] of keys.entries()) {
      if (mine !== run) return;
      light(k, keys.length > 1 ? `${n + 1}/${keys.length}` : "");
      await new Promise(r => setTimeout(r, STEP));
    }
    if (mine !== run) return;
    // It rests on the last line; the app is left alone.
    show.removeAttribute("data-telling");
    twin.removeAttribute("data-on");
  }

  // Everything in the app that has a place, and where it stood: what a change moves slides from there.
  const parts = () => [...app.querySelectorAll("ul>li"), app.lastElementChild];
  let stood = new Map();
  const places = () => { const top = app.getBoundingClientRect().top; return new Map(parts().map(p => [p, p.getBoundingClientRect().top - top])); };
  function settle(gone) {
    if (wide.matches) stage.style.height = ""; else stage.style.height = app.offsetHeight + "px";
    const seen = places();
    parts().forEach(p => p.getAnimations().forEach(a => a.cancel()));
    const now = places();
    if (!still.matches) {
      for (const [p, top] of now) {
        const was = stood.has(p) ? seen.get(p) - top + stood.get(p) : null;
        if (was === null) {
          if (stood.size) p.animate([{opacity: 0, transform: "translateY(-10px)"}, {opacity: 1, transform: "none"}], {duration: TIME, easing: EASE});
        } else if (Math.abs(was - top) > .5) {
          p.animate([{transform: `translateY(${was - top}px)`}, {transform: "none"}], {duration: TIME, easing: EASE});
        }
      }
      for (const [p, top] of gone) {
        const ghost = p.cloneNode(true);
        ghost.removeAttribute("id");
        ghost.inert = true;
        Object.assign(ghost.style, {position: "absolute", top: top + "px", left: getComputedStyle(app).paddingLeft, right: getComputedStyle(app).paddingRight, width: "auto"});
        twin.after(ghost);
        ghost.animate([{opacity: 1}, {opacity: 0}], {duration: TIME * .6, easing: "ease-out", fill: "forwards"}).finished.then(() => ghost.remove());
      }
    }
    stood = now;
  }

  // What the app did, read off the app. Rows that were planted, or came from somewhere else, are not the reader's doing.
  let touched = false, refused = false, shut = false;
  const field = e => { if (e.target.matches("[data-slot=field] input") && !line("field").hasAttribute("data-lit")) play(["field"]); };
  app.addEventListener("pointerdown", e => { touched = true; shut = false; field(e); });
  app.addEventListener("keydown", () => { touched = true; });
  app.addEventListener("input", field);
  // The field takes the focus back after a save; on a phone the keyboard would stand over the code.
  app.addEventListener("focusin", e => { if (shut && e.target.matches("input")) e.target.blur(); });
  app.addEventListener("change", e => { if (e.target.type === "checkbox") { row = e.target.closest("[data-slot=item]"); play(["tick", e.target.checked ? "complete" : "reopen", "read", "list", "left"]); } });
  new MutationObserver(changes => {
    const came = [], went = [];
    for (const c of changes) {
      for (const n of c.addedNodes) if (n.nodeType === 1 && n.matches("li") && !n.inert) came.push(n);
      for (const n of c.removedNodes) if (n.nodeType === 1 && n.matches("li") && !n.inert) went.push(n);
    }
    const ours = c => c.target === app || c.target === twin;
    if (changes.some(c => !ours(c) || came.length || went.length)) settle(went.filter(n => !n.isConnected && stood.has(n)).map(n => [n, stood.get(n)]));
    if (!touched) return;
    const now = app.querySelector("[data-slot=field]")?.dataset.invalid === "true";
    if (now && !refused) play(["field", "rule"]);
    refused = now;
    if (came.length) {
      row = came[0].querySelector("[data-slot=item]");
      play(["save", "create", "read", "list", "left"]);
      if (matchMedia("(pointer: coarse)").matches) { shut = true; document.activeElement?.blur(); }
    } else if (went.length) { row = false; play(["remove", "gone", "read", "list", "left"]); }
  }).observe(app, {childList: true, subtree: true, attributes: true, attributeFilter: ["data-invalid"]});
  new ResizeObserver(() => { if (!wide.matches) stage.style.height = app.offsetHeight + "px"; }).observe(app);
  settle([]);

  // The other way round: a line, and what it does.
  show.addEventListener("click", e => {
    const to = e.target.closest("button.ln");
    if (to) { row = null; pressed = to.dataset.k; play([pressed]); }
    const step = e.target.closest("[data-step]");
    if (step) play([step.dataset.step], true);
  });

  return () => {
    const held = one(".ln[data-lit]")?.dataset.k ?? pressed;
    run++;
    clear();
    show.removeAttribute("data-telling");
    twin.removeAttribute("data-on");
    count.textContent = "";
    way.replaceChildren();
    show.querySelectorAll(".beam").forEach(b => b.removeAttribute("data-on"));
    stood = new Map();
    settle([]);
    if (held) play([held]);
  };
}
