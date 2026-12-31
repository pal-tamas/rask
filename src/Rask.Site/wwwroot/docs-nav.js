// The docs' sidebar filter. Every entry is in the page; what doesn't hold the words typed is hidden here, so a guide needs no app started for it.
(() => {
  // Once: the app loads the script again where its address differs from the one in the prerendered page, by its version.
  if (window.docsNav) return;
  window.docsNav = true;

  const field = () => document.querySelector(".side-nav .side-nav-search input");
  // The groups a search has opened, which close again with it: the others are the reader's, or the page's.
  const opened = new WeakSet();
  const words = text => text.toLocaleLowerCase();

  function narrow() {
    const nav = document.querySelector(".side-nav-scroll"), typed = words(field()?.value.trim() ?? "");
    if (!nav) return;
    let found = 0;
    nav.querySelectorAll(".nav-group").forEach(group => {
      let left = 0;
      group.querySelectorAll(".side-nav-link").forEach(link => { link.hidden = !words(link.textContent).includes(typed); if (!link.hidden) left++; });
      group.hidden = left === 0;
      found += left;
      if (typed && left && !group.open) { group.open = true; opened.add(group); }
      if (!typed && opened.has(group)) { group.open = false; opened.delete(group); }
    });
    nav.querySelectorAll(".side-nav-section").forEach(section => { section.hidden = !section.querySelector(".nav-group:not([hidden])"); });
    const none = nav.querySelector(".side-nav-empty");
    if (none) none.hidden = found > 0;
    // Says that it is narrowed. The app draws the list as it knows it, whole: then this is gone, and it is narrowed again.
    nav.toggleAttribute("data-narrowed", !!typed);
  }

  document.addEventListener("input", e => { if (e.target === field()) narrow(); });
  new MutationObserver(() => {
    const nav = document.querySelector(".side-nav-scroll");
    if (nav && !nav.hasAttribute("data-narrowed") && field()?.value.trim()) narrow();
  }).observe(document.documentElement, {subtree: true, childList: true, attributes: true, attributeFilter: ["data-narrowed"]});
})();
