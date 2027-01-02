// Keeps the docs' texts for when there is no connection: each is fetched as a reader moves to it, so one he never opened would not be there. Once the app is up
// and the service worker answers for the page, and not for a reader who saves data. One after the other, at low priority; again only where a text has changed.
(() => {
  if (window.raskTexts || !window.caches || !navigator.serviceWorker || navigator.connection?.saveData) return;
  window.raskTexts = true;
  const list = (document.currentScript.dataset.base || "") + "/docs/articles.json";
  const keep = async () => {
    // The service worker's own cache: without a connection it answers from there. One of another name is not its, and would be filled for nobody.
    const own = "rask-cache-v1";
    if (!await caches.has(own)) return;
    const cache = await caches.open(own);
    const held = await cache.match(list).then((kept) => kept ? kept.json() : {});
    const answer = await fetch(list, {priority: "low", cache: "no-cache"});
    if (!answer.ok) return;
    const now = await answer.clone().json();
    for (const text of Object.keys(now)) {
      if (held[text] === now[text] && await cache.match(text)) continue;
      const fresh = await fetch(text, {priority: "low", cache: "no-cache"});
      if (!fresh.ok) return;
      await cache.put(text, fresh);
    }
    await cache.put(list, answer);
  };
  const wait = () => {
    if (document.documentElement.hasAttribute("data-rask-prerendered") || !navigator.serviceWorker.controller) setTimeout(wait, 2000);
    else keep().catch(() => {}); // No connection: the next visit goes on.
  };
  setTimeout(wait, 2000);
})();
