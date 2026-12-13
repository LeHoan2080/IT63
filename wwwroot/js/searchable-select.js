// Ô chọn có tìm kiếm cho các field many2one: thêm thuộc tính data-searchable vào <select>.
// <select> gốc vẫn được giữ (ẩn) để submit form, validation và các script hiện có không đổi;
// phía trên là ô nhập để gõ tìm theo tên (không phân biệt hoa thường, có dấu hay không dấu).
// Thêm data-detail-url="/Controller/Details" thì có nút ↗ mở thông tin bản ghi đang chọn (tab mới, không mất dữ liệu đang nhập).
(() => {
    const SELECTOR = "select[data-searchable]";
    const MAX_RESULTS = 200;

    const normalize = (value) => (value || "")
        .normalize("NFD")
        .replace(/[̀-ͯ]/g, "")
        .replace(/đ/g, "d")
        .replace(/Đ/g, "D")
        .toLowerCase()
        .replace(/\s+/g, " ")
        .trim();

    const optionText = (option) => option.textContent.replace(/\s+/g, " ").trim();

    const panel = document.createElement("div");
    panel.className = "m2o-panel";
    panel.id = "m2o-panel";
    panel.setAttribute("role", "listbox");
    panel.hidden = true;
    document.body.appendChild(panel);

    let active = null;      // { input, select }
    let items = [];         // các <option> đang hiển thị
    let highlighted = -1;

    const wrapperOf = (element) => element.closest(".m2o");
    const selectOf = (input) => wrapperOf(input).querySelector("select");
    const inputOf = (select) => wrapperOf(select).querySelector(".m2o-input");

    function sync(wrapper) {
        const select = wrapper.querySelector("select");
        const input = wrapper.querySelector(".m2o-input");
        if (!select || !input) return;
        const option = select.selectedOptions[0];
        input.value = option && option.value !== "" ? optionText(option) : "";
        input.disabled = select.disabled;
        if (select.value !== "") input.classList.remove("is-invalid");

        const link = wrapper.querySelector(".m2o-link");
        if (link) {
            const hasValue = select.value !== "";
            link.hidden = !hasValue;
            if (hasValue) {
                link.href = `${select.dataset.detailUrl.replace(/\/$/, "")}/${encodeURIComponent(select.value)}`;
                link.title = `Mở thông tin: ${input.value}`;
                link.setAttribute("aria-label", link.title);
            }
        }
    }

    function enhance(select) {
        const existing = wrapperOf(select);
        if (existing) {
            sync(existing);
            return;
        }

        const wrapper = document.createElement("div");
        wrapper.className = "m2o";
        select.parentNode.insertBefore(wrapper, select);

        const input = document.createElement("input");
        input.type = "text";
        input.className = "form-select m2o-input";
        input.autocomplete = "off";
        input.spellcheck = false;
        input.setAttribute("role", "combobox");
        input.setAttribute("aria-autocomplete", "list");
        input.setAttribute("aria-expanded", "false");
        input.setAttribute("aria-controls", panel.id);
        const empty = select.querySelector('option[value=""]');
        input.placeholder = empty ? optionText(empty) : "Gõ để tìm...";
        if (select.id) {
            input.setAttribute("aria-labelledby", select.id + "-label");
            const label = document.querySelector(`label[for="${CSS.escape(select.id)}"]`);
            if (label) {
                label.id = label.id || select.id + "-label";
                label.addEventListener("click", (event) => {
                    event.preventDefault();
                    inputOf(select).focus();
                });
            }
        }

        wrapper.append(input, select);
        if (select.dataset.detailUrl) {
            const link = document.createElement("a");
            link.className = "m2o-link";
            link.target = "_blank";
            link.rel = "noopener";
            link.textContent = "↗";
            link.hidden = true;
            wrapper.classList.add("m2o-has-link");
            wrapper.appendChild(link);
        }
        select.classList.add("m2o-native");
        select.tabIndex = -1;
        select.setAttribute("aria-hidden", "true");
        sync(wrapper);
    }

    function render(query) {
        const words = normalize(query).split(" ").filter(Boolean);
        const options = [...active.select.options];
        panel.innerHTML = "";
        items = [];
        highlighted = -1;
        let total = 0;

        for (const option of options) {
            if (option.value === "") {
                // Dòng trống (để bỏ chọn) chỉ hiện khi chưa gõ gì.
                if (words.length) continue;
            } else if (option.disabled) {
                continue;
            } else if (words.length) {
                const text = normalize(optionText(option));
                if (!words.every((word) => text.includes(word))) continue;
            }

            total++;
            if (items.length >= MAX_RESULTS) continue;

            const row = document.createElement("div");
            row.className = "m2o-option";
            row.id = `m2o-option-${items.length}`;
            row.setAttribute("role", "option");
            row.dataset.index = String(items.length);
            row.textContent = optionText(option);
            if (option.value === "") row.classList.add("m2o-option-empty");
            if (option.selected && option.value !== "") {
                row.classList.add("selected");
                row.setAttribute("aria-selected", "true");
            }
            panel.appendChild(row);
            items.push(option);
        }

        if (!items.length) {
            panel.insertAdjacentHTML("beforeend", '<div class="m2o-empty">Không tìm thấy kết quả</div>');
        } else if (total > items.length) {
            panel.insertAdjacentHTML("beforeend",
                `<div class="m2o-empty">Còn ${total - items.length} kết quả, gõ thêm để lọc</div>`);
        }

        const selectedIndex = items.findIndex((option) => option.selected && option.value !== "");
        setHighlight(words.length ? (items[0]?.value === "" ? 1 : 0) : selectedIndex);
    }

    function setHighlight(index) {
        const rows = panel.querySelectorAll(".m2o-option");
        rows.forEach((row) => row.classList.remove("active"));
        highlighted = index >= 0 && index < rows.length ? index : -1;
        if (highlighted >= 0) {
            rows[highlighted].classList.add("active");
            rows[highlighted].scrollIntoView({ block: "nearest" });
            active.input.setAttribute("aria-activedescendant", rows[highlighted].id);
        } else {
            active?.input.removeAttribute("aria-activedescendant");
        }
    }

    function position() {
        if (!active) return;
        const rect = active.input.getBoundingClientRect();
        const spaceBelow = window.innerHeight - rect.bottom;
        const height = Math.min(panel.scrollHeight, 280);
        panel.style.left = `${rect.left}px`;
        panel.style.width = `${Math.max(rect.width, 220)}px`;
        panel.style.top = spaceBelow < height + 8 && rect.top > spaceBelow
            ? `${Math.max(rect.top - height - 2, 4)}px`
            : `${rect.bottom + 2}px`;
    }

    function open(input, query) {
        if (input.disabled) return;
        active = { input, select: selectOf(input) };
        panel.hidden = false;
        render(query);
        position();
        input.setAttribute("aria-expanded", "true");
    }

    function close() {
        if (!active) return;
        active.input.setAttribute("aria-expanded", "false");
        active.input.removeAttribute("aria-activedescendant");
        panel.hidden = true;
        panel.innerHTML = "";
        active = null;
    }

    function setValue(select, value) {
        if (select.value === value) return;
        select.value = value;
        select.dispatchEvent(new Event("change", { bubbles: true }));
        // Kiểm tra lại ngay nếu field đang báo lỗi validation.
        if (window.jQuery && select.classList.contains("input-validation-error")) {
            const $select = window.jQuery(select);
            if ($select.closest("form").data("validator")) $select.valid();
        }
    }

    function choose(index) {
        const option = items[index];
        if (!active || !option) return;
        const { input, select } = active;
        close();
        setValue(select, option.value);
        sync(wrapperOf(input));
    }

    // Rời ô nhập: nếu đã xóa hết chữ thì bỏ chọn, ngược lại trả lại tên đang chọn.
    function commit(input) {
        const select = selectOf(input);
        if (input.value.trim() === "" && select.querySelector('option[value=""]')) {
            setValue(select, "");
        }
        sync(wrapperOf(input));
    }

    document.addEventListener("focusin", (event) => {
        if (event.target.matches?.(".m2o-input")) {
            event.target.select();
        } else if (event.target.matches?.(".m2o-native")) {
            inputOf(event.target).focus();
        }
    });

    document.addEventListener("click", (event) => {
        const input = event.target.closest?.(".m2o-input");
        if (input && !(active && active.input === input)) open(input, "");
    });

    document.addEventListener("input", (event) => {
        if (!event.target.matches?.(".m2o-input")) return;
        if (active && active.input === event.target) {
            render(event.target.value);
            position();
        } else {
            open(event.target, event.target.value);
        }
    });

    document.addEventListener("keydown", (event) => {
        const input = event.target;
        if (!input.matches?.(".m2o-input")) return;
        const isOpen = active && active.input === input;
        const count = panel.querySelectorAll(".m2o-option").length;

        switch (event.key) {
            case "ArrowDown":
                event.preventDefault();
                if (!isOpen) open(input, "");
                else setHighlight(Math.min(highlighted + 1, count - 1));
                break;
            case "ArrowUp":
                event.preventDefault();
                if (isOpen) setHighlight(Math.max(highlighted - 1, 0));
                break;
            case "Enter":
                if (isOpen) {
                    event.preventDefault();
                    if (highlighted >= 0) choose(highlighted);
                }
                break;
            case "Tab":
                // Đã gõ tìm (chữ khác tên đang chọn) thì Tab chọn luôn dòng đang được tô sáng.
                if (isOpen && highlighted >= 0 && input.value.trim() !== "" &&
                    input.value !== (selectOf(input).selectedOptions[0]?.textContent.replace(/\s+/g, " ").trim() ?? "")) {
                    choose(highlighted);
                }
                break;
            case "Escape":
                if (isOpen) {
                    event.preventDefault();
                    close();
                    sync(wrapperOf(input));
                }
                break;
        }
    });

    document.addEventListener("focusout", (event) => {
        if (!event.target.matches?.(".m2o-input")) return;
        if (active && active.input === event.target) close();
        commit(event.target);
    });

    // Giữ focus ở ô nhập khi bấm vào danh sách.
    panel.addEventListener("mousedown", (event) => event.preventDefault());
    panel.addEventListener("click", (event) => {
        const row = event.target.closest(".m2o-option");
        if (row) choose(Number(row.dataset.index));
    });
    panel.addEventListener("mousemove", (event) => {
        const row = event.target.closest(".m2o-option");
        if (row && Number(row.dataset.index) !== highlighted) setHighlight(Number(row.dataset.index));
    });

    window.addEventListener("resize", position);
    window.addEventListener("scroll", (event) => {
        if (event.target !== panel) position();
    }, true);

    // Giá trị <select> bị đổi bằng sự kiện change (từ script khác) thì cập nhật lại ô nhập.
    document.addEventListener("change", (event) => {
        if (event.target.matches?.(".m2o-native")) sync(wrapperOf(event.target));
    });

    // Báo lỗi "bắt buộc chọn" của trình duyệt: đưa focus về ô nhập.
    document.addEventListener("invalid", (event) => {
        if (event.target.matches?.(".m2o-native")) inputOf(event.target).classList.add("is-invalid");
    }, true);

    // Áp dụng cho các ô chọn có sẵn và các dòng thêm mới (clone) sau này.
    document.querySelectorAll(SELECTOR).forEach(enhance);
    new MutationObserver((mutations) => {
        for (const mutation of mutations) {
            for (const node of mutation.addedNodes) {
                if (node.nodeType !== Node.ELEMENT_NODE || panel.contains(node)) continue;
                if (node.matches(SELECTOR)) enhance(node);
                node.querySelectorAll(SELECTOR).forEach(enhance);
            }
        }
    }).observe(document.body, { childList: true, subtree: true });
})();
