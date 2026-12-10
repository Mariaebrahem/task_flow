(function () {
    "use strict";

    const sidebarToggle = document.querySelector("[data-app-sidebar-toggle]");
    sidebarToggle?.addEventListener("click", () => {
        const collapsed = document.body.classList.toggle("app-sidebar-collapsed");
        sidebarToggle.setAttribute("aria-expanded", String(!collapsed));
        sidebarToggle.setAttribute("aria-label", collapsed ? "Expand sidebar" : "Collapse sidebar");
        if (collapsed) {
            document.querySelector("#app-sidebar .dropdown-menu.show")?.closest(".dropdown")
                ?.querySelector("[data-bs-toggle='dropdown']")?.click();
        }
    });

    const greeting = document.querySelector("[data-app-greeting]");
    if (greeting) {
        const hour = new Date().getHours();
        greeting.textContent = hour < 12 ? "Good morning" : hour < 18 ? "Good afternoon" : "Good evening";
    }

    const searchDialog = document.getElementById("app-search");
    searchDialog?.addEventListener("shown.bs.modal", () => searchDialog.querySelector('input[type="search"]')?.focus());
    document.addEventListener("keydown", (event) => {
        if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === "k" && searchDialog && window.bootstrap) {
            event.preventDefault();
            if (!document.querySelector(".modal.show")) {
                bootstrap.Modal.getOrCreateInstance(searchDialog).show();
            }
        }
    });

    document.querySelectorAll("[data-filter-list]").forEach((list) => {
        const input = list.querySelector("[data-filter-query]");
        const filter = list.querySelector("[data-filter-status]");
        const items = Array.from(list.querySelectorAll("[data-filter-item]"));
        const empty = list.querySelector("[data-filter-empty]");

        function update() {
            const query = input.value.trim().toLocaleLowerCase();
            for (const item of items) {
                const matchesText = item.textContent.toLocaleLowerCase().includes(query);
                const matchesStatus = !filter?.value || item.dataset.status === filter.value;
                item.hidden = !matchesText || !matchesStatus;
            }
            empty.hidden = items.some((item) => !item.hidden);
        }

        input.addEventListener("input", update);
        filter?.addEventListener("change", update);
        update();
    });

    // The existing create actions redirect to Details after a successful save.
    // Remember only which setup form was submitted, never its field values.
    const setupKey = "taskflow-setup-step";
    const setupResult = document.querySelector("[data-setup-completed]");
    try {
        const pending = JSON.parse(sessionStorage.getItem(setupKey));
        if (pending?.until >= Date.now() && pending.step === setupResult?.dataset.setupCompleted
            && pending.source === document.referrer) {
            sessionStorage.removeItem(setupKey);
            window.location.replace(setupResult.dataset.setupNext);
        } else {
            sessionStorage.removeItem(setupKey);
        }
    } catch {
        // Setup links and the standard detail pages also work without storage.
    }
    document.querySelectorAll("[data-setup-submit]").forEach((form) => {
        form.addEventListener("submit", () => {
            try {
                sessionStorage.setItem(setupKey, JSON.stringify({
                    step: form.dataset.setupSubmit,
                    source: window.location.href.split("#")[0],
                    until: Date.now() + 120000
                }));
            } catch {
                // The normal form submission still saves the item.
            }
        });
    });
})();
