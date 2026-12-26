// Prototype behaviour only (UX-03) for the M3 pages: their menu entries, and a building with one block or several.
// Not product code. Load it after ../m2/m2.js and before ../m1/proto.js.
// data-blocks="one" or "many" marks what only that kind of building shows. Links may carry ?blocks=many.
(() => {
  const root = document.documentElement;
  const query = new URLSearchParams(location.search);
  const current = () => document.body.dataset.menu || document.body.dataset.page;
  const link = (href, fa, en) => `<a href="${href}" ${href === current() ? 'aria-current="page"' : ""} data-en="${en}">${fa}</a>`;

  function setBlocks(kind) {
    root.classList.toggle("one-block", kind === "one");
    root.classList.toggle("many-blocks", kind === "many");
    document.querySelectorAll(".proto-bar [data-block-kind]").forEach(b => b.setAttribute("aria-pressed", String(b.dataset.blockKind === kind)));
    document.querySelectorAll("a[href]").forEach(a => {
      const [path, search] = a.getAttribute("href").split("?");
      if (!/^[a-z-]+\.html$/.test(path)) return;
      const q = new URLSearchParams(search);
      if (kind === "many") q.set("blocks", "many"); else q.delete("blocks");
      a.setAttribute("href", path + (q.size ? "?" + q : ""));
    });
  }

  document.addEventListener("DOMContentLoaded", () => {
    if (!document.body.dataset.page) return;
    document.querySelectorAll("nav.side > div").forEach(menu => {
      // The M2 menu links to pages of its own folder; the apartments page is replaced by the one with blocks.
      menu.querySelectorAll("a").forEach(a => {
        const href = a.getAttribute("href");
        if (/^[a-z-]+\.html$/.test(href)) a.setAttribute("href", "../m2/" + href);
        if (href === "../m1/apartments.html") a.outerHTML = link("apartments.html", "واحدها", "Apartments") + `<span data-blocks="many">${link("blocks.html", "بلوک‌ها", "Blocks")}</span>`;
        if (href === "../m1/settings.html") a.outerHTML = link("settings.html", "تنظیمات ساختمان", "Building settings");
      });
      const accounting = [...menu.querySelectorAll(".group")].find(g => g.dataset.en === "Accounting");
      // The menu of owners and residents has no accounting.
      if (!accounting) return;
      accounting.insertAdjacentHTML("beforebegin", '<div class="group" data-en="Charges and spending">شارژ و هزینه</div>' +
        link("charges.html", "شارژها", "Charges") + link("templates.html", "شارژهای تکراری", "Recurring charges") +
        link("expenses.html", "هزینه‌ها", "Expenses") + link("income.html", "درآمدهای دیگر", "Other income") +
        link("money.html", "بانک و صندوق نقدی", "Bank and cash") + link("manager-account.html", "حساب مدیر", "Manager's account") +
        link("providers.html", "طرف‌های پرداخت", "Providers"));
      accounting.insertAdjacentHTML("afterend", link("opening-balances.html", "آغاز دفترها", "Start of the books") + link("cost-categories.html", "دسته‌های هزینه", "Cost categories"));
    });

    // The state "masked" shows a page as the administrator, who reads a building, sees it.
    const user = document.querySelector(".top-bar .user[data-state]");
    if (user && user.dataset.state.split(" ").includes("masked")) {
      const states = user.dataset.state;
      user.insertAdjacentHTML("afterend", '<span class="user" data-state="masked"><span class="avatar" aria-hidden="true" data-en="AS">مس</span> <span data-en="Sample Administrator">مدیر سامانهٔ نمونه</span> <span class="badge" data-en="Administrator">مدیر سامانه</span></span>');
      user.dataset.state = states.split(" ").filter(s => s !== "masked").join(" ");
    }
  });

  window.addEventListener("load", () => {
    const bar = document.querySelector(".proto-bar");
    // A page about something only one kind of building has sets data-only-blocks.
    const only = bar.dataset.onlyBlocks;
    if (!only) {
      bar.insertAdjacentHTML("beforeend", ' <span>ساختمان:</span><button type="button" data-block-kind="one">یک بلوک</button><button type="button" data-block-kind="many">چند بلوک</button>');
      bar.addEventListener("click", e => {
        const b = e.target.closest("[data-block-kind]");
        if (b) setBlocks(b.dataset.blockKind);
      });
    }
    setBlocks(only || (query.get("blocks") === "many" ? "many" : "one"));
  });
})();
