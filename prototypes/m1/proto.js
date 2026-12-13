// Prototype behaviour only (UX-03): state switching, digit style, light and dark, and opening dialogs.
// Not product code.
(() => {
  const root = document.documentElement;
  const persian = "۰۱۲۳۴۵۶۷۸۹";

  // Elements marked data-state="name" are shown only in that state; data-states on the bar lists the states.
  function showState(name) {
    document.querySelectorAll("[data-state]").forEach(el => { el.hidden = !el.dataset.state.split(" ").includes(name); });
    document.querySelectorAll(".proto-bar [data-show]").forEach(b => b.setAttribute("aria-pressed", String(b.dataset.show === name)));
  }

  // Digits: Western by default (plan section 8), Persian as the user's preference.
  const originals = new Map();
  function setDigits(style) {
    const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
    while (walker.nextNode()) {
      const node = walker.currentNode;
      if (node.parentElement.closest(".proto-bar, .ltr, .code-box, code, [data-keep-digits]")) continue;
      if (!originals.has(node)) originals.set(node, node.nodeValue);
      const text = originals.get(node);
      node.nodeValue = style === "persian" ? text.replace(/[0-9]/g, d => persian[d]).replace(/,/g, "٬") : text;
    }
    document.querySelectorAll(".proto-bar [data-digits]").forEach(b => b.setAttribute("aria-pressed", String(b.dataset.digits === style)));
  }

  function bar() {
    const bar = document.querySelector(".proto-bar");
    if (!bar) return;
    const states = (bar.dataset.states || "").split(" ").filter(Boolean);
    const html = ["<strong>نمونهٔ اولیه (prototype)</strong>", '<a href="index.html">فهرست صفحه‌ها</a>'];
    if (states.length) {
      html.push("<span>حالت:</span>" + states.map(s => `<button type="button" data-show="${s}">${bar.dataset["label" + s.replace(/(^|-)(.)/g, (m, a, c) => c.toUpperCase())] || s}</button>`).join(""));
    }
    html.push('<span>ارقام:</span><button type="button" data-digits="western">1234</button><button type="button" data-digits="persian">۱۲۳۴</button>');
    html.push('<button type="button" data-theme>روشن / تیره</button>');
    bar.innerHTML = html.join(" ");
    bar.addEventListener("click", e => {
      const b = e.target.closest("button");
      if (!b) return;
      if (b.dataset.show) showState(b.dataset.show);
      if (b.dataset.digits) setDigits(b.dataset.digits);
      if (b.hasAttribute("data-theme")) root.classList.toggle("dark");
    });
    if (states.length) showState(states[0]);
    setDigits("western");
  }

  document.addEventListener("click", e => {
    const open = e.target.closest("[data-open]");
    if (open) { document.getElementById(open.dataset.open).hidden = false; e.preventDefault(); }
    const close = e.target.closest("[data-close]");
    if (close) { close.closest(".dialog-backdrop").hidden = true; e.preventDefault(); }
    const go = e.target.closest("[data-go]");
    if (go) { showState(go.dataset.go); e.preventDefault(); }
  });
  document.addEventListener("keydown", e => {
    if (e.key === "Escape") document.querySelectorAll(".dialog-backdrop").forEach(d => { d.hidden = true; });
  });
  document.addEventListener("DOMContentLoaded", bar);
})();
