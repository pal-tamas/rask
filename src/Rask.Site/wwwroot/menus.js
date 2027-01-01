// The search of the docs' menu and of the components'. Every entry is in the page; what is not searched for is hidden here, so a page needs no app started
// for its menu. A guide is found by a part of its name; a component by each word typed, in its name or in the words one menu of the page carries for it (data-words).
(() => {
  // Once: the app loads the script again where its address differs from the one in the prerendered page, by its version.
  if (window.menus) return;
  window.menus = true;

  const MENU = ".side-nav, .kit-menu", FIELD = "input:not([type=checkbox])";
  // The groups a search has opened, which close again with it: the others are the reader's, or the page's.
  const opened = new WeakSet();
  const typedIn = menu => menu.querySelector(FIELD)?.value.trim().toLocaleLowerCase() ?? "";

  function narrow(menu) {
    const typed = typedIn(menu), words = menu.matches(".kit-menu") ? typed.split(/\s+/).filter(Boolean) : [typed], more = {};
    let found = 0;
    document.querySelectorAll('[data-words]:not([data-words=""])').forEach(link => { more[link.getAttribute("href")] = link.dataset.words; });
    menu.querySelectorAll(".nav-group, .menu-group").forEach(group => {
      let left = 0;
      group.querySelectorAll("a").forEach(link => {
        const says = (link.textContent + " " + (more[link.getAttribute("href")] ?? "")).toLocaleLowerCase(), stays = words.every(word => says.includes(word));
        (link.closest("li") ?? link).hidden = !stays;
        if (stays) left++;
      });
      group.hidden = left === 0;
      found += left;
      if (typed && left && group.open === false) { group.open = true; opened.add(group); }
      if (!typed && opened.has(group)) { group.open = false; opened.delete(group); }
    });
    menu.querySelectorAll(".side-nav-section").forEach(section => { section.hidden = !section.querySelector(".nav-group:not([hidden])"); });
    const none = menu.querySelector(".menu-empty");
    if (none) none.hidden = found > 0;
    // Says that it is narrowed. The app draws the menu as it knows it, whole: then this is gone, and it is narrowed again.
    menu.toggleAttribute("data-narrowed", !!typed);
  }

  document.addEventListener("input", e => { const menu = e.target.closest?.(MENU); if (menu && e.target.matches(FIELD)) narrow(menu); });
  new MutationObserver(() => document.querySelectorAll(MENU).forEach(menu => { if (!menu.hasAttribute("data-narrowed") && typedIn(menu)) narrow(menu); }))
    .observe(document.documentElement, {subtree: true, childList: true, attributes: true, attributeFilter: ["data-narrowed"]});
})();
