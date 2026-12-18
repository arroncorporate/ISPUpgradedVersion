(() => {
    "use strict";

    // ── Tiny DOM helper ────────────────────────────────────────────────────────
    const $ = id => document.getElementById(id);

    // ── Configuration ──────────────────────────────────────────────────────────
    const API = "/CarAboveRiskQuotation";
    const params = new URLSearchParams(location.search);
    // Default productId = 9 (CAR Above Risk, matching the legacy ?Info=9).
    const productId = params.get("Info") || params.get("info") || "9";

    // Session keys set by VerifyOTP.html (same as CGL / IAR / EAR pages).
    const loginId = sessionStorage.getItem("loginId") || sessionStorage.getItem("OTPUserID") || "";
    const loginType = sessionStorage.getItem("loginType") || sessionStorage.getItem("TempLoginType") || "";

    // Paging state. activeSearch holds the filter body while search results are shown.
    let currentPage = 1;
    let pageSize = 50;
    let totalRows = 0;
    let activeSearch = null;

    // ── Auth headers ───────────────────────────────────────────────────────────
    const apiHeaders = (extra = {}) => {
        const h = { Accept: "application/json", ...extra };
        if (loginId) h["X-Login-Id"] = loginId;
        if (loginType) h["X-Login-Type"] = loginType;
        const token = sessionStorage.getItem("authToken") || localStorage.getItem("authToken");
        if (token) h["Authorization"] = `Bearer ${token}`;
        return h;
    };

    // ── Utility helpers ────────────────────────────────────────────────────────

    /** Case-insensitive property lookup with fallback keys. */
    const val = (row, ...keys) => {
        if (!row) return "";
        for (const k of keys) {
            const actual = Object.keys(row).find(x => x.toLowerCase() === k.toLowerCase());
            if (actual && row[actual] !== undefined && row[actual] !== null) return row[actual];
        }
        return "";
    };

    const escapeHtml = s =>
        String(s ?? "").replace(/[&<>"']/g, c =>
            ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));

    const dateObj = v => (v ? new Date(v) : null);

    /** Formats a value as dd/MM/yyyy or "-". */
    const dateText = v => {
        const d = dateObj(v);
        return d && !isNaN(d) ? d.toLocaleDateString("en-GB") : "-";
    };

    /** Formats a value as HH:mm or "-". */
    const timeText = v => {
        const d = dateObj(v);
        if (!d || isNaN(d)) return "-";
        return d.toLocaleTimeString("en-GB", { hour: "2-digit", minute: "2-digit", hour12: false });
    };

    /** Formats a number in Indian locale with thousands separators, or "-". */
    const money = v => {
        const n = Number(v);
        return Number.isFinite(n) ? n.toLocaleString("en-IN") : "-";
    };

    const isTrue = v => v === true || v === 1 || String(v).toLowerCase() === "true";

    function alertMessage(id, msg) {
        const el = $(id);
        el.textContent = msg || "";
        el.hidden = !msg;
    }

    async function readError(r) {
        try {
            const j = await r.json();
            return j.message || j.title || `Request failed (${r.status})`;
        } catch {
            return `Request failed (${r.status})`;
        }
    }

    function validDate(s) {
        const [d, m, y] = s.split("/").map(Number);
        const x = new Date(y, m - 1, d);
        return x.getFullYear() === y && x.getMonth() === m - 1 && x.getDate() === d;
    }

    // ── SVG icon set ───────────────────────────────────────────────────────────
    const ICON = {
        edit: `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"
              stroke-linecap="round" stroke-linejoin="round">
             <path d="M12 20h9"/>
             <path d="M16.5 3.5a2.12 2.12 0 0 1 3 3L8 18l-4 1 1-4Z"/>
           </svg>`,
        slip: `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"
              stroke-linecap="round" stroke-linejoin="round">
             <path d="M6 2h9l5 5v15H6z"/>
             <path d="M14 2v6h6M9 13h8M9 17h8"/>
           </svg>`,
        del: `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"
              stroke-linecap="round" stroke-linejoin="round">
             <path d="M3 6h18M8 6V4h8v2M19 6l-1 14H6L5 6M10 10v6M14 10v6"/>
           </svg>`
    };

    // ── Filter box setup ───────────────────────────────────────────────────────

    const months = [
        "January", "February", "March", "April", "May", "June",
        "July", "August", "September", "October", "November", "December"
    ];
    months.forEach((m, i) => $("month").add(new Option(m, String(i + 1))));

    const currentYear = new Date().getFullYear();
    for (let y = currentYear; y >= 2020; y--) $("year").add(new Option(String(y), String(y)));

    $("month").value = "0";
    $("year").value = String(currentYear);

    const footerYear = $("year-footer");
    if (footerYear) footerYear.textContent = currentYear;

    // Filter mode → [checkboxId, boxId]
    const boxes = {
        Month: ["byMonth", "monthFilterBox"],
        Name: ["byName", "nameFilterBox"],
        Date: ["byDate", "dateFilterBox"]
    };

    function syncBoxes() {
        const combine = $("combineFilters").checked;
        Object.values(boxes).forEach(([cb, box]) =>
            $(box).classList.toggle("selected", combine || $(cb).checked));
    }

    /** Without "Combine", only one filter radio can be active at a time. */
    function chooseMode(mode) {
        Object.entries(boxes).forEach(([m, [cb]]) => { $(cb).checked = m === mode; });
        syncBoxes();
    }

    Object.entries(boxes).forEach(([mode, [cb]]) => {
        $(cb).addEventListener("change", () => {
            if ($(cb).checked) chooseMode(mode); else syncBoxes();
        });
    });

    $("combineFilters").addEventListener("change", syncBoxes);

    ["month", "year"].forEach(id =>
        $(id).addEventListener("change", () => {
            if (!$("combineFilters").checked) chooseMode("Month");
        }));

    $("insuredName").addEventListener("input", () => {
        if (!$("combineFilters").checked) chooseMode("Name");
    });

    $("generateDate").addEventListener("input", e => {
        if (!$("combineFilters").checked) chooseMode("Date");
        // Auto-insert "/" separators as the user types (dd/mm/yyyy).
        let v = e.target.value.replace(/\D/g, "").slice(0, 8);
        if (v.length > 4) v = v.slice(0, 2) + "/" + v.slice(2, 4) + "/" + v.slice(4);
        else if (v.length > 2) v = v.slice(0, 2) + "/" + v.slice(2);
        e.target.value = v;
    });

    // ── Grid rendering ─────────────────────────────────────────────────────────

    function render(rows) {
        $("quotesBody").innerHTML = rows.map((r, i) => {
            // CAR-specific column names (Car_ prefix, not Ear_).
            const quoteId = val(r, "PK_Above_QuoteID");
            const insured = val(r, "CAR_NameofInsured", "Car_NameofInsured", "CAR_NameOfInsured");
            const description = val(r, "CAR_Project_Description", "Car_Project_Description");
            const cdate = val(r, "Car_Cdate", "CAR_Cdate");

            // Policy period: prefer the computed string from the C# model (SDate - EDate);
            // fall back to a raw CAR_PolicyPeriod string if present.
            const sDate = val(r, "CAR_Policy_SDate", "Car_Policy_SDate");
            const eDate = val(r, "CAR_Policy_EDate", "Car_Policy_EDate");
            const rawPeriod = val(r, "CAR_PolicyPeriod", "Car_PolicyPeriod");
            const period = (sDate && eDate)
                ? `${dateText(sDate)} - ${dateText(eDate)}`
                : (rawPeriod || "-");
            // Generate_Slip_Status can be "yes"/"Yes" (legacy) or "Generated"/"generated"
            // (current DB value). Accept both so the badge renders correctly either way.
            const genStatusRaw = String(val(r, "Generate_Slip_Status") || "").toLowerCase().trim();
            const generated = genStatusRaw === "yes" || genStatusRaw === "generated"
                || genStatusRaw === "1" || genStatusRaw === "true";
            const transferred = isTrue(val(r, "ps_isTransfer"));

            return `<tr>
        <td>${(currentPage - 1) * pageSize + i + 1}</td>
        <td>${escapeHtml(
                val(r, "UniqueNumber", "uniqueNumber", "CAR_UniqueNumber",
                    "QuoteNumber", "QuoteNo") || "-")}</td>
        <td>${dateText(cdate)}</td>
        <td>${timeText(cdate)}</td>
        <td><div class="iar-name">${escapeHtml(insured)}</div></td>
        <td>${escapeHtml(description || "-")}</td>
        <td>${escapeHtml(period || "-")}</td>
        <td style="text-align:right">${money(val(r, "CAR_Final_Premium", "Car_Final_Premium"))}</td>
        <td>${escapeHtml(val(r, "login_FirstName"))}</td>
        <td>
          <span class="cgl-badge ${generated ? "cgl-status-ok" : "cgl-status-pending"}">
            ${generated ? "Generated" : "Pending"}
          </span>
        </td>
        <td>
          <span class="cgl-badge ${transferred ? "cgl-status-ok" : "cgl-status-pending"}">
            ${transferred ? "Transferred" : "Pending"}
          </span>
        </td>
        <td>
          <div class="cgl-actions">
            <button type="button" class="cgl-icon-btn edit"
                    data-action="edit"   data-id="${escapeHtml(quoteId)}"
                    title="Edit quotation"   aria-label="Edit quotation">${ICON.edit}</button>
            <button type="button" class="cgl-icon-btn slip"
                    data-action="slip"   data-id="${escapeHtml(quoteId)}"
                    title="Generate Slip"    aria-label="Generate slip">${ICON.slip}</button>
            <button type="button" class="cgl-icon-btn delete"
                    data-action="delete" data-id="${escapeHtml(quoteId)}"
                    title="Delete quotation" aria-label="Delete quotation">${ICON.del}</button>
          </div>
        </td>
      </tr>`;
        }).join("");

        $("quotesTableWrap").hidden = rows.length === 0;
        $("emptyState").hidden = rows.length !== 0;
        $("countBadge").textContent =
            `${totalRows} ${totalRows === 1 ? "Quotation" : "Quotations"}`;
        renderPagination();
    }

    function renderPagination() {
        const totalPages = Math.max(1, Math.ceil(totalRows / pageSize));
        $("paginationBar").hidden = totalRows === 0 || totalPages <= 1;
        $("pageInfo").textContent = `Page ${currentPage} of ${totalPages}`;
        $("prevPage").disabled = currentPage <= 1;
        $("nextPage").disabled = currentPage >= totalPages;
    }

    /** Applies one server page: { rows, totalRows, page, pageSize }. */
    function showPage(data) {
        const rows = data?.rows ?? data?.Rows ?? [];
        totalRows = Number(data?.totalRows ?? data?.TotalRows ?? rows.length);
        currentPage = Number(data?.page ?? data?.Page ?? 1);
        pageSize = Number(data?.pageSize ?? data?.PageSize ?? pageSize);
        render(rows);
    }

    async function fetchPage(page) {
        const options = { credentials: "same-origin", cache: "no-store" };
        const res = activeSearch
            ? await fetch(`${API}/ApiSearch`, {
                ...options,
                method: "POST",
                headers: apiHeaders({ "Content-Type": "application/json" }),
                body: JSON.stringify({ ...activeSearch, page })
            })
            : await fetch(`${API}/ApiList?page=${page}`, { ...options, headers: apiHeaders() });
        if (!res.ok) throw new Error(await readError(res));
        showPage(await res.json());
    }

    // ── Data loading ───────────────────────────────────────────────────────────

    async function load(page = 1) {
        alertMessage("errorMessage", "");
        $("quotesLoading").hidden = false;
        try {
            await fetchPage(page);
        } catch (e) {
            alertMessage("errorMessage", e.message || "Unable to load quotations.");
            totalRows = 0;
            currentPage = 1;
            render([]);
        } finally {
            $("quotesLoading").hidden = true;
        }
    }

    // ── Search ─────────────────────────────────────────────────────────────────

    async function search() {
        alertMessage("errorMessage", "");
        alertMessage("successMessage", "");

        const combine = $("combineFilters").checked;
        const mode = Object.keys(boxes).find(m => $(boxes[m][0]).checked) || "";

        if (!combine && !mode)
            return alertMessage("errorMessage", "Please select a filter option to search.");

        const useMonth = combine || mode === "Month";
        const useName = combine || mode === "Name";
        const useDate = combine || mode === "Date";
        const name = $("insuredName").value.trim();
        const date = $("generateDate").value.trim();

        if (useMonth && Number($("month").value) === 0)
            return alertMessage("errorMessage", "Please select a month.");
        if (useName && !name)
            return alertMessage("errorMessage", "Please enter a name to search.");
        if (useDate && (!/^\d{2}\/\d{2}\/\d{4}$/.test(date) || !validDate(date)))
            return alertMessage("errorMessage", "Please enter a valid date (dd/mm/yyyy).");

        const previousSearch = activeSearch;
        activeSearch = {
            searchMode: mode,
            combineFilters: combine,
            month: Number($("month").value),
            year: Number($("year").value),
            name,
            generateDate: date
        };
        try {
            await fetchPage(1);
        } catch (e) {
            activeSearch = previousSearch;
            alertMessage("errorMessage", e.message || "Search failed.");
        }
    }

    // ── Reset ──────────────────────────────────────────────────────────────────

    function reset() {
        Object.values(boxes).forEach(([cb]) => ($(cb).checked = false));
        $("combineFilters").checked = false;
        syncBoxes();
        $("month").value = "0";
        $("year").value = String(currentYear);
        $("insuredName").value = "";
        $("generateDate").value = "";
        alertMessage("errorMessage", "");
        alertMessage("successMessage", "");
        activeSearch = null;
        load();
    }

    $("prevPage").addEventListener("click", () => load(currentPage - 1));
    $("nextPage").addEventListener("click", () => load(currentPage + 1));

    // ── Row action handler ─────────────────────────────────────────────────────

    $("quotesBody").addEventListener("click", async e => {
        const b = e.target.closest("button[data-action]");
        if (!b) return;

        const id = Number(b.dataset.id);
        if (!id) return;

        alertMessage("errorMessage", "");
        alertMessage("successMessage", "");

        try {
            // ── Delete ──────────────────────────────────────────────────────────────
            if (b.dataset.action === "delete") {
                if (!confirm("Are you sure you want to delete this quotation?")) return;
                const res = await fetch(`${API}/Delete/${id}`, {
                    method: "DELETE",
                    credentials: "same-origin",
                    headers: apiHeaders()
                });
                if (!res.ok) throw new Error(await readError(res));
                // The server clamps the page, so deleting the last row steps back one.
                activeSearch = null;
                await load(currentPage);
                alertMessage("successMessage", "Quotation deleted successfully.");
                return;
            }

            // ── Edit / Slip — both need the latest QuotationID first ────────────────
            const res = await fetch(`${API}/Latest/${id}`, {
                credentials: "same-origin",
                cache: "no-store",
                headers: apiHeaders()
            });
            if (!res.ok) throw new Error(await readError(res));
            const data = await res.json();
            const quotationId = data.quotationId ?? data.QuotationId;
            if (!quotationId)
                throw new Error("This quotation has no saved details yet. Open Premium Calculation and save first.");

            const q = new URLSearchParams({ Info: productId, quoteId: id, quotationId });

            if (b.dataset.action === "edit")
                location.href = `/CAR/car-calc.html?${q}`;

            if (b.dataset.action === "slip")
                location.href = `/CAR/car-generate-slip.html?${q}`;

        } catch (err) {
            alertMessage("errorMessage", err.message || "Action failed.");
        }
    });

    // ── Button wiring ──────────────────────────────────────────────────────────

    $("searchQuotes").addEventListener("click", search);
    $("resetSearch").addEventListener("click", reset);
    $("newQuote").addEventListener("click", () =>
        location.href = `/CAR/car-calc.html?Info=${encodeURIComponent(productId)}`);
    $("logoutBtn")?.addEventListener("click", () => {
        sessionStorage.clear();
        window.location.replace("/AdminLogin.html");
    });

    // ── Boot ───────────────────────────────────────────────────────────────────

    if (!loginId) {
        window.location.replace("/AdminLogin.html");
        return;
    }

    // Show any success/error carried in the query string (e.g. after a redirect).
    if (params.get("success")) alertMessage("successMessage", params.get("success"));
    if (params.get("error")) alertMessage("errorMessage", params.get("error"));

    load();
})();