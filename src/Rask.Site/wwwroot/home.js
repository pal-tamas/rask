// The home page's light. Without this script a step is a link to its line and the browser lights it; with it the light glides, the page keeps its place,
// and the file a line stands in comes forward. It is there before the app, and begins again when the app has drawn over the page.
(() => {
  // Once: the app loads the script again where its address differs from the one in the prerendered page, by its version.
  if (window.homeFollows) return;
  window.homeFollows = true;
  // What was followed: `key` of the line and `step`, which step it was, -1 for a line pressed in the code. The app's first frame may put another element in
  // the page's place, so it is kept beside the page, until the page is left.
  const followed = {now: null};
  let begun = null;
  const look = () => {
    const home = document.querySelector("[data-show]");
    if (home === begun) return;
    begun = home;
    if (home) begin(home, followed); else followed.now = null;
  };
  new MutationObserver(look).observe(document.documentElement, {childList: true, subtree: true});
  look();
})();

function begin(home, followed) {
  const TIME = 200, still = matchMedia("(prefers-reduced-motion: reduce)"), both = matchMedia("(min-width: 1280px)");
  const one = s => home.querySelector(s), line = key => one(`.ln[data-k="${key}"]`);
  let rolling = 0, said = null;

  function file(name) {
    one(".files").dataset.file = name;
    home.querySelectorAll(".names a").forEach(a => { if (a.dataset.file === name) a.setAttribute("aria-current", "true"); else a.removeAttribute("aria-current"); });
  }

  function roll(pane, to) {
    cancelAnimationFrame(rolling);
    const from = pane.scrollTop, end = Math.max(0, Math.min(to, pane.scrollHeight - pane.clientHeight)), t0 = performance.now();
    if (still.matches || Math.abs(end - from) < 1) { pane.scrollTop = end; return; }
    const go = t => { const k = Math.min(1, (t - t0) / TIME); pane.scrollTop = from + (end - from) * (1 - (1 - k) ** 3); if (k < 1) rolling = requestAnimationFrame(go); };
    rolling = requestAnimationFrame(go);
  }

  function say(words) {
    said = words;
    const says = one(".says"), old = says.lastElementChild;
    if (old?.textContent === words) return;
    const next = Object.assign(document.createElement("span"), {textContent: words});
    says.replaceChildren(next);
    if (!still.matches) next.animate([{opacity: 0, transform: "translateY(6px)"}, {opacity: 1, transform: "none"}], {duration: TIME, easing: "cubic-bezier(.22,.8,.24,1)"});
  }

  // `step`: the link that was followed, when it was one; a line pressed in the code lights the step that is open and names it.
  function light(key, step) {
    const to = line(key);
    if (!to) return;
    const pane = to.closest(".pane"), beam = pane.querySelector(".beam"), of = pane.closest(".file");
    followed.now = {key, step: step ? [...home.querySelectorAll(".step")].indexOf(step) : -1};
    file(of.id.replace("file-", ""));
    home.querySelectorAll("[data-lit]").forEach(l => l.removeAttribute("data-lit"));
    to.setAttribute("data-lit", "");
    home.querySelectorAll(".beam").forEach(b => { if (b !== beam) b.removeAttribute("data-on"); });
    if (!beam.hasAttribute("data-on")) beam.setAttribute("data-set", "");
    beam.style.transform = `translateY(${to.offsetTop}px)`;
    beam.style.height = to.offsetHeight + "px";
    void beam.offsetHeight;
    beam.removeAttribute("data-set");
    beam.setAttribute("data-on", "");
    // In the middle, and never with half a line at the top.
    const high = to.firstElementChild.offsetHeight, pad = parseFloat(getComputedStyle(pane).paddingTop), top = to.offsetTop, room = pane.clientHeight;
    const lines = Math.round((top - (room - to.offsetHeight) / 2) / high), most = Math.floor((pane.scrollHeight - room - pad) / high);
    if (!both.matches || top < pane.scrollTop || top + to.offsetHeight > pane.scrollTop + room - 50) roll(pane, lines > 0 ? Math.min(lines, most) * high + pad : 0);
    const beside = step ?? home.querySelector(`details[open] .step[data-step="${key}"]`);
    home.querySelectorAll(".step").forEach(s => { if (s === beside) s.setAttribute("aria-current", "step"); else s.removeAttribute("aria-current"); });
    home.toggleAttribute("data-line", !step);
    say((step ?? to).dataset.says);
  }

  home.addEventListener("click", e => {
    const link = e.target.closest?.("a.step, a.ln, .names a");
    if (!link || e.metaKey || e.ctrlKey || e.shiftKey) return;
    e.preventDefault();
    if (link.matches(".names a")) { file(link.dataset.file); home.removeAttribute("data-line"); return; }
    light(link.dataset.step ?? link.dataset.k, link.matches(".step") ? link : undefined);
    history.replaceState(history.state, "", link.getAttribute("href"));
  });

  // The arrows go from step to step, and light each.
  home.addEventListener("keydown", e => {
    if (e.key !== "ArrowDown" && e.key !== "ArrowUp" || !e.target.matches?.(".step")) return;
    const steps = [...e.target.closest("ol").querySelectorAll(".step")], next = steps[steps.indexOf(e.target) + (e.key === "ArrowDown" ? 1 : -1)];
    if (!next) return;
    e.preventDefault();
    next.focus({preventScroll: false});
    light(next.dataset.step, next);
  });

  // Something else is opened: its first step.
  home.addEventListener("click", e => {
    const item = e.target.closest?.("summary")?.parentElement;
    if (item && !item.open) requestAnimationFrame(() => { const first = item.querySelector(".step"); if (item.open && first) light(first.dataset.step, first); });
  });

  function set() {
    home.setAttribute("data-script", "");
    const asked = location.hash.startsWith("#code-") ? location.hash.slice(6) : null;
    const now = followed.now, key = now?.key ?? asked;
    if (key) light(key, now && now.step >= 0 ? home.querySelectorAll(".step")[now.step] : undefined);
    else file("page");
  }
  set();
  // The app draws the page as it knows it, whenever its frame comes: the sentence is its own again then, or what is written here is gone as well.
  new MutationObserver(() => { if (!home.hasAttribute("data-script") || said !== null && one(".says").textContent !== said) set(); })
    .observe(home, {attributes: true, attributeFilter: ["data-script"], childList: true, characterData: true, subtree: true});
}
