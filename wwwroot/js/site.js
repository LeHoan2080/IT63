(() => {
    const tableCellSelector = ".table thead th, .table tbody td, .table tbody td > div, .table tbody td > small, .table tbody td > a";
    const tooltipTextLength = 12;
    let tableTitleFrame = 0;

    const updateTableCellTitles = () => {
        document.querySelectorAll(tableCellSelector).forEach((cell) => {
            if (
                cell.matches("td") &&
                cell.querySelector("button, input, select, textarea, form, details")
            ) {
                return;
            }

            const text = cell.innerText.replace(/\s+/g, " ").trim();
            if (!text) return;

            const needsTooltip =
                cell.scrollWidth > cell.clientWidth + 1 ||
                text.length >= tooltipTextLength;
            if (cell.dataset.tableAutoTitle === "true") {
                if (needsTooltip) {
                    cell.title = text;
                } else {
                    cell.removeAttribute("title");
                    delete cell.dataset.tableAutoTitle;
                }
                return;
            }

            if (needsTooltip && !cell.hasAttribute("title")) {
                cell.title = text;
                cell.dataset.tableAutoTitle = "true";
            }
        });
    };

    const scheduleTableCellTitles = () => {
        if (tableTitleFrame) return;
        tableTitleFrame = requestAnimationFrame(() => {
            tableTitleFrame = 0;
            updateTableCellTitles();
        });
    };

    scheduleTableCellTitles();
    window.addEventListener("resize", scheduleTableCellTitles);

    const tableResizeObserver = new ResizeObserver(scheduleTableCellTitles);
    document.querySelectorAll(".table-responsive").forEach((container) => {
        tableResizeObserver.observe(container);
    });

    const tableContentObserver = new MutationObserver(scheduleTableCellTitles);
    document.querySelectorAll(".table").forEach((table) => {
        tableContentObserver.observe(table, {
            childList: true,
            characterData: true,
            subtree: true
        });
    });

    const actionMenus = document.querySelectorAll("details.table-actions-menu");

    const positionActionMenu = (menu) => {
        const summary = menu.querySelector(":scope > summary");
        const panel = menu.querySelector(":scope > .table-action-buttons");
        if (!menu.open || !summary || !panel) return;

        const triggerRect = summary.getBoundingClientRect();
        if (triggerRect.bottom < 0 || triggerRect.top > window.innerHeight) {
            menu.open = false;
            return;
        }

        const panelRect = panel.getBoundingClientRect();
        const edgePadding = 12;
        const gap = 4;
        const leftOfTrigger = triggerRect.left - panelRect.width - gap;
        const rightOfTrigger = triggerRect.right + gap;
        let left = leftOfTrigger;

        if (left < edgePadding && rightOfTrigger + panelRect.width <= window.innerWidth - edgePadding) {
            left = rightOfTrigger;
        }

        left = Math.max(
            edgePadding,
            Math.min(left, window.innerWidth - panelRect.width - edgePadding)
        );

        const spaceAbove = triggerRect.top - gap - edgePadding;
        const spaceBelow = window.innerHeight - triggerRect.bottom - gap - edgePadding;
        const opensUp = panelRect.height > spaceBelow && spaceAbove > spaceBelow;
        const top = opensUp
            ? triggerRect.top - panelRect.height - gap
            : triggerRect.bottom + gap;

        panel.style.left = `${left}px`;
        panel.style.top = `${Math.max(
            edgePadding,
            Math.min(top, window.innerHeight - panelRect.height - edgePadding)
        )}px`;
    };

    actionMenus.forEach((menu) => {
        menu.addEventListener("toggle", () => {
            if (menu.open) {
                requestAnimationFrame(() => positionActionMenu(menu));
            }
        });
    });

    const repositionOpenActionMenus = () => {
        actionMenus.forEach(positionActionMenu);
    };

    window.addEventListener("resize", repositionOpenActionMenus);
    window.addEventListener("scroll", repositionOpenActionMenus, true);

    document.addEventListener("click", (event) => {
        const target = event.target;
        if (!(target instanceof Element)) return;

        actionMenus.forEach((menu) => {
            if (menu.open && !menu.contains(target)) {
                menu.open = false;
            }
        });
    });

    const toggle = document.querySelector(".sidebar-toggle");
    const close = document.querySelector(".sidebar-close");
    const sidebar = document.getElementById("appSidebar");
    const appShell = document.querySelector(".app-shell");
    const desktopQuery = window.matchMedia("(min-width: 992px)");

    if (!toggle || !sidebar || !appShell) return;

    const sidebarNav = sidebar.querySelector(".sidebar-nav");
    const sidebarScrollKey = "booksales.sidebarScrollTop";

    if (sidebarNav) {
        const savedScrollTop = sessionStorage.getItem(sidebarScrollKey);
        if (savedScrollTop !== null) {
            const scrollTop = Number(savedScrollTop);
            if (Number.isFinite(scrollTop)) {
                sidebarNav.scrollTop = scrollTop;
            }
            sessionStorage.removeItem(sidebarScrollKey);
        }

        sidebarNav.addEventListener("click", (event) => {
            const target = event.target;
            if (!(target instanceof Element)) return;

            const link = target.closest("a.sidebar-link");
            if (
                !link ||
                link.target === "_blank" ||
                event.button !== 0 ||
                event.metaKey ||
                event.ctrlKey ||
                event.shiftKey ||
                event.altKey
            ) {
                return;
            }

            sessionStorage.setItem(sidebarScrollKey, String(sidebarNav.scrollTop));
        });
    }

    const updateToggle = () => {
        const isExpanded = desktopQuery.matches
            ? !appShell.classList.contains("sidebar-collapsed")
            : sidebar.classList.contains("sidebar-open");
        const label = desktopQuery.matches
            ? (isExpanded ? "Thu gọn menu" : "Mở rộng menu")
            : (isExpanded ? "Đóng menu" : "Mở menu");

        toggle.setAttribute("aria-expanded", String(isExpanded));
        toggle.setAttribute("aria-label", label);
        toggle.title = label;
    };

    if (desktopQuery.matches && localStorage.getItem("booksales.sidebarCollapsed") === "true") {
        appShell.classList.add("sidebar-collapsed");
    }

    updateToggle();

    toggle.addEventListener("click", () => {
        if (desktopQuery.matches) {
            const isCollapsed = appShell.classList.toggle("sidebar-collapsed");
            localStorage.setItem("booksales.sidebarCollapsed", String(isCollapsed));
        } else {
            sidebar.classList.toggle("sidebar-open");
        }

        updateToggle();
    });

    close?.addEventListener("click", () => {
        sidebar.classList.remove("sidebar-open");
        updateToggle();
    });

    document.addEventListener("click", (event) => {
        if (desktopQuery.matches || !sidebar.classList.contains("sidebar-open")) {
            return;
        }

        if (!sidebar.contains(event.target) && !toggle.contains(event.target)) {
            sidebar.classList.remove("sidebar-open");
            updateToggle();
        }
    });

    desktopQuery.addEventListener("change", () => {
        sidebar.classList.remove("sidebar-open");
        updateToggle();
    });
})();

// Write your JavaScript code.
