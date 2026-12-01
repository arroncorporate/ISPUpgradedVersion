(() => {
    "use strict";

    const $ = id => document.getElementById(id);
    const API = "/EngineeringAboveRiskQuotation";
    const params = new URLSearchParams(location.search);
    const productId = params.get("Info") || params.get("info") || "70";

    // Same session keys the CGL / IAR pages use (set by VerifyOTP.html).
    const loginId = sessionStorage.getItem("loginId") || sessionStorage.getItem("OTPUserID") || "";
    const loginType = sessionStorage.getItem("loginType") || sessionStorage.getItem("TempLoginType") || "";

    let allRows = [];

    const apiHeaders = (extra = {}) => {
        const h = { Accept: "application/json", ...extra };
        if (loginId) h["X-Login-Id"] = loginId;
        if (loginType) h["X-Login-Type"] = loginType;
        // const token = sessionStorage.getItem("authToken");
        // if (token) h["Authorization"] = `Bearer ${token}`;

        const token = sessionStorage.getItem("authToken") ||
            localStorage.getItem("authToken");

        if (token) {
            h["Authorization"] = `Bearer ${token}`;
        }

        return h;
    };

    const val = (row, ...keys) => {
        if (!row) return "";
        for (const k of keys) {
            const actual = Object.keys(row).find(x => x.toLowerCase() === k.toLowerCase());
            if (actual && row[actual] !== undefined && row[actual] !== null) return row[actual];
        }
        return "";
    };
    const escapeHtml = s => String(s ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
    const dateObj = v => (v ? new Date(v) : null);
    const dateText = v => { const d = dateObj(v); return d && !isNaN(d) ? d.toLocaleDateString("en-GB") : "-"; };
    const money = v => { const n = Number(v); return Number.isFinite(n) ? n.toLocaleString("en-IN") : "-"; };
    const isTrue = v => v === true || v === 1 || String(v).toLowerCase() === "true";
    function alertMessage(id, msg) { const el = $(id); el.textContent = msg || ""; el.hidden = !msg; }
    async function readError(r) {
        try { const j = await r.json(); return j.message || j.title || `Request failed (${r.status})`; }
        catch { return `Request failed (${r.status})`; }
    }
    function validDate(s) {
        const [d, m, y] = s.split("/").map(Number);
        const x = new Date(y, m - 1, d);
        return x.getFullYear() === y && x.getMonth() === m - 1 && x.getDate() === d;
    }

    const ICON = {
        edit: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M12 20h9"/><path d="M16.5 3.5a2.12 2.12 0 0 1 3 3L8 18l-4 1 1-4Z"/></svg>',
        slip: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M6 2h9l5 5v15H6z"/><path d="M14 2v6h6M9 13h8M9 17h8"/></svg>',
        clone: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="9" y="9" width="13" height="13" rx="2"/><path d="M5 15H4a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h9a2 2 0 0 1 2 2v1"/></svg>',
        del: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M3 6h18M8 6V4h8v2M19 6l-1 14H6L5 6M10 10v6M14 10v6"/></svg>'
    };

    // ---------- filters setup ----------
    const months = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];
    months.forEach((m, i) => $("month").add(new Option(m, String(i + 1))));
    const currentYear = new Date().getFullYear();
    for (let y = currentYear; y >= 2020; y--) $("year").add(new Option(String(y), String(y)));
    $("month").value = "0";
    $("year").value = String(currentYear);
    const footerYear = $("year-footer"); if (footerYear) footerYear.textContent = currentYear;

    const boxes = { Month: ["byMonth", "monthFilterBox"], Name: ["byName", "nameFilterBox"], Date: ["byDate", "dateFilterBox"] };
    function syncBoxes() {
        const combine = $("combineFilters").checked;
        Object.values(boxes).forEach(([cb, box]) => $(box).classList.toggle("selected", combine || $(cb).checked));
    }
    // Without "Combine", only one filter can be active (same as the legacy ASPX radios).
    function chooseMode(mode) {
        Object.entries(boxes).forEach(([m, [cb]]) => { $(cb).checked = m === mode; });
        syncBoxes();
    }
    Object.entries(boxes).forEach(([mode, [cb]]) => {
        $(cb).addEventListener("change", () => { if ($(cb).checked) chooseMode(mode); else syncBoxes(); });
    });
    $("combineFilters").addEventListener("change", syncBoxes);
    ["month", "year"].forEach(id => $(id).addEventListener("change", () => { if (!$("combineFilters").checked) chooseMode("Month"); }));
    $("insuredName").addEventListener("input", () => { if (!$("combineFilters").checked) chooseMode("Name"); });
    $("generateDate").addEventListener("input", e => {
        if (!$("combineFilters").checked) chooseMode("Date");
        let v = e.target.value.replace(/\D/g, "").slice(0, 8);
        if (v.length > 4) v = v.slice(0, 2) + "/" + v.slice(2, 4) + "/" + v.slice(4);
        else if (v.length > 2) v = v.slice(0, 2) + "/" + v.slice(2);
        e.target.value = v;
    });

    // ---------- grid ----------
    function render(rows) {
        $("quotesBody").innerHTML = rows.map((r, i) => {
            const quoteId = val(r, "PK_Above_QuoteID");
            const insured = val(r, "Ear_NameOfInsured");
            const generated = String(val(r, "Generate_Slip_Status") || "").toLowerCase() === "yes";
            const transferred = isTrue(val(r, "ps_isTransfer"));
            return `<tr>
        <td>${i + 1}</td>
        <td>${escapeHtml(val(r, "UniqueNumber", "uniqueNumber", "Ear_UniqueNumber", "QuoteNumber", "QuoteNo") || "-")}</td>
        <td>${dateText(val(r, "Ear_Cdate"))}</td>
        <td><div class="iar-name">${escapeHtml(insured)}</div></td>
        <td style="text-align:right">${money(val(r, "Ear_Final_Premium"))}</td>
        <td>${escapeHtml(val(r, "login_FirstName"))}</td>
        <td><span class="cgl-badge ${generated ? "cgl-status-ok" : "cgl-status-pending"}">${generated ? "Generated" : "Pending"}</span></td>
        <td><span class="cgl-badge ${transferred ? "cgl-status-ok" : "cgl-status-pending"}">${transferred ? "Transferred" : "Pending"}</span></td>
        <td><div class="cgl-actions">
          <button type="button" class="cgl-icon-btn edit" data-action="edit" data-id="${escapeHtml(quoteId)}" title="Edit quotation" aria-label="Edit quotation">${ICON.edit}</button>
          <button type="button" class="cgl-icon-btn slip" data-action="slip" data-id="${escapeHtml(quoteId)}" title="Generate Slip" aria-label="Generate slip">${ICON.slip}</button>
          <button type="button" class="cgl-icon-btn clone" data-action="clone" data-id="${escapeHtml(quoteId)}" title="Clone quotation" aria-label="Clone quotation">${ICON.clone}</button>
          <button type="button" class="cgl-icon-btn delete" data-action="delete" data-id="${escapeHtml(quoteId)}" title="Delete quotation" aria-label="Delete quotation">${ICON.del}</button>
        </div></td>
      </tr>`;
        }).join("");
        $("quotesTableWrap").hidden = rows.length === 0;
        $("emptyState").hidden = rows.length !== 0;
        $("countBadge").textContent = `${rows.length} ${rows.length === 1 ? "Quotation" : "Quotations"}`;
    }

    async function load() {
        alertMessage("errorMessage", "");
        $("quotesLoading").hidden = false;
        try {
            const res = await fetch(`${API}/ApiList`, { credentials: "same-origin", cache: "no-store", headers: apiHeaders() });
            if (!res.ok) throw new Error(await readError(res));
            const data = await res.json();
            allRows = Array.isArray(data) ? data : [];
            render(allRows);
        } catch (e) {
            alertMessage("errorMessage", e.message || "Unable to load quotations.");
            render([]);
        } finally {
            $("quotesLoading").hidden = true;
        }
    }

    // ---------- search (service-based, same rules as the legacy ASPX) ----------
    async function search() {
        alertMessage("errorMessage", "");
        alertMessage("successMessage", "");

        const combine = $("combineFilters").checked;
        const mode = Object.keys(boxes).find(m => $(boxes[m][0]).checked) || "";
        if (!combine && !mode) return alertMessage("errorMessage", "Please select a filter option to search.");

        const useMonth = combine || mode === "Month";
        const useName = combine || mode === "Name";
        const useDate = combine || mode === "Date";
        const name = $("insuredName").value.trim();
        const date = $("generateDate").value.trim();

        if (useMonth && Number($("month").value) === 0) return alertMessage("errorMessage", "Please select a month.");
        if (useName && !name) return alertMessage("errorMessage", "Please enter a name to search.");
        if (useDate && (!/^\d{2}\/\d{2}\/\d{4}$/.test(date) || !validDate(date)))
            return alertMessage("errorMessage", "Please enter a valid date (dd/mm/yyyy).");

        try {
            const res = await fetch(`${API}/ApiSearch`, {
                method: "POST",
                credentials: "same-origin",
                cache: "no-store",
                headers: apiHeaders({ "Content-Type": "application/json" }),
                body: JSON.stringify({
                    searchMode: mode,
                    combineFilters: combine,
                    month: Number($("month").value),
                    year: Number($("year").value),
                    name,
                    generateDate: date
                })
            });
            if (!res.ok) throw new Error(await readError(res));
            const data = await res.json();
            render(Array.isArray(data) ? data : []);
        } catch (e) {
            alertMessage("errorMessage", e.message || "Search failed.");
        }
    }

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
        load();
    }

    // ---------- row actions ----------
    $("quotesBody").addEventListener("click", async e => {
        const b = e.target.closest("button[data-action]");
        if (!b) return;
        const id = Number(b.dataset.id);
        if (!id) return;
        alertMessage("errorMessage", "");
        alertMessage("successMessage", "");

        try {
            if (b.dataset.action === "delete") {
                if (!confirm("Are you sure you want to delete this quotation?")) return;
                const res = await fetch(`${API}/Delete/${id}`, { method: "DELETE", credentials: "same-origin", headers: apiHeaders() });
                if (!res.ok) throw new Error(await readError(res));
                await load();
                alertMessage("successMessage", "Quotation deleted successfully.");
                return;
            }

            const res = await fetch(`${API}/Latest/${id}`, { credentials: "same-origin", cache: "no-store", headers: apiHeaders() });
            if (!res.ok) throw new Error(await readError(res));
            const data = await res.json();
            const quotationId = data.quotationId ?? data.QuotationId;
            if (!quotationId) throw new Error("This quotation has no saved details yet. Open Premium Calculation and save first.");

            const q = new URLSearchParams({ Info: productId, quoteId: id, quotationId, productId });
            if (b.dataset.action === "edit") location.href = `/Engineering/premium-calc.html?${q}`;
            // clone = same premium-calc page, but clone=1 makes it load the values as a NEW quotation
            if (b.dataset.action === "clone") { q.set("clone", "1"); location.href = `/Engineering/premium-calc.html?${q}`; }
            if (b.dataset.action === "slip") location.href = `/Engineering/generate-slip.html?${q}`;
        } catch (err) {
            alertMessage("errorMessage", err.message || "Action failed.");
        }
    });

    $("searchQuotes").addEventListener("click", search);
    $("resetSearch").addEventListener("click", reset);
    $("newQuote").addEventListener("click", () => (location.href = `/Engineering/premium-calc.html?Info=${encodeURIComponent(productId)}`));
    $("logoutBtn")?.addEventListener("click", () => { sessionStorage.clear(); window.location.replace("/AdminLogin.html"); });

    // ---------- boot ----------
    if (!loginId) {
        window.location.replace("/AdminLogin.html");
        return;
    }
    if (params.get("success")) alertMessage("successMessage", params.get("success"));
    if (params.get("error")) alertMessage("errorMessage", params.get("error"));
    load();
})();