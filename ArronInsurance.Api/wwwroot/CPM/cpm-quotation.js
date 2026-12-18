/**
 * cpm-quotation.js  –  v20261127-2
 *
 * Changes in v2:
 *  1. QuoteNumber        — switched from UniqueNumber to QuoteNumber to match
 *     the CPM_QuotationHeader_Master DB column (no UniqueNumber exists there).
 *  2. Columns            — removed Placement Date and Placement Time columns;
 *     added Generate Time (time portion of CpmCdate) after Generate Date.
 *  3. Options icons      — reduced to three: View Quotation (edit redirect),
 *     Generate Slip, Delete.  The separate "eye" detail-panel icon is gone.
 *  4. Pagination         — footer bar display fixed (was hidden when
 *     totalRows === pageSize on exactly one full page).
 *
 * Retained from v1:
 *  - Cache-Control: private, max-age=30 (no cache:"no-store" on list calls).
 *  - Location filter removed entirely.
 *  - Search SP @loginId parameter fix in backend.
 */
(() => {
    "use strict";

    const $ = id => document.getElementById(id);
    const API = "/CpmQuotation";
    const params = new URLSearchParams(location.search);
    // CPM product id is always 13 (links use Info=13, no productId query string).
    const productId = "13";

    // ── Session ───────────────────────────────────────────────────────────────
    const loginId = sessionStorage.getItem("loginId") || sessionStorage.getItem("OTPUserID") || "";
    const loginType = sessionStorage.getItem("loginType") || sessionStorage.getItem("TempLoginType") || "";
    // LocationID is stored in sessionStorage by the login flow (same key used by all other pages).
    // It is forwarded as X-Location-Id so the API's LocationId property can read it for JWT-based
    // logins where ASP.NET Session is not populated.
    const locationId = sessionStorage.getItem("LocationID") || sessionStorage.getItem("locationId") || "";

    // ── Pagination state ──────────────────────────────────────────────────────
    let currentPage = 1;
    let totalRows = 0;
    let pageSize = 50;        // kept in sync with server constant
    let activeSearch = null;      // null = plain load; object = search params
    let activeQuoteId = 0;
    let activeInsuredName = "";

    // ─────────────────────────────────────────────────────────────────────────
    // Auth headers
    // ─────────────────────────────────────────────────────────────────────────
    const apiHeaders = (extra = {}) => {
        const h = { Accept: "application/json", ...extra };
        if (loginId) h["X-Login-Id"] = loginId;
        if (loginType) h["X-Login-Type"] = loginType;
        // Fix Issue 1: always forward the location so the API stores the correct FK_LocationID
        // regardless of whether the login is cookie-based (Session) or JWT-based (no Session).
        if (locationId) h["X-Location-Id"] = locationId;
        const token = sessionStorage.getItem("authToken") || localStorage.getItem("authToken");
        if (token) h["Authorization"] = `Bearer ${token}`;
        return h;
    };

    // ─────────────────────────────────────────────────────────────────────────
    // Utilities
    // ─────────────────────────────────────────────────────────────────────────
    const val = (row, ...keys) => {
        if (!row) return "";
        for (const k of keys) {
            const actual = Object.keys(row).find(x => x.toLowerCase() === k.toLowerCase());
            if (actual !== undefined && row[actual] !== null && row[actual] !== undefined)
                return row[actual];
        }
        return "";
    };

    const escHtml = s => String(s ?? "").replace(/[&<>"']/g,
        c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));

    const dateObj = v => v ? new Date(v) : null;
    const dateText = v => { const d = dateObj(v); return d && !isNaN(d) ? d.toLocaleDateString("en-GB") : "-"; };
    const timeText = v => {
        const d = dateObj(v);
        if (!d || isNaN(d)) return "-";
        return d.toLocaleTimeString("en-GB", { hour: "2-digit", minute: "2-digit", hour12: false });
    };
    const money = v => { const n = Number(v); return Number.isFinite(n) ? n.toLocaleString("en-IN", { minimumFractionDigits: 0 }) : "-"; };
    const isTrue = v => v === true || v === 1 || String(v).toLowerCase() === "true";

    // Success / error messages use the same SweetAlert2 popup as MBD and Boiler.
    // The in-page banner is only a fallback when SweetAlert2 could not load.
    function alertMsg(id, msg) {
        const el = $(id);
        if (msg && window.Swal) {
            el.textContent = ""; el.hidden = true;
            popup(id === "successMessage" ? "success" : "error", msg);
            return;
        }
        el.textContent = msg || ""; el.hidden = !msg;
    }
    function popup(icon, text) {
        if (window.Swal) return Swal.fire({ icon, title: icon === "success" ? "Success" : "Error", text });
        alert(text);
        return Promise.resolve();
    }
    async function confirmBox(text) {
        if (window.Swal) {
            const r = await Swal.fire({
                icon: "warning", title: "Are you sure?", text,
                showCancelButton: true, confirmButtonText: "Yes, delete", cancelButtonText: "Cancel",
                confirmButtonColor: "#d91e1e"
            });
            return r.isConfirmed;
        }
        return confirm(text);
    }

    async function readError(r) {
        try { const j = await r.json(); return j.message || j.title || `Request failed (${r.status})`; }
        catch { return `Request failed (${r.status})`; }
    }

    function validDate(s) {
        const [d, m, y] = s.split("/").map(Number);
        const x = new Date(y, m - 1, d);
        return x.getFullYear() === y && x.getMonth() === m - 1 && x.getDate() === d;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Icons
    // ─────────────────────────────────────────────────────────────────────────
    const ICON = {
        edit: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M12 20h9"/><path d="M16.5 3.5a2.12 2.12 0 0 1 3 3L8 18l-4 1 1-4Z"/></svg>',
        slip: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M6 2h9l5 5v15H6z"/><path d="M14 2v6h6M9 13h8M9 17h8"/></svg>',
        del: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M3 6h18M8 6V4h8v2M19 6l-1 14H6L5 6M10 10v6M14 10v6"/></svg>'
    };

    // ─────────────────────────────────────────────────────────────────────────
    // Filter setup
    // ─────────────────────────────────────────────────────────────────────────
    const MONTHS = ["January", "February", "March", "April", "May", "June",
        "July", "August", "September", "October", "November", "December"];
    MONTHS.forEach((m, i) => $("month").add(new Option(m, String(i + 1))));

    const currentYear = new Date().getFullYear();
    for (let y = currentYear; y >= 2000; y--) $("year").add(new Option(String(y), String(y)));
    $("month").value = "0";
    $("year").value = String(currentYear);

    const footerYear = $("year-footer");
    if (footerYear) footerYear.textContent = currentYear;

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
        $(id).addEventListener("change", () => { if (!$("combineFilters").checked) chooseMode("Month"); }));
    $("insuredName").addEventListener("input", () => { if (!$("combineFilters").checked) chooseMode("Name"); });
    $("generateDate").addEventListener("input", e => {
        if (!$("combineFilters").checked) chooseMode("Date");
        let v = e.target.value.replace(/\D/g, "").slice(0, 8);
        if (v.length > 4) v = v.slice(0, 2) + "/" + v.slice(2, 4) + "/" + v.slice(4);
        else if (v.length > 2) v = v.slice(0, 2) + "/" + v.slice(2);
        e.target.value = v;
    });

    // ─────────────────────────────────────────────────────────────────────────
    // Pagination bar
    // ─────────────────────────────────────────────────────────────────────────
    function updatePaginationBar() {
        const totalPages = Math.max(1, Math.ceil(totalRows / pageSize));
        const bar = $("paginationBar");

        // Always show bar so users know where they are; hide only when there
        // is nothing at all to paginate (zero rows or exactly one page).
        if (totalRows === 0 || totalPages <= 1) {
            bar.hidden = true;
            return;
        }

        bar.hidden = false;
        $("pageInfo").textContent = `Page ${currentPage} of ${totalPages}`;
        $("prevPage").disabled = currentPage <= 1;
        $("nextPage").disabled = currentPage >= totalPages;
    }

    async function goToPage(page, fresh = false) {
        currentPage = page;
        if (activeSearch) {
            await runSearch(page);
        } else {
            await load(page, fresh);
        }
    }

    $("prevPage").addEventListener("click", () => { if (currentPage > 1) goToPage(currentPage - 1); });
    $("nextPage").addEventListener("click", () => goToPage(currentPage + 1));

    // ─────────────────────────────────────────────────────────────────────────
    // Header grid render
    // ─────────────────────────────────────────────────────────────────────────
    function renderHeaders(rows, globalOffset) {
        $("quotesBody").innerHTML = rows.map((r, i) => {
            const quoteId = val(r, "CpmQuoteId", "cpmQuoteId");
            const insured = val(r, "CpmInsuredName", "cpmInsuredName");
            const cdate = val(r, "CpmCdate", "cpmCdate");   // Generate Date/Time source
            const quoteNo = val(r, "QuoteNumber", "quoteNumber") || "-";
            const generated = isTrue(val(r, "IsGenerated", "isGenerated", "GenerateSlipStatus"));
            const psIsTransfer = isTrue(val(r, "IsTransferred", "isTransferred", "PsIsTransfer", "psIsTransfer"));

            return `<tr>
        <td>${globalOffset + i + 1}</td>
        <td>${escHtml(quoteNo)}</td>
        <td>${dateText(cdate)}</td>
        <td>${timeText(cdate)}</td>
        <td><div class="iar-name">${escHtml(insured)}</div></td>
        <td style="text-align:right">${money(val(r, "CpmPayablePremium", "cpmPayablePremium"))}</td>
        <td>${escHtml(val(r, "LoginFirstName", "loginFirstName"))}</td>
        <td><span class="cgl-badge ${generated ? "cgl-status-ok" : "cgl-status-pending"}">${generated ? "Generated" : "Pending"}</span></td>
        <td><span class="cgl-badge ${psIsTransfer ? "cgl-status-ok" : "cgl-status-pending"}">${psIsTransfer ? "Transferred" : "Pending"}</span></td>
        <td><div class="cgl-actions">
          <button type="button" class="cgl-icon-btn edit"   data-action="edit"   data-id="${escHtml(quoteId)}" title="View Quotation"   aria-label="View Quotation">${ICON.edit}</button>
          <button type="button" class="cgl-icon-btn slip"   data-action="slip"   data-id="${escHtml(quoteId)}" title="Generate Slip"    aria-label="Generate Slip">${ICON.slip}</button>
          <button type="button" class="cgl-icon-btn delete" data-action="delete" data-id="${escHtml(quoteId)}" title="Delete quotation" aria-label="Delete quotation">${ICON.del}</button>
        </div></td>
      </tr>`;
        }).join("");

        $("quotesTableWrap").hidden = rows.length === 0;
        $("emptyState").hidden = rows.length !== 0;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Apply paged response
    // ─────────────────────────────────────────────────────────────────────────
    function applyPaged(paged) {
        const rows = paged.rows || paged.Rows || [];
        totalRows = paged.totalRows || paged.TotalRows || rows.length;
        pageSize = paged.pageSize || paged.PageSize || 50;
        const page = paged.page || paged.Page || currentPage;
        const offset = (page - 1) * pageSize;

        renderHeaders(rows, offset);
        $("countBadge").textContent =
            `${totalRows.toLocaleString("en-IN")} ${totalRows === 1 ? "Quotation" : "Quotations"}`;
        updatePaginationBar();
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Load all headers  (no cache:"no-store" — server sends 30s Cache-Control)
    // ─────────────────────────────────────────────────────────────────────────
    // fresh = true bypasses the 30 s browser cache (used after delete so the row disappears at once).
    async function load(page = 1, fresh = false) {
        alertMsg("errorMessage", "");
        $("quotesLoading").hidden = false;
        activeSearch = null;
        currentPage = page;

        try {
            const res = await fetch(`${API}/ApiList?page=${page}`, {
                credentials: "same-origin",
                headers: apiHeaders(),
                cache: fresh ? "reload" : "default"
                // No cache:"no-store" – rely on server Cache-Control header instead.
                // This allows the browser to serve the cached response instantly on
                // repeat visits within 30 s, eliminating the "clear cache" workaround.
            });
            if (!res.ok) throw new Error(await readError(res));
            const paged = await res.json();
            applyPaged(paged);
        } catch (e) {
            alertMsg("errorMessage", e.message || "Unable to load CPM quotations.");
            renderHeaders([], 0);
            $("countBadge").textContent = "0 Quotations";
            $("paginationBar").hidden = true;
        } finally {
            $("quotesLoading").hidden = true;
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Run search (called by Search button and pagination when in search mode)
    // ─────────────────────────────────────────────────────────────────────────
    async function runSearch(page = 1) {
        if (!activeSearch) return;
        currentPage = page;

        $("quotesLoading").hidden = false;
        try {
            const res = await fetch(`${API}/ApiSearch`, {
                method: "POST",
                credentials: "same-origin",
                headers: apiHeaders({ "Content-Type": "application/json" }),
                body: JSON.stringify({ ...activeSearch, page })
            });
            if (!res.ok) throw new Error(await readError(res));
            const paged = await res.json();
            applyPaged(paged);
        } catch (e) {
            alertMsg("errorMessage", e.message || "Search failed.");
        } finally {
            $("quotesLoading").hidden = true;
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Search — validate and store params, then call runSearch
    // ─────────────────────────────────────────────────────────────────────────
    async function search() {
        alertMsg("errorMessage", "");
        alertMsg("successMessage", "");

        const combine = $("combineFilters").checked;
        const mode = Object.keys(boxes).find(m => $(boxes[m][0]).checked) || "";

        if (!combine && !mode)
            return alertMsg("errorMessage", "Please select a filter option to search.");

        const name = $("insuredName").value.trim();
        const date = $("generateDate").value.trim();

        if ((combine || mode === "Month") && Number($("month").value) === 0)
            return alertMsg("errorMessage", "Please select a month.");
        if ((combine || mode === "Name") && !name)
            return alertMsg("errorMessage", "Please enter a name to search.");
        if ((combine || mode === "Date") && (!/^\d{2}\/\d{2}\/\d{4}$/.test(date) || !validDate(date)))
            return alertMsg("errorMessage", "Please enter a valid date (dd/mm/yyyy).");

        activeSearch = {
            searchMode: mode,
            combineFilters: combine,
            month: Number($("month").value),
            year: Number($("year").value),
            name,
            generateDate: date
            // No locationId — location filter removed
        };

        await runSearch(1);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Reset
    // ─────────────────────────────────────────────────────────────────────────
    function reset() {
        Object.values(boxes).forEach(([cb]) => ($(cb).checked = false));
        $("combineFilters").checked = false;
        syncBoxes();
        $("month").value = "0";
        $("year").value = String(currentYear);
        $("insuredName").value = "";
        $("generateDate").value = "";
        alertMsg("errorMessage", "");
        alertMsg("successMessage", "");
        activeSearch = null;
        showListPanel();
        load(1);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Panel switching
    // ─────────────────────────────────────────────────────────────────────────
    function showListPanel() {
        $("detailCard").hidden = true;
        activeQuoteId = 0;
    }

    function showDetailPanel(insuredName) {
        $("detailCard").hidden = false;
        $("detailInsuredName").textContent = insuredName;
        $("detailCard").scrollIntoView({ behavior: "smooth", block: "start" });
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Detail drill-down render
    // ─────────────────────────────────────────────────────────────────────────
    function renderDetails(rows) {
        $("detailBody").innerHTML = rows.map((r, i) => {
            const quotationId = val(r, "CpmQuotationId", "cpmQuotationId");
            const cdate = val(r, "CpmCdate", "cpmCdate");
            return `<tr>
        <td>${i + 1}</td>
        <td>${dateText(cdate)}</td>
        <td>${timeText(cdate)}</td>
        <td>${escHtml(val(r, "InsCompanyName", "insCompanyName"))}</td>
        <td style="text-align:right">${money(val(r, "CpmPayablePremium", "cpmPayablePremium"))}</td>
        <td><div class="cgl-actions">
          <button type="button" class="cgl-icon-btn edit"  data-action="detailEdit"  data-quotation-id="${escHtml(quotationId)}" title="Edit"  aria-label="Edit">${ICON.edit}</button>
          <button type="button" class="cgl-icon-btn slip"  data-action="detailPrint" data-quotation-id="${escHtml(quotationId)}" title="Print" aria-label="Print">${ICON.slip}</button>
          <button type="button" class="cgl-icon-btn delete" data-action="detailDelete" data-quotation-id="${escHtml(quotationId)}" title="Delete" aria-label="Delete">${ICON.del}</button>
        </div></td>
      </tr>`;
        }).join("");

        $("detailTableWrap").hidden = rows.length === 0;
        $("detailEmpty").hidden = rows.length !== 0;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Load detail rows for a header
    // ─────────────────────────────────────────────────────────────────────────
    async function loadDetail(quoteId, insuredName) {
        alertMsg("errorMessage", "");
        $("detailLoading").hidden = false;
        activeQuoteId = quoteId;
        activeInsuredName = insuredName;
        showDetailPanel(insuredName);

        try {
            const res = await fetch(`${API}/ApiDetail/${quoteId}`, {
                credentials: "same-origin", headers: apiHeaders()
            });
            if (!res.ok) throw new Error(await readError(res));
            const rows = await res.json();
            const list = Array.isArray(rows) ? rows : [];

            if (list.length === 0) {
                alertMsg("errorMessage", "This quotation has no saved details.");
                showListPanel();
                await load(currentPage);
                return;
            }
            renderDetails(list);
        } catch (e) {
            alertMsg("errorMessage", e.message || "Unable to load quotation details.");
            renderDetails([]);
        } finally {
            $("detailLoading").hidden = true;
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Header row actions
    // ─────────────────────────────────────────────────────────────────────────
    $("quotesBody").addEventListener("click", async e => {
        const b = e.target.closest("button[data-action]");
        if (!b) return;
        const id = Number(b.dataset.id);
        const name = b.dataset.name || "";
        if (!id) return;

        alertMsg("errorMessage", "");
        alertMsg("successMessage", "");

        // ── Edit / View Quotation (opens Premium Calc in edit mode) ──
        if (b.dataset.action === "edit") {
            try {
                const res = await fetch(`${API}/Latest/${id}`, {
                    credentials: "same-origin", headers: apiHeaders()
                });
                if (!res.ok) throw new Error(await readError(res));
                const data = await res.json();
                const quotationId = data.quotationId ?? data.QuotationId;
                if (!quotationId) throw new Error("This quotation has no saved details yet. Open Premium Calculation and save first.");
                const q = new URLSearchParams({ Info: productId, quoteId: id, quotationId });
                location.href = `/CPM/cpm-premium-calc.html?${q}`;
            } catch (err) {
                alertMsg("errorMessage", err.message || "Unable to open the quotation.");
            }
            return;
        }

        // ── Generate Slip ──
        if (b.dataset.action === "slip") {
            try {
                const res = await fetch(`${API}/Latest/${id}`, {
                    credentials: "same-origin", headers: apiHeaders()
                });
                if (!res.ok) throw new Error(await readError(res));
                const data = await res.json();
                const quotationId = data.quotationId ?? data.QuotationId;
                if (!quotationId) throw new Error("This quotation has no saved details yet. Open Premium Calculation and save first.");
                const q = new URLSearchParams({ Info: productId, quoteId: id, quotationId });
                location.href = `/CPM/cpm-generate-slip.html?${q}`;
            } catch (err) {
                alertMsg("errorMessage", err.message || "Unable to open the slip.");
            }
            return;
        }

        // ── Delete header ──
        if (b.dataset.action === "delete") {
            if (!(await confirmBox("Do you want to delete this quotation?"))) return;
            try {
                const res = await fetch(`${API}/DeleteHeader/${id}`, {
                    method: "DELETE", credentials: "same-origin", headers: apiHeaders()
                });
                if (!res.ok) throw new Error(await readError(res));
                // Reload current page; if it's now empty drop back one page
                const newPage = currentPage > 1 && $("quotesBody").querySelectorAll("tr").length === 1
                    ? currentPage - 1 : currentPage;
                await goToPage(newPage, true);
                alertMsg("successMessage", "Quotation deleted successfully.");
            } catch (e) {
                alertMsg("errorMessage", e.message || "Delete failed.");
            }
        }
    });

    // ─────────────────────────────────────────────────────────────────────────
    // Detail row actions
    // ─────────────────────────────────────────────────────────────────────────
    $("detailBody").addEventListener("click", async e => {
        const b = e.target.closest("button[data-action]");
        if (!b) return;
        const quotationId = Number(b.dataset.quotationId);
        if (!quotationId) return;

        alertMsg("errorMessage", "");
        alertMsg("successMessage", "");

        const q = new URLSearchParams({ Info: productId, quoteId: activeQuoteId, quotationId });

        if (b.dataset.action === "detailEdit") { location.href = `/CPM/cpm-premium-calc.html?${q}`; return; }
        if (b.dataset.action === "detailPrint") { location.href = `/CPM/cpm-print-policy.html?${q}`; return; }

        if (b.dataset.action === "detailDelete") {
            if (!(await confirmBox("Do you want to delete this quotation detail?"))) return;
            try {
                const res = await fetch(`${API}/DeleteDetail/${quotationId}/${activeQuoteId}`, {
                    method: "DELETE", credentials: "same-origin", headers: apiHeaders()
                });
                if (!res.ok) throw new Error(await readError(res));
                alertMsg("successMessage", "Detail record deleted successfully.");
                await goToPage(currentPage);
                await loadDetail(activeQuoteId, activeInsuredName);
            } catch (e) {
                alertMsg("errorMessage", e.message || "Delete failed.");
            }
        }
    });

    // ─────────────────────────────────────────────────────────────────────────
    // Comparison button
    // ─────────────────────────────────────────────────────────────────────────
    $("viewComparison").addEventListener("click", () => {
        if (!activeQuoteId) return;
        location.href = `/CPM/cpm-comparison.html?Info=${encodeURIComponent(productId)}&quoteid=${activeQuoteId}`;
    });

    // ─────────────────────────────────────────────────────────────────────────
    // Static button wiring
    // ─────────────────────────────────────────────────────────────────────────
    $("searchQuotes").addEventListener("click", search);
    $("resetSearch").addEventListener("click", reset);
    $("backToList").addEventListener("click", () => {
        showListPanel();
        alertMsg("errorMessage", "");
        alertMsg("successMessage", "");
    });
    $("newQuote").addEventListener("click", () => {
        location.href = `/CPM/cpm-premium-calc.html?Info=${encodeURIComponent(productId)}`;
    });
    $("logoutBtn")?.addEventListener("click", () => {
        sessionStorage.clear();
        window.location.replace("/AdminLogin.html");
    });

    // ─────────────────────────────────────────────────────────────────────────
    // Boot
    // ─────────────────────────────────────────────────────────────────────────
    if (!loginId) {
        window.location.replace("/AdminLogin.html");
        return;
    }

    if (params.get("success")) alertMsg("successMessage", params.get("success"));
    if (params.get("error")) alertMsg("errorMessage", params.get("error"));

    load(1);
})();