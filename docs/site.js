(() => {
  "use strict";
  const one = (selector) => document.querySelector(selector);
  const all = (selector) => [...document.querySelectorAll(selector)];
  const text = (selector, value) => { one(selector).textContent = value; };

  const menuButton = one(".menu-toggle");
  const navigation = one("#main-nav");
  function closeMenu(returnFocus = false) {
    menuButton.setAttribute("aria-expanded", "false");
    navigation.classList.remove("open");
    if (returnFocus) menuButton.focus();
  }
  menuButton.addEventListener("click", () => {
    const open = menuButton.getAttribute("aria-expanded") !== "true";
    menuButton.setAttribute("aria-expanded", String(open));
    navigation.classList.toggle("open", open);
  });
  all("#main-nav a").forEach(link => link.addEventListener("click", () => closeMenu()));
  document.addEventListener("keydown", event => {
    if (event.key === "Escape" && navigation.classList.contains("open")) closeMenu(true);
  });
  function closeMenuOutside(event) {
    if (navigation.classList.contains("open") && !navigation.contains(event.target) && !menuButton.contains(event.target)) closeMenu();
  }
  document.addEventListener("focusin", closeMenuOutside);
  document.addEventListener("pointerdown", closeMenuOutside);
  matchMedia("(min-width: 901px)").addEventListener("change", event => {
    if (event.matches) closeMenu();
  });
  if ("IntersectionObserver" in window) {
    const observer = new IntersectionObserver(entries => {
      entries.forEach(entry => {
        if (!entry.isIntersecting) return;
        all('#main-nav a[href^="#"]').forEach(link => {
          if (link.hash === "#" + entry.target.id) link.setAttribute("aria-current", "location");
          else link.removeAttribute("aria-current");
        });
      });
    }, {rootMargin: "-15% 0px -60% 0px"});
    all("#system,#method,#results,#resources").forEach(section => observer.observe(section));
  }

  all("[data-journey]").forEach(button => button.addEventListener("click", () => {
    const local = button.dataset.journey === "local";
    all("[data-journey]").forEach(b => b.setAttribute("aria-pressed", String(b === button)));
    one(".local-journey").toggleAttribute("hidden", !local);
    one(".cross-journey").toggleAttribute("hidden", local);
    text("#journey-heading", local ? "Direct ADR service" : "ADR–LT–ADR");
    text("#journey-copy", local
      ? "A robot collects and delivers the package within the same service zone."
      : "The package changes vehicles at terminals. Each robot operates within its service zone.");
    text("#journey-title", local ? "A package journey within one zone" : "A cross-regional package journey");
    text("#journey-desc", local
      ? "One robot serves the pickup and delivery inside zone A, with no truck leg."
      : "A robot collects a package, a truck transports it between terminals, and a second robot delivers it.");
  }));

  function selectScenario(value) {
    const row = one('[data-result="' + value + '"]');
    const scenario = row.dataset;
    const orders = Number(scenario.instant) + Number(scenario.regular);
    all("[data-scenario]").forEach(button => {
      const selected = button.dataset.scenario === value;
      button.setAttribute("aria-pressed",String(selected));
      button.classList.toggle("selected",selected);
    });
    all("[data-result]").forEach(r => r.classList.toggle("current",r === row));
    one("#scenario-select").value = value;
    text("#scenario-title",Number(scenario.served) === orders
      ? "All " + orders + " orders served."
      : scenario.served + " of " + orders + " orders served.");
    text("#scenario-description",scenario.instant + " instant and " + scenario.regular +
      " regular orders, with 2 trucks in total and " + scenario.robots + (scenario.robots === "1" ? " robot" : " robots") + " per terminal.");
    text("#scenario-instant",scenario.fi);
    text("#scenario-regular",scenario.fr);
    text("#scenario-cost",Number(scenario.cost).toLocaleString("en-US"));
  }
  all("[data-scenario]").forEach(button => button.addEventListener("click", () => selectScenario(button.dataset.scenario)));
  one("#scenario-select").addEventListener("change",event => selectScenario(event.target.value));
  selectScenario("1");

  const dialog = one("#figure-dialog");
  const dialogImage = one("#dialog-image");
  const imageWrap = one(".dialog-image-wrap");
  let figureTrigger = null;
  all("[data-figure]").forEach(link => link.addEventListener("click",event => {
    if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey || typeof dialog.showModal !== "function") return;
    event.preventDefault();
    figureTrigger = link;
    const source = link.href;
    const title = link.dataset.title;
    text("#dialog-title",title);
    dialogImage.src = source;
    dialogImage.alt = title;
    one("#open-figure").href = source;
    imageWrap.classList.remove("zoomed");
    text("#zoom-figure","Zoom in");
    dialog.showModal();
    document.body.classList.add("modal-open");
    one("#close-figure").focus();
  }));
  one("#close-figure").addEventListener("click", () => dialog.close());
  one("#zoom-figure").addEventListener("click", () => {
    const zoomed = imageWrap.classList.toggle("zoomed");
    text("#zoom-figure",zoomed ? "Fit figure" : "Zoom in");
  });
  dialog.addEventListener("click",event => {
    if (event.target !== dialog) return;
    const box = dialog.getBoundingClientRect();
    if (event.clientX < box.left || event.clientX > box.right || event.clientY < box.top || event.clientY > box.bottom) dialog.close();
  });
  dialog.addEventListener("close", () => {
    document.body.classList.remove("modal-open");
    if (figureTrigger) figureTrigger.focus();
  });

  let notificationTimer;
  all("[data-copy]").forEach(button => button.addEventListener("click", async () => {
    const value = document.getElementById(button.dataset.copy).textContent.trim();
    let success = false;
    try {
      if (navigator.clipboard && window.isSecureContext) {
        await navigator.clipboard.writeText(value);
        success = true;
      }
    } catch { /* Use text selection when clipboard access is unavailable. */ }
    if (!success) {
      const range = document.createRange();
      range.selectNodeContents(document.getElementById(button.dataset.copy));
      const selection = window.getSelection();
      selection.removeAllRanges();
      selection.addRange(range);
      try { success = document.execCommand("copy"); } catch { success = false; }
    }
    text(".copy-status",success ? (button.dataset.copy === "bibtex" ? "Citation copied." : "Command copied.") : "Text selected. Use your browser's copy command.");
    clearTimeout(notificationTimer);
    notificationTimer = setTimeout(() => text(".copy-status",""),4000);
  }));
  all("button, #scenario-select").forEach(control => { control.disabled = false; });
  document.documentElement.classList.add("enhanced");
})();
