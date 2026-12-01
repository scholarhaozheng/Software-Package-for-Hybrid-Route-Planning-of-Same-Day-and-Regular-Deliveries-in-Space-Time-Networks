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
    all("#system,#method,#examples,#results,#resources").forEach(section => observer.observe(section));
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

  const vehicleRoutes = {
    truck: {
      sites: ["B", "A", "D"], cost: "9", load: "1 / 2", route: "D · A · B · D",
      service: "Pick up r1 at 3–4; deliver at 7–8.",
      description: "Wait at D, travel to A, pick up r1, travel to B, deliver r1 and return to D at time 10.",
      points: [[0,210],[1,210],[3,130],[4,130],[7,50],[8,50],[10,210]],
      kinds: ["wait","move","service","move","service","move"]
    },
    robot: {
      sites: ["C", "", "H"], cost: "3", load: "1 / 1", route: "H · C · H",
      service: "Pick up r2 at 0–1; deliver at 3–4.",
      description: "Pick up exclusive order r2 at H, travel to C, deliver at time 3 to 4, and return to H at time 6.",
      points: [[0,210],[1,210],[3,50],[4,50],[6,210]],
      kinds: ["service","move","service","move"]
    }
  };
  const svgNamespace = "http://www.w3.org/2000/svg";
  const colors = {wait:"#708590",move:"#087b66",service:"#ae6a16"};
  function svgElement(type, attributes) {
    const element = document.createElementNS(svgNamespace, type);
    Object.entries(attributes).forEach(([key,value]) => element.setAttribute(key, String(value)));
    return element;
  }
  all("[data-vehicle]").forEach(button => button.addEventListener("click", () => {
    const kind = button.dataset.vehicle;
    const route = vehicleRoutes[kind];
    all("[data-vehicle]").forEach(b => b.setAttribute("aria-pressed", String(b === button)));
    ["#site-top","#site-middle","#site-bottom"].forEach((selector,index) => text(selector,route.sites[index]));
    const segments = one("#route-segments");
    const points = one("#route-points");
    segments.replaceChildren();
    points.replaceChildren();
    route.points.forEach(([time,y],index) => {
      const x = 70 + time * 47;
      points.append(svgElement("circle",{cx:x,cy:y,r:5}));
      if (!index) return;
      const previous = route.points[index - 1];
      segments.append(svgElement("path",{
        d:"M" + (70 + previous[0] * 47) + " " + previous[1] + "L" + x + " " + y,
        stroke:colors[route.kinds[index - 1]]
      }));
    });
    text("#network-title", (kind === "truck" ? "Truck" : "Robot") + " route in space and time");
    text("#network-desc",route.description);
    text("#vehicle-route strong",route.route);
    text("#vehicle-route span",route.service);
    text("#route-cost",route.cost);
    text("#route-load",route.load);
  }));

  const initialEvents = [
    ["0–2","D to A","Travel"],
    ["2–3","Pick up r1 at A","Service"],
    ["3–5","A to B","Travel"],
    ["5–6","Deliver r1 at B","Service"],
    ["6–8","B to D","Return"]
  ];
  const updatedEvents = [
    ["0–2","D to A","Travel"],
    ["2–3","Pick up r1 at A","Service"],
    ["3–4","A to C","Travel"],
    ["4–5","Pick up r2 at C","Service"],
    ["5–6","C to B","Travel"],
    ["6–7","Deliver r1 at B","Service"],
    ["7–8","Deliver r2 at B","Service"],
    ["8–10","B to D","Return"]
  ];
  const stages = {
    initial: {
      title:"Initial route for r1",
      copy:"The initial plan serves r1 along D–A–B–D and returns at time 8. Orders r2 and r3 become available at time 3.",
      costLabel:"Planned travel cost",cost:"6",returnTime:"8",orders:"1",
      note:"The vehicle starts at D. Capacity is 2 and the planning horizon ends at time 15.",
      states:["Accepted · deadline 9","Not yet released · release 3","Not yet released · release 3"],
      events:initialEvents
    },
    update: {
      title:"r2 accepted, r3 rejected",
      copy:"At time 3, the vehicle is at A with r1 onboard. Travel from D to A and pickup of r1 remain fixed. The revised route adds r2; r3 cannot meet its delivery deadline.",
      costLabel:"Remaining travel cost",cost:"4",returnTime:"10",orders:"2",
      note:"Candidates are considered in input order. Existing accepted orders remain mandatory.",
      states:["Onboard · deadline 9","Accepted · deadline 10","Rejected · deadline 4"],
      events:updatedEvents
    },
    complete: {
      title:"Return to D at time 10",
      copy:"Order r1 is delivered at time 7 and r2 at time 8. The vehicle returns empty to D at time 10, within the horizon of 15.",
      costLabel:"Total travel cost",cost:"6",returnTime:"10",orders:"2",
      note:"r3 remains rejected: its deadline at time 4 could not be met from the vehicle's state at the update.",
      states:["Delivered at 7 · deadline 9","Delivered at 8 · deadline 10","Rejected · deadline 4"],
      events:updatedEvents
    }
  };
  function setStage(name) {
    const stage = stages[name];
    all("[data-stage]").forEach(button => button.setAttribute("aria-pressed",String(button.dataset.stage === name)));
    text("#stage-title",stage.title);
    text("#stage-copy",stage.copy);
    text("#stage-metric-label",stage.costLabel);
    text("#stage-cost",stage.cost);
    text("#stage-return",stage.returnTime);
    text("#stage-orders",stage.orders);
    text("#stage-footnote",stage.note);
    ["#order-r1","#order-r2","#order-r3"].forEach((selector,index) => text(selector,stage.states[index]));
    const list = one("#event-list");
    list.setAttribute("aria-label",name === "initial" ? "Initial route intervals" : "Updated route intervals");
    list.replaceChildren();
    stage.events.forEach(([interval,label,kind],index) => {
      const item = document.createElement("li");
      const committed = name === "update" && index < 2;
      item.classList.toggle("committed",committed);
      const time = document.createElement("span");
      time.textContent = interval;
      const content = document.createElement("div");
      const heading = document.createElement("strong");
      heading.textContent = label;
      const description = document.createElement("small");
      description.textContent = kind + (committed ? " · committed" : name === "complete" ? " · completed" : "");
      content.append(heading,description);
      item.append(time,content);
      list.append(item);
    });
  }
  all("[data-stage]").forEach(button => button.addEventListener("click", () => setStage(button.dataset.stage)));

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
      ? "All " + orders + " requests served."
      : scenario.served + " of " + orders + " requests served.");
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
    text(".copy-status",success ? (button.dataset.copy === "bibtex" ? "Citation copied." : "Commands copied.") : "Text selected. Use your browser's copy command.");
    clearTimeout(notificationTimer);
    notificationTimer = setTimeout(() => text(".copy-status",""),4000);
  }));
  all("button, #scenario-select").forEach(control => { control.disabled = false; });
  document.documentElement.classList.add("enhanced");
})();
