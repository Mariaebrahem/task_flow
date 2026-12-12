/* TaskFlow application shell interactions: sidebar, drawer, create menu, command palette. */
(() => {
  const shell = document.querySelector(".tf-shell");
  const sidebar = document.querySelector("[data-sidebar]");
  const collapseButton = document.querySelector("[data-sidebar-collapse]");
  const openButton = document.querySelector("[data-sidebar-open]");
  const closeButton = document.querySelector("[data-sidebar-close]");
  const backdrop = document.querySelector("[data-sidebar-backdrop]");
  const storageKey = "taskflow-sidebar-collapsed";
  let lastFocus = null;

  if (shell && collapseButton && sidebar) {
    try {
      if (localStorage.getItem(storageKey) === "1") shell.classList.add("is-collapsed");
    } catch { /* storage may be unavailable */ }

    collapseButton.addEventListener("click", () => {
      const collapsed = shell.classList.toggle("is-collapsed");
      collapseButton.setAttribute("aria-expanded", String(!collapsed));
      collapseButton.setAttribute("aria-label", collapsed ? "Expand sidebar" : "Collapse sidebar");
      try { localStorage.setItem(storageKey, collapsed ? "1" : "0"); } catch { /* ignore */ }
    });
  }

  function setDrawer(open) {
    if (!sidebar) return;
    document.body.classList.toggle("tf-drawer-open", open);
    openButton?.setAttribute("aria-expanded", String(open));
    sidebar.setAttribute("aria-hidden", open ? "false" : "true");
    if (open) {
      lastFocus = document.activeElement;
      window.requestAnimationFrame(() => closeButton?.focus());
    } else if (lastFocus instanceof HTMLElement) {
      lastFocus.focus();
      lastFocus = null;
    }
  }

  if (sidebar && window.matchMedia("(max-width: 991.98px)").matches) {
    sidebar.setAttribute("aria-hidden", "true");
  }
  openButton?.addEventListener("click", () => setDrawer(true));
  closeButton?.addEventListener("click", () => setDrawer(false));
  backdrop?.addEventListener("click", () => setDrawer(false));

  document.addEventListener("keydown", event => {
    if (event.key === "Escape" && document.body.classList.contains("tf-drawer-open")) {
      setDrawer(false);
    }
  });

  /* Create menu ---------------------------------------------------------- */
  const create = document.querySelector("[data-create]");
  const createButton = document.querySelector("[data-create-toggle]");
  if (create && createButton) {
    const menu = create.querySelector(".tf-create__menu");
    const setOpen = open => {
      createButton.setAttribute("aria-expanded", String(open));
      menu?.classList.toggle("is-open", open);
    };
    createButton.addEventListener("click", event => {
      event.stopPropagation();
      setOpen(createButton.getAttribute("aria-expanded") !== "true");
    });
    document.addEventListener("click", event => {
      if (!create.contains(event.target)) setOpen(false);
    });
    document.addEventListener("keydown", event => {
      if (event.key === "Escape") {
        setOpen(false);
        createButton.focus();
      }
    });
  }

  /* Command palette ------------------------------------------------------ */
  const dialog = document.getElementById("tf-command");
  const search = document.getElementById("tf-command-search");
  const empty = document.getElementById("tf-command-empty");
  if (dialog && search) {
    const items = Array.from(dialog.querySelectorAll("[data-command-item]"));
    let active = 0;

    const setActive = index => {
      active = Math.max(0, Math.min(items.length - 1, index));
      items.forEach((item, i) => item.classList.toggle("is-active", i === active && !item.hidden));
      items[active]?.scrollIntoView({ block: "nearest" });
    };

    const filter = () => {
      const query = search.value.trim().toLowerCase();
      let visible = 0;
      items.forEach(item => {
        const match = !query || item.textContent.toLowerCase().includes(query);
        item.hidden = !match;
        if (match) visible += 1;
      });
      if (empty) empty.hidden = visible > 0;
      const first = items.findIndex(item => !item.hidden);
      setActive(first === -1 ? 0 : first);
    };

    const open = () => {
      if (dialog.open) return;
      search.value = "";
      filter();
      dialog.showModal();
      window.requestAnimationFrame(() => search.focus());
    };

    const close = () => {
      if (dialog.open) dialog.close();
    };

    document.querySelectorAll("[data-command-open]").forEach(button =>
      button.addEventListener("click", open));

    document.addEventListener("keydown", event => {
      const target = event.target;
      const typing = target instanceof HTMLElement &&
        ["INPUT", "TEXTAREA", "SELECT"].includes(target.tagName);
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === "k") {
        event.preventDefault();
        open();
      } else if (event.key === "/" && !typing && !dialog.open) {
        event.preventDefault();
        open();
      }
    });

    dialog.addEventListener("click", event => {
      if (event.target === dialog) close();
    });

    search.addEventListener("input", filter);
    search.addEventListener("keydown", event => {
      if (event.key === "ArrowDown" || event.key === "ArrowUp") {
        event.preventDefault();
        const step = event.key === "ArrowDown" ? 1 : -1;
        const start = active;
        let next = active;
        do {
          next = (next + step + items.length) % items.length;
          if (!items[next].hidden) break;
        } while (next !== start);
        setActive(next);
      } else if (event.key === "Enter") {
        const item = items[active];
        if (item && !item.hidden) {
          event.preventDefault();
          item.click();
          close();
        }
      }
    });

    dialog.addEventListener("close", () => {
      const opener = document.activeElement;
      if (opener instanceof HTMLElement && opener.closest("dialog")) return;
      document.querySelector("[data-command-open]")?.focus();
    });
  }
})();
