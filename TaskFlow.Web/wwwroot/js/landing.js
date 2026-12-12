/* TaskFlow landing page interactions. */
(() => {
  const reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)");

  /* Header state -------------------------------------------------------- */
  const header = document.querySelector("[data-landing-header]");
  const nav = document.querySelector("[data-landing-nav]");
  const sections = ["product", "boards", "workflow", "pricing"];
  let ticking = false;

  function updateHeader() {
    header?.classList.toggle("is-scrolled", window.scrollY > 80);
    ticking = false;
  }
  window.addEventListener("scroll", () => {
    if (!ticking) {
      window.requestAnimationFrame(updateHeader);
      ticking = true;
    }
  }, { passive: true });
  updateHeader();

  function setCurrent(id) {
    if (!nav) return;
    nav.querySelectorAll("[data-nav-section]").forEach(link => {
      const current = link.dataset.navSection === id;
      if (current) link.setAttribute("aria-current", "location");
      else link.removeAttribute("aria-current");
    });
  }

  nav?.addEventListener("click", event => {
    const link = event.target.closest("[data-nav-section]");
    if (!link) return;
    setCurrent(link.dataset.navSection);
    const target = document.getElementById(link.dataset.navSection);
    if (target && location.hash === link.hash) {
      event.preventDefault();
      target.scrollIntoView({ behavior: reducedMotion.matches ? "auto" : "smooth", block: "start" });
    }
  });

  if ("IntersectionObserver" in window) {
    const observer = new IntersectionObserver(entries => {
      const visible = entries
        .filter(entry => entry.isIntersecting)
        .sort((a, b) => b.intersectionRatio - a.intersectionRatio)[0];
      if (visible) setCurrent(visible.target.id);
    }, { rootMargin: "-110px 0px -55% 0px", threshold: [0.05, 0.2, 0.5] });
    sections.forEach(id => {
      const section = document.getElementById(id);
      if (section) observer.observe(section);
    });
  }

  /* Theme --------------------------------------------------------------- */
  const themeButton = document.querySelector("[data-theme-toggle]");
  const metaTheme = document.querySelector('meta[name="theme-color"]');
  function applyTheme(theme) {
    document.documentElement.dataset.theme = theme;
    const dark = theme === "dark";
    if (themeButton) {
      themeButton.setAttribute("aria-pressed", String(dark));
      themeButton.setAttribute("aria-label", dark ? "Switch to light theme" : "Switch to dark theme");
      const icon = themeButton.querySelector("i");
      if (icon) icon.className = dark ? "bi bi-sun" : "bi bi-moon";
    }
    if (metaTheme) metaTheme.content = dark ? "#0b1428" : "#14213d";
  }
  applyTheme(document.documentElement.dataset.theme === "dark" ? "dark" : "light");
  themeButton?.addEventListener("click", () => {
    const next = document.documentElement.dataset.theme === "dark" ? "light" : "dark";
    applyTheme(next);
    try { localStorage.setItem("taskflow-landing-theme", next); } catch { /* ignore */ }
  });

  /* Feature strip ------------------------------------------------------- */
  const featureButtons = Array.from(document.querySelectorAll("[data-feature-index]"));
  const previewKicker = document.querySelector("[data-preview-kicker]");
  const previewTitle = document.querySelector("[data-preview-title]");
  const previewMeta = document.querySelector("[data-preview-meta]");
  let featureIndex = 0;
  let featureTimer = 0;

  function showFeature(index) {
    const button = featureButtons[index];
    if (!button) return;
    featureIndex = index;
    featureButtons.forEach((item, i) => {
      item.classList.toggle("is-active", i === index);
      item.setAttribute("aria-pressed", String(i === index));
    });
    if (previewKicker) previewKicker.textContent = button.querySelector("strong")?.textContent ?? "";
    if (previewTitle) previewTitle.textContent = button.dataset.previewTitle ?? "";
    if (previewMeta) previewMeta.textContent = button.dataset.previewMeta ?? "";
  }

  function startRotation() {
    window.clearInterval(featureTimer);
    if (reducedMotion.matches || featureButtons.length < 2) return;
    featureTimer = window.setInterval(() => {
      if (document.hidden || !document.getElementById("product")) return;
      showFeature((featureIndex + 1) % featureButtons.length);
    }, 4000);
  }

  featureButtons.forEach((button, index) => {
    button.addEventListener("click", () => {
      showFeature(index);
      startRotation();
    });
  });
  if (featureButtons.length) {
    showFeature(0);
    startRotation();
  }

  /* Pricing ------------------------------------------------------------- */
  const priceNodes = Array.from(document.querySelectorAll("[data-plan-price]"));
  const billingButtons = Array.from(document.querySelectorAll("[data-billing]"));
  const saveBadge = document.querySelector("[data-save-badge]");

  function setBilling(yearly) {
    billingButtons.forEach(button => {
      button.setAttribute("aria-pressed", String((button.dataset.billing === "yearly") === yearly));
    });
    if (saveBadge) saveBadge.hidden = !yearly;
    priceNodes.forEach(node => {
      const monthly = Number(node.dataset.monthly ?? "0");
      const value = yearly ? monthly * 0.8 : monthly;
      node.textContent = Number.isInteger(value) ? String(value) : value.toFixed(1);
    });
  }
  billingButtons.forEach(button =>
    button.addEventListener("click", () => setBilling(button.dataset.billing === "yearly")));
  if (billingButtons.length) setBilling(false);

  /* Sample board -------------------------------------------------------- */
  const board = document.getElementById("board");
  const lanes = document.getElementById("lanes");
  const notice = document.getElementById("announcement");
  const toast = document.getElementById("board-toast");
  const dialog = document.getElementById("sample-task-details");
  let toastTimer = 0;

  function showToast() {
    if (!toast) return;
    toast.classList.add("is-visible");
    toast.setAttribute("aria-hidden", "false");
    window.clearTimeout(toastTimer);
    toastTimer = window.setTimeout(() => {
      toast.classList.remove("is-visible");
      toast.setAttribute("aria-hidden", "true");
    }, 2400);
  }

  function updateCounts() {
    if (!board) return;
    board.querySelectorAll(".lane").forEach(lane => {
      const count = lane.querySelector(".count");
      if (count) count.textContent = String(lane.querySelectorAll(".task").length);
    });
  }

  function openDetails(card) {
    if (!dialog) return;
    const lane = card.closest(".lane");
    dialog.querySelector("[data-task-reference]").textContent = card.querySelector("small")?.textContent ?? "Sample task";
    dialog.querySelector("[data-task-status]").textContent = lane?.querySelector("h2")?.textContent ?? "";
    dialog.querySelector("#sample-task-title").textContent = card.querySelector("strong")?.textContent ?? "";
    dialog.querySelector("[data-task-description]").textContent = card.dataset.taskDescription ?? "";
    dialog.showModal();
  }

  if (board && lanes && notice && typeof window.bindCardMovement === "function") {
    window.bindCardMovement(board, {
      deck: lanes,
      notice,
      keyboardMovement: true,
      touchTap: openDetails,
      move(card, lane, before) {
        lane.querySelector(".stack").insertBefore(card, before);
        updateCounts();
        showToast();
        return true;
      }
    });
    updateCounts();
    board.addEventListener("click", event => {
      const card = event.target.closest(".task");
      if (card) openDetails(card);
    });
  }

  /* Keep hash targets below the floating header. */
  document.querySelectorAll('a[href^="#"]').forEach(link => {
    link.addEventListener("click", event => {
      const id = link.getAttribute("href").slice(1);
      if (!id) return;
      const target = document.getElementById(id);
      if (!target) return;
      if (event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
      event.preventDefault();
      if (history.replaceState) history.replaceState(null, "", "#" + id);
      target.scrollIntoView({ behavior: reducedMotion.matches ? "auto" : "smooth", block: "start" });
    });
  });
})();
