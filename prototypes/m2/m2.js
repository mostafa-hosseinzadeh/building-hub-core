// Prototype behaviour only (UX-03) for the M2 pages: the shared top bar and menu, and Persian or English text.
// Not product code. Load it before ../m1/proto.js, which draws the yellow bar and switches states.
// Persian is the text in the file; data-en holds the English text and data-en-<attribute> an English attribute.
// Links may carry ?lang=en&state=<name>.
(() => {
  const root = document.documentElement;
  const query = new URLSearchParams(location.search);
  const originals = new Map();
  let language = query.get("lang") === "en" ? "en" : "fa";

  const text = (fa, en) => `<span data-en="${en}">${fa}</span>`;
  const link = (href, fa, en) =>
    `<a href="${href}" ${href === (document.body.dataset.menu || document.body.dataset.page) ? 'aria-current="page"' : ""} data-en="${en}">${fa}</a>`;
  const group = (fa, en) => `<div class="group" data-en="${en}">${fa}</div>`;

  // The menu by role, as Menu.cs builds it, with the M2 pages added.
  const accounting = () => group("حسابداری", "Accounting") + link("journal.html", "دفتر روزنامه", "Journal") +
    link("accounts.html", "حساب‌ها", "Accounts") + link("fiscal-years.html", "سال‌های مالی", "Fiscal years");
  const daily = () => group("کار روزانه", "Daily work") + link("../m1t/parties.html", "اشخاص", "People") +
    link("../m1/apartment.html", "سکونت و مالکیت", "Occupancy and ownership");
  const rules = () => link("active-rules.html", "قواعد جاری", "Rules in force") + link("rules.html", "قواعد", "Rules") +
    link("decisions.html", "تصمیم‌ها", "Decisions");
  const roles = {
    manager: {
      initials: ["من", "MS"], name: ["مریم نمونه", "Maryam Sample"], role: ["مدیر ساختمان", "Building manager"],
      menu: () => daily() + accounting() + group("ساختمان", "Building") + link("../m1/apartments.html", "واحدها", "Apartments") + rules() +
        link("../m1/settings.html", "تنظیمات ساختمان", "Building settings") + link("../m1t/subscription.html", "اشتراک", "Subscription") +
        link("../m1t/tickets.html", "پشتیبانی", "Support"),
    },
    auditor: {
      initials: ["حن", "HS"], name: ["حمید نمونه", "Hamid Sample"], role: ["حسابرس", "Auditor"],
      menu: () => daily() + accounting() + group("ساختمان", "Building") + link("../m1/apartments.html", "واحدها", "Apartments") + rules(),
    },
    resident: {
      initials: ["سن", "SS"], name: ["سارا نمونه", "Sara Sample"], role: ["ساکن", "Resident"],
      menu: () => group("واحد من", "My home") + link("../m1/my-home.html", "واحدهای من", "My apartments") +
        group("ساختمان", "Building") + link("active-rules.html", "قواعد جاری", "Rules in force"),
    },
  };

  // The page's role is data-role; the state "reader", where a page has it, shows the auditor's view.
  function shell() {
    const main = document.querySelector("main");
    if (!document.body.dataset.page) return;
    const states = (document.querySelector(".proto-bar").dataset.states || "").split(" ");
    const others = states.filter(s => s !== "reader").join(" ");
    const views = states.includes("reader")
      ? [[document.body.dataset.role, `data-state="${others}"`], ["auditor", 'data-state="reader"']]
      : [[document.body.dataset.role, ""]];
    const header = document.createElement("header");
    header.className = "top-bar";
    header.innerHTML = '<span class="title">BuildingHub</span>' +
      '<a class="building" href="../m1t/switcher.html" data-en="Sample Tower ▾">برج نمونه ▾</a><span class="spacer"></span>' +
      views.map(([r, s]) => `<span class="user" ${s}><span class="avatar" aria-hidden="true">${text(...roles[r].initials)}</span> ${text(...roles[r].name)} <span class="badge" data-en="${roles[r].role[1]}">${roles[r].role[0]}</span></span>`).join("") +
      '<a href="../m1/login.html" data-en="Sign out">خروج</a>';
    const layout = document.createElement("div");
    layout.className = "layout";
    main.before(header, layout);
    layout.innerHTML = '<nav class="side" aria-label="منوی اصلی" data-en-aria-label="Main menu">' + views.map(([r, s]) =>
      `<div style="display: contents" ${s}>${roles[r].menu()}${group("حساب من", "My account")}${link("../m1/account.html", "تنظیمات من", "My settings")}${link("../m1t/feedback.html", "بازخورد", "Feedback")}</div>`).join("") + "</nav>";
    layout.append(main);
  }

  function original(el, key, read) {
    if (!originals.has(el)) originals.set(el, {});
    const kept = originals.get(el);
    return key in kept ? kept[key] : (kept[key] = read());
  }

  function setLanguage(next) {
    language = next;
    root.lang = next;
    root.dir = next === "fa" ? "rtl" : "ltr";
    document.querySelectorAll("*").forEach(el => {
      for (const { name, value } of [...el.attributes]) {
        if (name === "data-en") {
          const fa = original(el, name, () => el.innerHTML);
          el.innerHTML = next === "en" ? value : fa;
        } else if (name.startsWith("data-en-")) {
          const target = name.slice(8);
          const fa = original(el, name, () => el.getAttribute(target));
          el.setAttribute(target, next === "en" ? value : fa);
          if (target === "value") el.value = el.getAttribute("value");
        }
      }
    });
    // On a phone each cell shows its column's heading.
    document.querySelectorAll("table.responsive").forEach(table => {
      const heads = [...table.querySelectorAll("thead th")].map(th => th.textContent.trim());
      table.querySelectorAll("tr").forEach(tr => {
        let column = 0;
        for (const cell of tr.cells) {
          if (cell.tagName === "TD") cell.dataset.label = heads[column] || "";
          column += cell.colSpan;
        }
      });
    });
    document.querySelectorAll(".proto-bar [data-language]").forEach(b => b.setAttribute("aria-pressed", String(b.dataset.language === next)));
    // Links between the M2 pages keep the language.
    document.querySelectorAll('a[href]').forEach(a => {
      const [path, search] = a.getAttribute("href").split("?");
      if (!/^[a-z-]+\.html$/.test(path)) return;
      const q = new URLSearchParams(search);
      if (next === "en") q.set("lang", "en"); else q.delete("lang");
      a.setAttribute("href", path + (q.size ? "?" + q : ""));
    });
  }

  document.addEventListener("DOMContentLoaded", () => {
    shell();
    // On a phone a cell is its heading and one value, so a value of several parts is kept together.
    document.querySelectorAll("table.responsive td:not([data-en])").forEach(td => {
      if (td.childNodes.length < 2) return;
      const value = document.createElement("div");
      value.append(...td.childNodes);
      td.append(value);
    });
    // The reviewer's notes stay Persian in both languages.
    document.querySelectorAll(".proto-bar, .proto-note").forEach(el => { el.lang = "fa"; el.dir = "rtl"; });
  });
  window.addEventListener("load", () => {
    const bar = document.querySelector(".proto-bar");
    bar.insertAdjacentHTML("beforeend", ' <span>زبان:</span><button type="button" data-language="fa">فارسی</button><button type="button" data-language="en" lang="en">English</button>');
    bar.addEventListener("click", e => {
      const b = e.target.closest("[data-language]");
      if (b) setLanguage(b.dataset.language);
    });
    setLanguage(language);
    bar.querySelector(`[data-show="${CSS.escape(query.get("state") || "")}"]`)?.click();
    document.querySelectorAll('nav.side [aria-current="page"]').forEach(a => a.scrollIntoView({ inline: "center", block: "nearest" }));
  });
})();
