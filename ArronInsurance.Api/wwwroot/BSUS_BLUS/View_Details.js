(() => {
  "use strict";
  const $ = id => document.getElementById(id);
  const API = "/api/bsus-blus";
  const PAGE_SIZE = 10;
  const params = new URLSearchParams(location.search);
  const productId = params.get("productId") || params.get("Info") || params.get("info") || "0";
  const policyType = Number(productId) === 64 ? "BLUS" : "BSUS";
  const policyName = policyType === "BLUS"
    ? "BHARAT LAGHU UDYAM SURAKSHA POLICY (BLUS)"
    : "BHARAT SOOKSHMA UDYAM SURAKSHA POLICY (BSUS)";
  document.title = `View ${policyType} Quotations`;
  document.querySelector(".cgl-title").textContent = `View ${policyName} Quotations`;
  document.querySelector(".cgl-subtitle").textContent = `Search, review and manage saved ${policyType} quotations`;
  $("btnNew").textContent = `+ New ${policyType} Quotation`;
  $("quotationListTitle").textContent = `${policyType} Quotations`;
  $("emptyQuotes").textContent = `No ${policyType} quotations found.`;
  $("quotesLoading").textContent = `Loading ${policyType} quotations...`;
  const loginId = sessionStorage.getItem("loginId") || sessionStorage.getItem("OTPUserID") || "";
  const loginType = sessionStorage.getItem("loginType") || sessionStorage.getItem("TempLoginType") || "";

  let allRows = [];          // rows currently listed (list or search result)
  let page = 1;
  let lastSearch = null;     // body of the last Search, so delete refreshes the same result set
  let activeQuoteId = 0;

  /* ---------------------------------------------------------------- auth (same token lookup as the IAR pages) */
  function readStoredToken() {
    let token = localStorage.getItem("Arron-Token") || sessionStorage.getItem("Arron-Token") ||
                sessionStorage.getItem("authToken") || localStorage.getItem("authToken");
    if (!token) {
      for (const storage of [localStorage, sessionStorage]) {
        try {
          const u = JSON.parse(storage.getItem("LOGINUSERDATA") || "{}");
          token = u.token || u.Token || u.accessToken || u.AccessToken;
          if (token) break;
        } catch (_) { }
      }
    }
    return String(token || "").replace(/^Bearer\s+/i, "").trim();
  }
  async function apiFetch(url, options = {}) {
    const headers = new Headers(options.headers || {});
    headers.set("Accept", "application/json");
    const token = readStoredToken();
    if (token) headers.set("Authorization", `Bearer ${token}`);
    if (loginId) headers.set("X-Login-Id", loginId);
    if (loginType) headers.set("X-Login-Type", loginType);
    const res = await fetch(url, { credentials: "same-origin", ...options, headers });
    if (res.status === 401) {
      location.replace("/AdminLogin.html?reason=session-expired");
      throw new Error("Login session expired. Please login again.");
    }
    return res;
  }
  async function errorText(r) {
    try { const j = await r.json(); return j.message || j.detail || j.title || `Request failed (${r.status})`; }
    catch { return `Request failed (${r.status} ${r.statusText || ""})`.trim(); }
  }

  /* ---------------------------------------------------------------- helpers */
  const keys = o => Object.keys(o || {});
  const val = (o, ...names) => { for (const n of names) { const k = keys(o).find(x => x.toLowerCase() === n.toLowerCase()); if (k && o[k] != null) return o[k]; } return ""; };
  const esc = s => String(s ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
  const date = v => { if (!v) return "-"; const d = new Date(v); return Number.isNaN(d.getTime()) ? "-" : d.toLocaleDateString("en-GB"); };
  const time = v => { if (!v) return "-"; const d = new Date(v); return Number.isNaN(d.getTime()) ? "-" : d.toLocaleTimeString("en-GB", { hour: "2-digit", minute: "2-digit", hour12: false }); };
  const money = v => { const n = Number(v); return Number.isFinite(n) ? n.toLocaleString("en-IN", { maximumFractionDigits: 0 }) : "-"; };
  const truth = v => v === true || v === 1 || String(v).toLowerCase() === "true";
  function message(text, ok) {
    const el = $("message");
    el.textContent = text || "";
    el.hidden = !text;
    el.classList.toggle("cgl-alert-error", !ok);
    el.classList.toggle("cgl-alert-success", !!ok);
  }
  const ICON = {
    detail: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M4 4h16v16H4zM8 8h8M8 12h8M8 16h5"/></svg>',
    edit: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M12 20h9M16.5 3.5a2.12 2.12 0 0 1 3 3L8 18l-4 1 1-4Z"/></svg>',
    slip: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M14 3H6a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V9z"/><path d="M14 3v6h6M8 13h8M8 17h6"/></svg>',
    del: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M3 6h18M8 6V4h8v2M19 6l-1 14H6L5 6M10 10v6M14 10v6"/></svg>'
  };

  /* ---------------------------------------------------------------- BLUS / BSUS page links */
  const PREMIUM_PAGE = "/BSUS_BLUS/PremiumCalc.html";
  const PRINT_PAGE = "/BSUS_BLUS/GenerateSlip.html";
  const pageQuery = (quoteId, quotationId) => `Info=${encodeURIComponent(productId)}&quotationId=${encodeURIComponent(quotationId)}&quoteid=${encodeURIComponent(quoteId)}&quoteId=${encodeURIComponent(quoteId)}&policyType=${policyType}`;
  const editUrl = (quoteId, quotationId) => `${PREMIUM_PAGE}?${pageQuery(quoteId, quotationId)}`;
  const slipUrl = (quoteId, quotationId) => `${PRINT_PAGE}?${pageQuery(quoteId, quotationId)}`;
  const QUOTE_KEYS = ["fire_QuoteId", "util_QuoteId", "QuoteId", "QuoteID", "FK_QuoteId", "PK_QuoteId", "Quote_Id"];

  /* ---------------------------------------------------------------- filters */
  const months = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];
  months.forEach((m, i) => $("Month").add(new Option(m, String(i + 1))));
  const currentYear = new Date().getFullYear();
  for (let y = currentYear; y >= 2000; y--) $("Year").add(new Option(String(y), String(y)));
  $("Year").value = String(currentYear);
  $("year").textContent = currentYear;
  const modes = { Month: ["ByMonth", "monthFilterBox"], Name: ["ByName", "nameFilterBox"], Date: ["ByDate", "dateFilterBox"] };
  function syncFilters() { const combine = $("CombineFilters").checked; Object.values(modes).forEach(([cb, box]) => $(box).classList.toggle("selected", combine || $(cb).checked)); }
  Object.entries(modes).forEach(([mode, [cb]]) => $(cb).addEventListener("change", () => {
    if (!$("CombineFilters").checked && $(cb).checked) Object.entries(modes).forEach(([m, [id]]) => { if (m !== mode) $(id).checked = false; });
    syncFilters();
  }));
  $("CombineFilters").addEventListener("change", syncFilters);

  async function loadLocations() {
    try {
      const r = await apiFetch(`${API}/locations`);
      if (!r.ok) throw new Error(await errorText(r));
      for (const x of await r.json()) { const v = val(x, "value"), t = val(x, "text"); if (v !== "") $("LocationId").add(new Option(t, v)); }
    } catch (e) { message(e.message); }
  }

  /* ---------------------------------------------------------------- list + pagination */
  function renderPager(totalPages) {
    const box = $("pageTabs");
    if (totalPages <= 1) { box.replaceChildren(); return; }
    const btn = (label, target, extra = {}) => {
      const b = document.createElement("button");
      b.type = "button"; b.className = "iar-page-btn" + (extra.active ? " active" : "");
      b.textContent = label; b.disabled = !!extra.disabled; b.dataset.page = target;
      return b;
    };
    const items = [btn("Previous", page - 1, { disabled: page === 1 })];
    for (let p = 1; p <= totalPages; p++) items.push(btn(String(p), p, { active: p === page }));
    items.push(btn("Next", page + 1, { disabled: page === totalPages }));
    box.replaceChildren(...items);
  }
  function render() {
    const total = allRows.length;
    const totalPages = Math.max(1, Math.ceil(total / PAGE_SIZE));
    page = Math.min(Math.max(1, page), totalPages);
    const start = (page - 1) * PAGE_SIZE;
    $("quotationBody").innerHTML = allRows.slice(start, start + PAGE_SIZE).map((r, i) => {
      const id = Number(val(r, ...QUOTE_KEYS)) || 0;
      const gen = val(r, "GenerateStatus") || "Pending", place = val(r, "PlacementStatus") || "Pending";
      const off = id ? "" : " disabled";
      return `<tr><td>${start + i + 1}</td><td>${esc(val(r, "UniqueNumber") || "-")}</td><td>${esc(date(val(r, "fire_Cdate")))}</td><td>${esc(val(r, "Fire_InsuredName"))}</td><td>${esc(val(r, "Fire_Occupancy"))}</td><td><strong>${esc(money(val(r, "fire_PayablePremium")))}</strong></td><td>${esc(val(r, "login_FirstName"))}</td><td><span class="cgl-badge ${gen === "Pending" ? "cgl-status-pending" : "cgl-status-ok"}">${esc(gen)}</span></td><td><span class="cgl-badge ${place === "Pending" ? "cgl-status-pending" : "cgl-status-ok"}">${esc(place)}</span></td><td><div class="cgl-actions"><button class="cgl-icon-btn" data-action="details" data-id="${id}" title="View details (disabled)" disabled>${ICON.detail}</button><button class="cgl-icon-btn edit" data-action="edit" data-id="${id}" title="Edit quotation"${off}>${ICON.edit}</button><button class="cgl-icon-btn" data-action="slip" data-id="${id}" title="Generate slip"${off}>${ICON.slip}</button><button class="cgl-icon-btn delete" data-action="delete" data-id="${id}" title="Delete quotation"${off}>${ICON.del}</button></div></td></tr>`;
    }).join("");
    $("quotesTableWrap").hidden = total === 0;
    $("emptyQuotes").hidden = total !== 0;
    $("quotationCount").textContent = `${total} ${total === 1 ? "Quotation" : "Quotations"}`;
    renderPager(totalPages);
    if (total && !allRows.some(r => Number(val(r, ...QUOTE_KEYS)))) {
      console.warn("Quote id column not found in list rows. Columns returned:", keys(allRows[0]));
      message("The list data has no Quote Id column, so Edit / Slip / Delete are disabled. Columns returned: " + keys(allRows[0]).join(", "));
    }
  }
  function setRows(rows) { allRows = Array.isArray(rows) ? rows : []; page = 1; render(); }
  $("pageTabs").addEventListener("click", e => {
    const b = e.target.closest("button[data-page]"); if (!b || b.disabled) return;
    page = Number(b.dataset.page); render();
  });

  async function load() {
    message(""); lastSearch = null; $("quotesLoading").hidden = false;
    try {
      const loc = encodeURIComponent($("LocationId").value || "0");
      const r = await apiFetch(`${API}/list?policyType=${policyType}&locationId=${loc}`, { cache: "no-store" });
      if (!r.ok) throw new Error(await errorText(r));
      setRows(await r.json());
    } catch (e) { message(e.message || "Unable to load quotations."); setRows([]); }
    finally { $("quotesLoading").hidden = true; }
  }
  function validDate(s) { const [d, m, y] = s.split("/").map(Number); const x = new Date(y, m - 1, d); return x.getFullYear() === y && x.getMonth() === m - 1 && x.getDate() === d; }
  async function runSearch(body) {
    $("quotesLoading").hidden = false;
    try {
      // sp_get_Filtered_Fire_BSUS (same as View_SME_Details.aspx.cs -> GetFilteredData)
      const r = await apiFetch(`${API}/search`, { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ ...body, policyType }) });
      if (!r.ok) throw new Error(await errorText(r));
      lastSearch = body; setRows(await r.json());
    } catch (e) { message(e.message); }
    finally { $("quotesLoading").hidden = true; }
  }
  function search() {
    message("");
    const combine = $("CombineFilters").checked;
    const mode = Object.keys(modes).find(m => $(modes[m][0]).checked) || "";
    if (!combine && !mode) return message("Please select a filter option to search.");
    const name = $("Name").value.trim(), dt = $("GenerateDate").value.trim();
    if ((combine || mode === "Month") && Number($("Month").value) === 0) return message("Please select a month.");
    if ((combine || mode === "Name") && !name) return message("Please enter an insured name.");
    if ((combine || mode === "Date") && (!/^\d{2}\/\d{2}\/\d{4}$/.test(dt) || !validDate(dt))) return message("Please enter a valid date (dd/mm/yyyy).");
    return runSearch({ searchMode: mode, combineFilters: combine, month: Number($("Month").value), year: Number($("Year").value), name, generateDate: dt, locationId: Number($("LocationId").value || 0) });
  }
  function reset() {
    Object.values(modes).forEach(([cb]) => $(cb).checked = false);
    $("CombineFilters").checked = false; syncFilters();
    $("Month").value = "0"; $("Year").value = String(currentYear); $("Name").value = ""; $("GenerateDate").value = "";
    $("LocationId").value = "0";
    message(""); load();
  }
  const refresh = () => lastSearch ? runSearch(lastSearch) : load();

  /* ---------------------------------------------------------------- latest quotation of a quote (for Edit / Slip) */
  async function latestQuotationId(quoteId) {
    const r = await apiFetch(`${API}/latest/${quoteId}?policyType=${policyType}`);
    if (!r.ok) throw new Error(await errorText(r));
    const d = await r.json();
    const id = Number(val(d, "quotationId", "util_QuotationId", "util_QuotationID", "id"));
    if (!id) throw new Error("No saved quotation was found for this quote.");
    return id;
  }

  /* ---------------------------------------------------------------- delete (confirm -> DELETE, falls back to POST when DELETE is blocked) */
  async function confirmDelete(text) {
    if (window.Swal && typeof window.Swal.fire === "function") {
      const res = await window.Swal.fire({ icon: "warning", title: "Are you sure?", text, showCancelButton: true, confirmButtonText: "Yes, delete", confirmButtonColor: "#d33" });
      return !!res.isConfirmed;
    }
    return confirm(text);
  }
  async function deleteCall(url) {
    let r = await apiFetch(url, { method: "DELETE" });
    if (r.status === 404 || r.status === 405) r = await apiFetch(url, { method: "POST" });   // IIS / route may only allow POST
    if (!r.ok) throw new Error(await errorText(r));
  }

  /* ---------------------------------------------------------------- quotation details (one quote -> many quotations) */
  async function showDetails(quoteId) {
    activeQuoteId = quoteId;
    const r = await apiFetch(`${API}/details/${quoteId}?policyType=${policyType}`);
    if (!r.ok) throw new Error(await errorText(r));
    const rows = await r.json();
    $("detailHeading").textContent = `QUOTATION DETAILS — ${(rows[0] && val(rows[0], "bsus_InsuredName")) || policyType}`;
    $("detailsBody").innerHTML = rows.map((x, i) => {
      const id = Number(val(x, "bsus_QuotationId", "bsus_QuotationID"));
      return `<tr><td>${i + 1}</td><td>${esc(date(val(x, "bsus_Cdate")))}</td><td>${esc(time(val(x, "bsus_Cdate")))}</td><td>${esc(val(x, "Ins_companyName"))}</td><td>${esc(money(val(x, "bsus_PayablePremium")))}</td><td><div class="cgl-actions"><button class="cgl-icon-btn edit" data-detail-action="edit" data-id="${id}" title="Edit">${ICON.edit}</button><button class="cgl-icon-btn" data-detail-action="slip" data-id="${id}" title="Generate slip">${ICON.slip}</button><button class="cgl-icon-btn delete" data-detail-action="delete" data-id="${id}" title="Delete detail">${ICON.del}</button></div></td></tr>`;
    }).join("");
    $("detailCard").hidden = false; $("listCard").hidden = true;
  }

  $("quotationBody").addEventListener("click", async e => {
    const b = e.target.closest("button[data-action]"); if (!b || b.disabled) return;
    const id = Number(b.dataset.id); if (!id) return;
    message("");
    try {
      switch (b.dataset.action) {
        case "details": await showDetails(id); break;
        case "edit": location.href = editUrl(id, await latestQuotationId(id)); break;
        case "slip": location.href = slipUrl(id, await latestQuotationId(id)); break;
        case "delete":
          if (!(await confirmDelete("This quotation will be deleted permanently."))) return;
          await deleteCall(`${API}/quote/${id}?policyType=${policyType}`);
          await refresh();
          message("Quotation deleted successfully.", true);
          break;
      }
    } catch (err) { message(err.message || "Action failed."); }
  });
  $("detailsBody").addEventListener("click", async e => {
    const b = e.target.closest("button[data-detail-action]"); if (!b) return;
    const id = Number(b.dataset.id); if (!id) return;
    message("");
    try {
      switch (b.dataset.detailAction) {
        case "edit": location.href = editUrl(activeQuoteId, id); break;
        case "slip": location.href = slipUrl(activeQuoteId, id); break;
        case "delete":
          if (!(await confirmDelete("This quotation detail will be deleted permanently."))) return;
          await deleteCall(`${API}/detail/${id}?quoteId=${activeQuoteId}&policyType=${policyType}`);
          // old page: when the last quotation is deleted the quote header goes too -> back to the list
          try { await showDetails(activeQuoteId); } catch { $("detailCard").hidden = true; $("listCard").hidden = false; }
          if (!$("detailsBody").children.length) { $("detailCard").hidden = true; $("listCard").hidden = false; await refresh(); }
          message("Quotation detail deleted successfully.", true);
          break;
      }
    } catch (err) { message(err.message || "Action failed."); }
  });

  $("btnSearch").addEventListener("click", search);
  $("btnAll").addEventListener("click", reset);
  $("LocationId").addEventListener("change", load);
  $("btnNew").addEventListener("click", () => location.href = `${PREMIUM_PAGE}?Info=${encodeURIComponent(productId)}&policyType=${policyType}`);
  $("backToList").addEventListener("click", () => { $("detailCard").hidden = true; $("listCard").hidden = false; refresh(); });
  $("compareQuotes").addEventListener("click", () => location.href = `/BSUS_BLUS/Compare.html?Info=${encodeURIComponent(productId)}&quoteId=${encodeURIComponent(activeQuoteId)}&policyType=${policyType}`);
  $("logoutBtn")?.addEventListener("click", () => { sessionStorage.clear(); location.replace("/AdminLogin.html"); });

  if (!loginId && !readStoredToken()) { location.replace("/AdminLogin.html"); return; }
  syncFilters();
  loadLocations().then(load);
  if (params.get("success")) message(params.get("success"), true);
  if (params.get("error")) message(params.get("error"));
})();
