// @ts-nocheck
// ===== PEEI safety net v3 (independent of the main script below): default dates, Expiry = Inception + 1 year,
// clear Company/Address after Save Location, and show any script error on the page =====
(function () {
    function $(i) { return document.getElementById(i); }
    function pad(n) { return String(n).padStart(2, "0"); }
    function iso(d) { return d.getFullYear() + "-" + pad(d.getMonth() + 1) + "-" + pad(d.getDate()); }
    function plusYear(s) {
        var p = s.split("-").map(Number), dim = new Date(p[0] + 1, p[1], 0).getDate();
        return iso(new Date(p[0] + 1, p[1] - 1, Math.min(p[2], dim)));
    }
    // page load: Inception and Expiry stay BLANK (new quotation); Expiry is set only after the user picks an Inception Date
    function blankDates() {
        if (/quotationid=\d+/i.test(location.search)) return;          // edit mode keeps the saved dates
        var a = $("inceptionDate"), b = $("expiryDate"); if (a) a.value = ""; if (b) b.value = "";
    }
    blankDates(); window.addEventListener("pageshow", blankDates);
    ["change", "input"].forEach(function (ev) {
        document.addEventListener(ev, function (e) {
            if (e.target && e.target.id === "inceptionDate") {
                var s = e.target.value, b = $("expiryDate");
                if (s && Number(s.slice(0, 4)) >= 1900 && b) b.value = plusYear(s);
            }
        });
    });
    function clearLoc() {
        var c = $("locCompany"), a = $("locAddress");
        if (c) { var i = Array.prototype.findIndex.call(c.options, function (o) { return o.value === ""; }); if (i >= 0) c.selectedIndex = i; }
        if (a) { a.value = ""; a.defaultValue = ""; }
    }
    document.addEventListener("click", function (e) {
        if (!(e.target.closest && e.target.closest("#btnSaveLoc"))) return;
        [0, 60, 300].forEach(function (ms) {
            setTimeout(function () { var m = $("message"); if (m && /Location added/i.test(m.textContent)) clearLoc(); }, ms);
        });
    });
    window.addEventListener("error", function (e) {
        var m = $("message"); if (!m) return;
        m.textContent = "Script error: " + (e.message || "unknown") + (e.lineno ? " (line " + e.lineno + ")" : "");
        m.className = "message error";
    });
    console.log("PEEI safety net v3 loaded");
})();

(function () {
    // =====================================================
    // PEEI Risk Calc - all client-side logic
    // Locations and claims are kept in this page (like ViewState in the old .aspx)
    // and are saved TOGETHER with the quotation in one call: POST /quotation/save
    // =====================================================
    const apiBase = "/api/peei";
    const MAX_LOCATIONS = 25;
    // Expiry Date = exactly 1 year after the Inception Date (06-Oct-2026 -> 06-Oct-2027).
    // Set to true if Expiry must be one day less (policy year, both days inclusive: 06-Oct-2026 -> 05-Oct-2027).
    const EXPIRY_MINUS_ONE_DAY = false;
    const byId = id => document.getElementById(id);
    const masterApi = "/api/master";   // Listed Entity list (same API the Entity Migration page uses)
    const commonApi = "/api/common";   // CommonLookupController (companies by entity)

    let locations = [];
    let claims = [];
    let cloneSourceId = 0;                                 // CLONE MODE: id of the quotation being copied (0 = normal new/edit mode)
    let tempId = 0;                                        // negative ids for rows not saved in the DB yet
    const nextTempId = () => --tempId;
    let rates = { eq: 0, stfi: 0, terror: 0, gst: 18 };   // per-mille rates; overwritten from API

    async function initPage() {
        safe(() => { if (!urlParam("QuotationID")) { byId("inceptionDate").value = ""; byId("expiryDate").value = ""; } });   // Inception / Expiry blank on load
        safe(() => byId("year").textContent = new Date().getFullYear());
        safe(bindEvents);
        safe(buildLocationNo);
        safe(setDefaults);
        safe(renderClaimYears);
        safe(addAnnexureRow);
        await Promise.all([loadListedEntities(),
        loadSelect("insuranceCompany", "/insurance-companies", "name"),
        loadSelect("state", "/states", "name"),
        loadSelect("country", "/countries", "name"),
        loadRates(), loadFireBaseRate(), loadAddons(), loadClauses()]);
        await loadQuotation();                  // edit mode: fill the form from the saved quotation (?QuotationID=...)
        if (byId("inceptionDate").value) await refreshDateRates();   // edit mode: load rates for the saved Inception Date
        await Promise.all([loadLocations(), loadClaims()]);
        calculate();
    }
    // ---------- EDIT MODE: View page -> pencil icon opens ?Info=49&QuotationID=..&QuoteID=.. ----------
    function urlParam(name) {
        for (const [k, v] of new URLSearchParams(window.location.search)) if (k.toLowerCase() === name.toLowerCase()) return v;
        return "";
    }
    // CLONE MODE (?clone=1): the existing quotation is loaded into the form but kept as a NEW record
    // (quotationId = 0, temp location / claim ids), so "Save Quotation" inserts a new quotation.
    function isCloneMode() {
        const c = String(urlParam("clone") || "").toLowerCase();
        return c === "1" || c === "true";
    }
    // after a cloned quotation is saved, point the address bar to the NEW quotation (a refresh must not clone again)
    function setUrlToSavedQuotation(id, quoteId) {
        const u = new URL(window.location.href);
        [...u.searchParams.keys()].forEach(k => { if (["clone", "quotationid", "quoteid"].includes(k.toLowerCase())) u.searchParams.delete(k); });
        u.searchParams.set("QuotationID", id);
        if (quoteId) u.searchParams.set("QuoteID", quoteId);
        window.history.replaceState(null, "", u);
    }
    async function loadQuotation() {
        const qid = parseInt(urlParam("QuotationID"), 10) || 0;
        if (!qid) return;                                   // new quotation: nothing to load
        try {
            const q = await getJson(`/quotation?quotationId=${qid}`, true);
            if (isCloneMode()) {                            // CLONE = INSERT mode
                cloneSourceId = qid;
                byId("quotationId").value = 0;
                byId("btnSave").textContent = "Save Quotation";
            } else {
                byId("quotationId").value = q.id;
                byId("btnSave").textContent = "Update Quotation";
            }

            // 1. client information
            byId("listedEntity").value = String(q.listedEntityId || "");
            await loadCompanyCodes();                         // fills client / group name and the company list of the entity
            const codes = new Set((q.companyCodes || []).map(String));
            [...byId("companyCode").options].forEach(o => o.selected = codes.has(o.value));
            buildMulti(); syncCompanyDropdowns();
            if (q.clientName) { byId("clientName").value = q.clientName; byId("groupName").value = q.clientName; }
            byId("clientAddress").value = q.clientAddress || "";
            byId("clientEmail").value = q.email || "";
            byId("clientMobile").value = q.mobile || "";

            // 2. previous policy
            if (q.policyType) byId("policyType").value = q.policyType;
            byId("insuranceCompany").value = q.insuranceCompanyId || "";
            if (q.inceptionDate) byId("inceptionDate").value = toDateInput(q.inceptionDate);   // "2026-10-06T00:00:00" / "06/10/2026" -> 2026-10-06
            if (q.expiryDate) byId("expiryDate").value = toDateInput(q.expiryDate);
            if (byId("inceptionDate").value && !q.expiryDate) byId("expiryDate").value = addYearMinusDay(byId("inceptionDate").value);   // no saved Expiry -> Inception + 1 year

            // 3. proposal details
            byId("subjectMatter").value = q.subjectMatter || "";
            byId("coverage").value = q.coverage || "";
            byId("discFire").value = q.discFire ?? 0;
            byId("discEq").value = q.discEq ?? 0;
            byId("discStfi").value = q.discStfi ?? 0;
            byId("discTerror").value = q.discTerror ?? 0;
            byId("chkEq").checked = !!q.eq; byId("chkStfi").checked = !!q.stfi; byId("chkTerror").checked = !!q.terror;

            // add-ons (ticked + their text) and standard clauses
            const addons = new Map((q.addons || []).map(a => [Number(a.id), a]));
            byId("addonRows").querySelectorAll("tr[data-id]").forEach(tr => {
                const a = addons.get(Number(tr.dataset.id));
                tr.querySelector(".ad-chk").checked = !!a;
                tr.querySelector(".ad-amt").value = a ? (a.text || "") : "";
            });
            const clauseIds = new Set((q.clauseIds || []).map(Number));
            byId("clauseRows").querySelectorAll("tr[data-id]").forEach(tr => tr.querySelector(".cl-chk").checked = clauseIds.has(Number(tr.dataset.id)));

            // 4. deductibles, special conditions, note
            if (q.deductibleTheft) byId("deductibleTheft").value = q.deductibleTheft;
            if (q.deductibleOther) byId("deductibleOther").value = q.deductibleOther;
            byId("specialConditionsList").innerHTML = "";
            (q.specialConditions && q.specialConditions.length ? q.specialConditions : [""]).forEach(t => addSpecialRow(t));
            byId("specialNote").value = q.specialNote || "";
            if (isCloneMode()) {
                showMessage("Clone mode: values are copied from the existing quotation. Click Save Quotation to create a NEW quotation; the original will not be changed.", true);
                clearTimeout(window._msgTimer);             // keep the green line visible until the next action
            }
        } catch (e) { showMessage("Quotation could not be loaded: " + e.message, false); }
    }

    // run safely whatever the order of loading: a failing step no longer stops the rest
    function safe(fn) { try { return fn(); } catch (e) { console.error(e); } }

    function bindEvents() {
        byId("btnSave").addEventListener("click", saveQuotation);
        byId("btnReset").addEventListener("click", resetAll);
        byId("btnSaveLoc").addEventListener("click", saveLocation);
        byId("btnCancelLoc").addEventListener("click", () => clearLocation());
        byId("btnAddRow").addEventListener("click", () => addAnnexureRow());
        byId("btnSaveClaim").addEventListener("click", saveClaim);
        byId("btnCancelClaim").addEventListener("click", clearClaim);
        byId("companyMsBox").addEventListener("click", e => { e.stopPropagation(); if (e.target.classList.contains("ms-x")) return; byId("companyMsList").classList.toggle("hidden"); });
        document.addEventListener("click", e => { if (!e.target.closest(".ms")) byId("companyMsList").classList.add("hidden"); });
        byId("toggleLoc").addEventListener("click", () => byId("locPanel").classList.toggle("hidden"));
        byId("toggleClaim").addEventListener("click", () => byId("claimPanel").classList.toggle("hidden"));
        document.querySelectorAll(".acc-head").forEach(h => h.addEventListener("click", () => {
            const b = h.nextElementSibling; b.classList.toggle("hidden");
            h.querySelector(".plus").textContent = b.classList.contains("hidden") ? "+" : "\u2212";
        }));
        byId("btnAddSpecial").addEventListener("click", () => addSpecialRow("", true));
        byId("occupancy").addEventListener("change", loadFireBaseRate);
        byId("btnPrevLoc").addEventListener("click", () => stepLocation(-1));
        byId("btnNextLoc").addEventListener("click", () => stepLocation(1));
        byId("btnGenerateSlip").addEventListener("click", () => quotationAction("slip"));
        byId("btnPlacement").addEventListener("click", () => quotationAction("placement-slip"));
        byId("btnCompare").addEventListener("click", () => quotationAction("compare"));
        byId("btnMessageOk").addEventListener("click", () => byId("messageModal").classList.add("hidden"));

        byId("inceptionDate").addEventListener("change", onInceptionChange); byId("inceptionDate").addEventListener("input", onInceptionChange);
        byId("expiryDate").addEventListener("change", onExpiryChange);
        ["discFire", "discEq", "discStfi", "discTerror", "chkEq", "chkStfi", "chkTerror"]
            .forEach(id => byId(id).addEventListener("input", calculate));
        byId("listedEntity").addEventListener("change", loadCompanyCodes);
        byId("companyCode").addEventListener("change", syncCompanyDropdowns);
        byId("state").addEventListener("change", loadDistricts);
        byId("district").addEventListener("change", loadEqZone);
        byId("clientMobile").addEventListener("keypress", e => { if (!/\d/.test(e.key)) e.preventDefault(); });
    }

    // ---------- Dropdowns ----------
    async function loadSelect(id, path, textKey, valueKey = "id") {
        try {
            const data = await getJson(path);
            const dd = byId(id), first = dd.options[0] && dd.options[0].value === "" ? dd.options[0].outerHTML : "";
            dd.innerHTML = first + data.map(x =>
                `<option value="${escapeHtml(x[valueKey] ?? x.ID ?? x.Id)}">${escapeHtml(x[textKey] ?? "")}</option>`).join("");
        } catch (e) { showMessage(e.message, false); }
    }
    // Entity dropdown: GET /api/master/entity/listed-entities
    async function loadListedEntities() {
        const dd = byId("listedEntity");
        try {
            const res = await fetch(`${masterApi}/entity/listed-entities`, { headers: currentHeaders() });
            if (!res.ok) throw new Error(`Unable to load listed entities - HTTP ${res.status}.`);
            const data = toList(await res.json());
            dd.innerHTML = `<option value="">-- Select Listed Entity --</option>` + data.map(x =>
                `<option value="${escapeHtml(x.id ?? x.ID ?? x.Id)}">${escapeHtml(x.listedEntity ?? x.ListedEntity ?? "")}</option>`).join("");
        } catch (e) { showMessage(e.message, false); }
    }

    // Reads a field by name, ignoring upper/lower case (CoCode = coCode = cocode)
    const pick = (obj, ...names) => {
        const keys = Object.keys(obj || {});
        for (const n of names) {
            const k = keys.find(k => k.toLowerCase() === n.toLowerCase());
            if (k !== undefined && obj[k] !== null && obj[k] !== "") return obj[k];
        }
        return undefined;
    };

    // Company multi-select: GET /api/common/entities/{listedEntityId}/companies  (runs when Entity is changed)
    async function loadCompanyCodes() {
        hideMessage();
        const id = byId("listedEntity").value;
        const t = byId("listedEntity").selectedOptions[0];
        byId("clientName").value = id && t ? t.textContent : ""; byId("groupName").value = byId("clientName").value;
        byId("companyCode").innerHTML = "";
        if (id) {
            try {
                const res = await fetch(`${commonApi}/entities/${id}/companies`, { headers: currentHeaders() });
                if (!res.ok) throw new Error(`Unable to load companies - HTTP ${res.status}.`);
                const data = toList(await res.json());             // shows the real field names in F12 > Console
                byId("companyCode").innerHTML = data.map(x => {
                    // code  = CoCode / CompanyCode / Code / Id ;  name = CompanyName / CoName / Name
                    let code = pick(x, "coCode", "companyCode", "code", "companyId", "id");
                    let name = pick(x, "companyName", "coName", "name", "company", "text", "label");
                    // fall back to any field whose name contains "name" / "code"
                    const keys = Object.keys(x || {});
                    if (name === undefined) { const k = keys.find(k => /name/i.test(k)); if (k) name = x[k]; }
                    if (code === undefined) { const k = keys.find(k => /code|id$/i.test(k)); if (k) code = x[k]; }
                    if (typeof x !== "object") { code = x; name = x; }       // plain list of strings
                    if (name === undefined) name = code;
                    if (code === undefined) code = name;
                    return `<option value="${escapeHtml(code)}">${escapeHtml(name)}${String(code) !== String(name) ? " (" + escapeHtml(code) + ")" : ""}</option>`;
                }).join("");
                if (!data.length) showMessage("No companies found for the selected entity.", false);
            } catch (e) { showMessage(e.message, false); }
        }
        buildMulti(); syncCompanyDropdowns();
    }
    const toList = r => Array.isArray(r) ? r : Array.isArray(r?.data) ? r.data : [];
    function buildMulti() {
        const sel = byId("companyCode"), list = byId("companyMsList"), box = byId("companyMsBox");
        list.innerHTML = [...sel.options].map((o, i) => `<label class="ms-item"><input type="checkbox" data-i="${i}"${o.selected ? " checked" : ""}> ${escapeHtml(o.textContent)}</label>`).join("")
            || `<div class="empty">Select an entity first</div>`;
        const upd = () => {
            const chosen = [...sel.options].filter(o => o.selected);
            box.classList.toggle("has-companies", chosen.length > 0);
            box.innerHTML = chosen.length
                ? chosen.map(o => `<span class="ms-chip" title="${escapeHtml(o.textContent)}"><b class="ms-x" data-i="${o.index}">&times;</b><span class="ms-chip-text">${escapeHtml(o.textContent)}</span></span>`).join("")
                : `<span class="ms-ph">Select or type a Company Code / Name</span>`;
        };
        list.querySelectorAll("input").forEach(c => c.addEventListener("change", () => { sel.options[c.dataset.i].selected = c.checked; upd(); syncCompanyDropdowns(); }));
        box.onclick = e => {
            const x = e.target.closest(".ms-x");
            if (!x) return;
            sel.options[x.dataset.i].selected = false;
            const cb = list.querySelector(`input[data-i="${x.dataset.i}"]`); if (cb) cb.checked = false;
            upd(); syncCompanyDropdowns();
        };
        upd();
    }
    // Same as the aspx (rebuildLocationNameDisplayOnly): Location "Company Name" and Claim "Company Name"
    // list ONLY the companies ticked in "Company code / Company Name" (code suffix removed), first one is the default.
    const stripCompanyCodeSuffix = t => String(t || "").replace(/\s*\([^)]*\)\s*$/, "").trim();
    function selectedCompanyNames() {
        const names = [...byId("companyCode").selectedOptions].map(o => stripCompanyCodeSuffix(o.textContent)).filter(Boolean);
        return [...new Set(names)];
    }
    function setCompanyValue(id, value) {          // select a company even if it is no longer ticked (edit of an old row)
        const el = byId(id); value = value ?? "";
        if (value && ![...el.options].some(o => o.value === value)) el.insertAdjacentHTML("beforeend", `<option value="${escapeHtml(value)}">${escapeHtml(value)}</option>`);
        el.value = value;
    }
    function syncCompanyDropdowns() {
        const names = selectedCompanyNames();
        ["locCompany", "claimCompany"].forEach(id => {
            const el = byId(id), cur = el.value;
            el.innerHTML = `<option value="">Select</option>` +
                names.map(t => `<option value="${escapeHtml(t)}">${escapeHtml(t)}</option>`).join("");
            el.value = names.includes(cur) ? cur : (names[0] || "");   // default = first selected company
        });
    }
    async function loadDistricts() {
        await loadSelect("district", `/districts?stateId=${byId("state").value}`, "name");
        byId("eqZone").value = ""; byId("eqZone").dataset.rate = 0;
    }
    async function loadEqZone() {
        if (!byId("district").value) { byId("eqZone").value = ""; byId("eqZone").dataset.rate = 0; return; }
        try {
            const r = await getJson(`/eq-zone?countryId=${byId("country").value || 0}&stateId=${byId("state").value}&districtId=${byId("district").value}&asOn=${byId("inceptionDate").value}`, true);
            const zr = num(pick(r, "rate", "eqRate", "zoneRate"));
            byId("eqZone").value = pick(r, "zone", "eqZone", "zoneName") ?? "";
            byId("eqZone").dataset.rate = zr;
            rates.eq = zr; calculate();
        } catch (e) { showMessage(e.message, false); }
    }
    // STFI and Terror rates (and GST) are date based: they come after the Inception Date is selected (asOn = Inception Date).
    async function loadRates() {
        const asOn = byId("inceptionDate").value;
        if (!asOn) { rates = { ...rates, stfi: 0, terror: 0 }; calculate(); return; }
        try { const r = await getJson(`/rates?asOn=${encodeURIComponent(asOn)}`, true); const g = pick(r, "gst", "gstPer", "gstRate"); rates = { ...rates, stfi: num(pick(r, "stfi", "stfiRate")), terror: num(pick(r, "terror", "terrorRate")), gst: g === undefined ? rates.gst : num(g) }; }
        catch (e) { showMessage("Rates could not be loaded: " + e.message, false); }
        byId("gstPer").textContent = rates.gst;
        calculate();
    }
    function buildLocationNo() {
        byId("locationNo").innerHTML = Array.from({ length: MAX_LOCATIONS }, (_, i) => `<option value="${i + 1}">Location ${i + 1}</option>`).join("");
    }
    function nextLocationNo() {
        const used = new Set(locations.map(l => Number(l.locationNo)));
        for (let i = 1; i <= MAX_LOCATIONS; i++) if (!used.has(i)) return i;
        return MAX_LOCATIONS;
    }

    // ---------- Premium calculation (same rules as the server and the old code-behind) ----------
    const r2 = v => Math.round((v + Number.EPSILON) * 100) / 100;
    const perMille = (si, rate, disc) => r2(si * rate * (1 - num(disc) / 100) / 1000);            // Fire / EQ / STFI
    const terrorPrem = (si, rate, disc) => r2(Math.round(si * rate * (1 - num(disc) / 100)) / 100); // Terror (EEI formula)

    let fireBaseRate = 0;   // occupancy based fire rate (sp_get_Fire_Industrial_RiskDiscription_byDescription), used until dates are chosen
    async function loadFireBaseRate() {
        try {
            const r = await getJson(`/fire-rate?occupancy=${encodeURIComponent(byId("occupancy").value.trim())}`, true);
            fireBaseRate = num(pick(r, "rate", "fireRate", "baseRate"));
        } catch (e) { fireBaseRate = 0; }
        calculate();
    }
    function fireRateByTerm() {
        const s = byId("inceptionDate").value, e = byId("expiryDate").value;
        if (!s) return 0;                           // rate comes after the Inception Date is selected
        if (!e || e < s) return fireBaseRate;   // aspx: base occupancy rate until the date slab applies
        const a = new Date(s), b = new Date(e);
        let yrs = b.getFullYear() - a.getFullYear();
        const anniv = new Date(a); anniv.setFullYear(a.getFullYear() + yrs);
        if (b < anniv) yrs--;
        return yrs > 10 ? 2.5 : yrs > 5 ? 2.25 : yrs > 2 ? 2.0 : 1.75;
    }
    // EQ base rate = highest zone rate among the locations (what the server saves)
    function eqBaseRate() {
        const r = locations.map(l => num(l.eqRate));
        return r.length ? Math.max(...r) : rates.eq;
    }
    function calculate() {
        const si = locations.reduce((t, l) => t + num(l.totalSumInsured), 0);
        const fr = fireRateByTerm();
        const gross = r2(si * fr / 1000), discAmt = r2(gross * num(byId("discFire").value) / 100), fire = gross - discAmt;
        byId("siFire").textContent = fmt(si); byId("rateFire").textContent = num(fr).toFixed(6);
        byId("premFire").textContent = fmt(gross); byId("discAmtFire").textContent = fmt(discAmt); byId("premAfterDisc").textContent = fmt(fire);

        const show = (key, rate, on, prem) => {
            byId("si" + key).textContent = fmt(on ? si : 0); byId("rate" + key).textContent = num(rate).toFixed(6); byId("prem" + key).textContent = fmt(prem);
            return prem;
        };
        const eqR = eqBaseRate();
        const eqOn = byId("chkEq").checked, stfiOn = byId("chkStfi").checked, terrorOn = byId("chkTerror").checked;
        const eq = show("Eq", eqR, eqOn, eqOn ? perMille(si, eqR, byId("discEq").value) : 0);
        const stfi = show("Stfi", rates.stfi, stfiOn, stfiOn ? perMille(si, rates.stfi, byId("discStfi").value) : 0);
        const terror = show("Terror", rates.terror, terrorOn, terrorOn ? terrorPrem(si, rates.terror, byId("discTerror").value) : 0);

        const addons = eq + stfi + terror, net = fire + addons, gst = r2(net * rates.gst / 100);
        byId("netPremium").textContent = fmt(net); byId("gstAmount").textContent = fmt(gst); byId("premiumPayable").textContent = fmt(net + gst);
        renderLocationRows();
        return { si, fire, eq, stfi, terror, addons, net, gst, payable: net + gst };
    }
    function locPremium(l) {
        const si = num(l.totalSumInsured), fr = fireRateByTerm();
        const fire = perMille(si, fr, byId("discFire").value);
        const eq = byId("chkEq").checked ? perMille(si, num(l.eqRate), byId("discEq").value) : 0;
        const stfi = byId("chkStfi").checked ? perMille(si, rates.stfi, byId("discStfi").value) : 0;
        const terror = byId("chkTerror").checked ? terrorPrem(si, rates.terror, byId("discTerror").value) : 0;
        return { fire, eq, stfi, terror, net: fire + eq + stfi + terror };
    }

    // ---------- Add-ons / clauses / notes ----------
    // Same logic as the aspx: Inception defaults to today; changing Inception sets Expiry = Inception + 1 year - 1 day;
    // an Expiry before Inception is rejected with a message.
    function addYearMinusDay(iso) {
        const [y, m, d] = iso.split("-").map(Number);
        const dim = new Date(y + 1, m, 0).getDate();                 // days in that month next year (29 Feb -> 28 Feb)
        const t = new Date(y + 1, m - 1, Math.min(d, dim)); if (EXPIRY_MINUS_ONE_DAY) t.setDate(t.getDate() - 1);
        return `${t.getFullYear()}-${String(t.getMonth() + 1).padStart(2, "0")}-${String(t.getDate()).padStart(2, "0")}`;
    }
    function todayIso() {
        const t = new Date();
        return `${t.getFullYear()}-${String(t.getMonth() + 1).padStart(2, "0")}-${String(t.getDate()).padStart(2, "0")}`;
    }
    let _rateTimer;
    function onInceptionChange() {
        const s = byId("inceptionDate").value;
        if (s && Number(s.slice(0, 4)) >= 1900) byId("expiryDate").value = addYearMinusDay(s);   // Expiry = Inception + 1 year
        calculate();
        clearTimeout(_rateTimer);                         // "change" and "input" both fire: load the rates once
        _rateTimer = setTimeout(refreshDateRates, 250);
    }
    // After the Inception Date is selected: STFI + Terror, Fire and Earthquake rates are loaded for that date.
    async function refreshDateRates() {
        await Promise.all([loadRates(), loadFireBaseRate(), loadEqZone()]);
        calculate();
    }
    function onExpiryChange() {
        const s = byId("inceptionDate").value, e = byId("expiryDate").value;
        if (s && e && e < s) showMessage("Expiry Date cannot be before Inception Date.", false);
        calculate();
    }
    function setDefaults() {
        byId("inceptionDate").value = ""; byId("expiryDate").value = "";      // blank until the user selects an Inception Date
        byId("policyType").value = "PEEI"; byId("occupancy").value = "LIDARs at various locations";
        byId("deductibleTheft").value = "10% of Claim amount subject to minimum of Rs 50,000/- for each and every claim";
        byId("deductibleOther").value = "5% of Claims Amount subject to a minimum of Rs. 10,000/- for each and every claim";
        byId("specialNote").value = ""; byId("specialConditionsList").innerHTML = ""; addSpecialRow("");
    }
    async function loadAddons() {
        try {
            const d = await getJson("/addons");
            if (d.length) byId("addonRows").innerHTML = d.map(a => `<tr data-id="${Number(a.id)}"><td><input type="checkbox" class="ad-chk"></td>
            <td>${escapeHtml(a.name)}</td><td><input class="ad-amt" type="text" autocomplete="off" maxlength="200" placeholder="Enter text"></td></tr>`).join("");
        } catch (e) { showMessage("Add-ons could not be loaded: " + e.message, false); }
    }
    async function loadClauses() {
        try {
            const d = await getJson("/clauses");
            if (d.length) byId("clauseRows").innerHTML = d.map(c => `<tr data-id="${Number(c.id)}"><td><input type="checkbox" class="cl-chk"${c.selected ? " checked" : ""}></td>
            <td>${escapeHtml(c.name)}</td></tr>`).join("");
        } catch (e) { showMessage("Clauses could not be loaded: " + e.message, false); }
    }
    function addSpecialRow(text, focus) {
        const d = document.createElement("div"); d.className = "list-row sc-row";
        d.innerHTML = `<textarea class="sc-in" rows="2" placeholder="Enter special condition...">${escapeHtml(text || "")}</textarea><button type="button" class="btn red small" title="Remove">&times;</button>`;
        d.querySelector("button").addEventListener("click", () => {
            d.remove();
            if (!byId("specialConditionsList").children.length) addSpecialRow("");   // always keep one box, like the aspx
        });
        byId("specialConditionsList").appendChild(d);
        if (focus) d.querySelector("textarea").focus();
    }
    const getSpecialConditions = () => [...document.querySelectorAll(".sc-in")].map(i => i.value.trim()).filter(Boolean).join("\n");
    function collectExtras() {
        return {
            coverage: byId("coverage").value.trim(),
            addons: [...byId("addonRows").querySelectorAll("tr[data-id]")].filter(r => r.querySelector(".ad-chk").checked)
                .map(r => ({ id: Number(r.dataset.id), amount: 0, text: r.querySelector(".ad-amt").value.trim() })),
            clauseIds: [...byId("clauseRows").querySelectorAll("tr[data-id]")].filter(r => r.querySelector(".cl-chk").checked).map(r => Number(r.dataset.id)),
            notes: byId("specialNote").value.trim() ? [byId("specialNote").value.trim()] : []
        };
    }
    async function quotationAction(action) {
        const id = Number(byId("quotationId").value);
        if (!id) return showMessage("Please save the quotation first.", false);
        try {
            const r = await postJson(`/quotation/${action}`, { id });
            if (r.url) { window.location.href = r.url; return; }
            showMessage(r.message || "Done.", true);
        } catch (e) { showMessage(e.message, false); }
    }
    function stepLocation(dir) {
        if (!locations.length) return;
        const cur = locations.findIndex(l => Number(l.id) === Number(byId("locationId").value));
        const next = Math.min(Math.max((cur < 0 ? (dir > 0 ? -1 : locations.length) : cur) + dir, 0), locations.length - 1);
        editLocation(Number(locations[next].id));
    }

    // ---------- Quotation (header + locations + claims + add-ons in ONE request) ----------
    function quotationPayload() {
        calculate();
        return {
            id: Number(byId("quotationId").value), listedEntityId: byId("listedEntity").value,
            companyCodes: [...byId("companyCode").selectedOptions].map(o => o.value),
            clientName: byId("clientName").value.trim(), clientAddress: byId("clientAddress").value.trim(),
            email: byId("clientEmail").value.trim(), mobile: byId("clientMobile").value.trim(),
            policyType: byId("policyType").value.trim(), insuranceCompanyId: byId("insuranceCompany").value,
            inceptionDate: byId("inceptionDate").value, expiryDate: byId("expiryDate").value,
            subjectMatter: byId("subjectMatter").value.trim(), deductibleTheft: byId("deductibleTheft").value.trim(),
            deductibleOther: byId("deductibleOther").value.trim(), specialConditions: getSpecialConditions(),
            specialNote: byId("specialNote").value.trim(),
            discFire: num(byId("discFire").value), discEq: num(byId("discEq").value), discStfi: num(byId("discStfi").value), discTerror: num(byId("discTerror").value),
            eq: byId("chkEq").checked, stfi: byId("chkStfi").checked, terror: byId("chkTerror").checked,
            ...collectExtras(),
            locations, claims
        };
    }
    // Mandatory-field check: red border + message + focus. Returns true when the field is filled.
    function requireField(id, msg) {
        const el = byId(id), empty = !String(el.value ?? "").trim();
        el.classList.toggle("field-error", empty);
        if (empty) { el.focus(); showMessage(msg, false); }
        return !empty;
    }
    // remove the red border as soon as the user types / selects something
    ["input", "change"].forEach(ev => document.addEventListener(ev, e => e.target.classList && e.target.classList.remove("field-error")));
    // ---- input filters (capture phase so totals see the cleaned value) ----
    // .dec-input : decimal number, digits + one "." and max 2 decimals (Sum Insured, Premium in Lakhs, Claim in Lakhs)
    // .yr-input  : digits only, max 4 characters (Manufacturing Year)
    document.addEventListener("input", e => {
        const t = e.target; if (!t.classList) return;
        if (t.classList.contains("dec-input")) {
            let v = t.value.replace(/[^0-9.]/g, "");
            const i = v.indexOf(".");
            if (i >= 0) v = v.slice(0, i + 1) + v.slice(i + 1).replace(/\./g, "").slice(0, 2);
            if (v !== t.value) t.value = v;
        } else if (t.classList.contains("yr-input")) {
            const v = t.value.replace(/\D/g, "").slice(0, 4);
            if (v !== t.value) t.value = v;
        }
    }, true);
    // ---- Add-on covers: a ticked add-on needs its text ----
    // un-ticking an add-on removes the red box
    document.addEventListener("change", e => {
        if (e.target.classList && e.target.classList.contains("ad-chk")) {
            const t = e.target.closest("tr").querySelector(".ad-amt");
            if (!e.target.checked) t.classList.remove("field-error");
        }
    });
    function validateAddons() {
        let first = null;
        byId("addonRows").querySelectorAll("tr[data-id]").forEach(r => {
            const t = r.querySelector(".ad-amt"), bad = r.querySelector(".ad-chk").checked && !t.value.trim();
            t.classList.toggle("field-error", bad);
            if (bad && !first) first = { t, name: r.cells[1].textContent.trim() };
        });
        if (!first) return true;
        const body = byId("addonRows").closest(".acc-body");
        if (body && body.classList.contains("hidden")) body.previousElementSibling.click();   // open ADD ON COVERS so the red box is visible
        first.t.focus();
        showMessage(`Please enter text for the selected Add-on Cover: ${first.name}.`, false);
        return false;
    }
    // Inception = today, Expiry = Inception + 1 year - 1 day (same as the aspx). Re-applied if the browser restored a blank value.
    function ensureDates() { /* no default dates: Expiry is set when Inception is selected */ }
    window.addEventListener("pageshow", ensureDates);
    async function saveQuotation() {
        const p = quotationPayload();
        if (!requireField("insuranceCompany", "Insurance Company is mandatory.")) return;
        if (!p.listedEntityId || !p.clientName || !p.inceptionDate || !p.expiryDate || !p.insuranceCompanyId)
            return showMessage("Please fill all mandatory (*) fields.", false);
        if (!p.companyCodes.length) return showMessage("Select at least one Company Code.", false);
        if (p.expiryDate < p.inceptionDate) return showMessage("Expiry date cannot be before inception date.", false);
        if (!requireField("subjectMatter", "Subject Matter Insured is mandatory.")) return;
        if (!requireField("coverage", "Coverage is mandatory.")) return;
        if (!validateAddons()) return;
        if (!locations.length) return showMessage("Add at least one location before saving.", false);
        const wasClone = cloneSourceId > 0 && !p.id;          // this save creates the cloned quotation
        try {
            const r = await postJson("/quotation/save", p);
            byId("quotationId").value = r.id ?? p.id;
            byId("btnSave").textContent = "Update Quotation";
            if (wasClone) {                                  // the clone is now a normal quotation
                cloneSourceId = 0;
                setUrlToSavedQuotation(byId("quotationId").value, r.quoteId);
            }
            showMessage((r.message || "Quotation saved successfully.") + (r.quoteNumber ? " Quote Number: " + r.quoteNumber + "." : ""), true);
            await Promise.all([loadLocations(), loadClaims()]);     // show what is really stored (DB ids)
            calculate();
        } catch (e) { showMessage(e.message, false); }
    }

    // ---------- Locations + annexure ----------
    function addAnnexureRow(r = {}) {
        const tr = document.createElement("tr");
        tr.innerHTML = `
        <td><input class="a-loc" value="${escapeHtml(r.assetLocation)}"></td>
        <td><input class="a-si dec-input" type="text" inputmode="decimal" autocomplete="off" placeholder="0.00" value="${escapeHtml(r.sumInsured)}"></td>
        <td><input class="a-unit" value="${escapeHtml(r.unitDetails)}"></td>
        <td><input class="a-date" type="date" value="${escapeHtml(toDateInput(r.installDate))}"></td>
        <td><input class="a-serial" value="${escapeHtml(r.serialNo)}"></td>
        <td><input class="a-year yr-input" type="text" inputmode="numeric" maxlength="4" autocomplete="off" placeholder="YYYY" value="${escapeHtml(r.mfgYear)}"></td>
        <td><button class="btn danger small" type="button">&times;</button></td>`;
        tr.querySelector(".a-si").addEventListener("input", annexTotal);
        tr.querySelector("button").addEventListener("click", () => { tr.remove(); annexTotal(); });
        byId("annexureRows").appendChild(tr);
        annexTotal();
    }
    function annexRows() {
        return [...byId("annexureRows").rows].map(tr => ({
            assetLocation: tr.querySelector(".a-loc").value.trim(), sumInsured: num(tr.querySelector(".a-si").value),
            unitDetails: tr.querySelector(".a-unit").value.trim(), installDate: tr.querySelector(".a-date").value,
            serialNo: tr.querySelector(".a-serial").value.trim(), mfgYear: tr.querySelector(".a-year").value
        })).filter(r => r.assetLocation || r.sumInsured);
    }
    function annexTotal() { byId("annexTotal").textContent = fmt(annexRows().reduce((t, r) => t + r.sumInsured, 0)); }

    async function loadLocations() {
        const qid = Number(byId("quotationId").value);
        const srcId = qid > 0 ? qid : cloneSourceId;        // clone: read the SOURCE quotation's locations
        if (srcId > 0) {
            try {
                locations = await getJson(`/locations?quotationId=${srcId}`);
                if (qid <= 0) {                              // clone: detach every row from the source record (new temp ids)
                    locations = locations.map(l => {
                        const { quotationId, ...rest } = l;
                        return { ...rest, id: nextTempId(), annexure: (l.annexure || []).map(a => { const { id, locationId, quotationId, ...r } = a; return r; }) };
                    });
                }
            }
            catch (e) { showMessage(e.message, false); }
        }
        renderLocations();
    }
    function renderLocations() {
        byId("locGridCount").textContent = `${locations.length} Locations`;
        byId("locCount").textContent = `${locations.length} of ${MAX_LOCATIONS}`;
        if (!Number(byId("locationId").value)) byId("locationNo").value = nextLocationNo();
        calculate();
    }
    function renderLocationRows() {
        byId("locationBody").innerHTML = locations.length ? locations.map(l => {
            const pr = locPremium(l), an = l.annexure || [];
            return `<tr><td>${escapeHtml(l.companyName)}</td>
        <td class="entity-name-cell" title="${escapeHtml(l.address)}">${escapeHtml(l.address)}</td><td>${escapeHtml(l.occupancy)}</td>
        <td>${escapeHtml(l.stateName)}</td><td>${escapeHtml(l.districtName)}</td><td>${escapeHtml(l.eqZone)}</td>
        <td class="entity-name-cell" title="${escapeHtml(an.map(a => a.assetLocation).join(", "))}">${escapeHtml(an.map(a => a.assetLocation).join(", "))}</td>
        <td style="text-align:right">${fmt(an.reduce((t, a) => t + num(a.sumInsured), 0))}</td><td style="text-align:right">${fmt(l.totalSumInsured)}</td>
        <td style="text-align:right">${fmt(pr.fire)}</td><td style="text-align:right">${fmt(pr.eq)}</td><td style="text-align:right">${fmt(pr.stfi)}</td>
        <td style="text-align:right">${fmt(pr.terror)}</td><td style="text-align:right">${fmt(pr.net)}</td>
        <td><div class="action-links">
            <button class="btn secondary small" onclick="editLocation(${Number(l.id)})">Edit</button>
            <button class="btn danger small" onclick="deleteLocation(${Number(l.id)})">Delete</button></div></td></tr>`;
        }).join("") : `<tr><td colspan="15" class="empty">No locations added yet.</td></tr>`;
    }
    // Adds / updates the location in this page only. It is stored when "Save Quotation" is clicked.
    function saveLocation() {
        const rows = annexRows();
        const label = id => (byId(id).value ? byId(id).selectedOptions[0]?.textContent ?? "" : "");
        const p = {
            id: Number(byId("locationId").value), locationNo: String(byId("locationNo").value), companyName: byId("locCompany").value,
            address: byId("locAddress").value.trim(), occupancy: byId("occupancy").value.trim(),
            countryId: Number(byId("country").value) || 0, stateId: Number(byId("state").value) || 0, districtId: Number(byId("district").value) || 0,
            stateName: label("state"), districtName: label("district"),
            eqZone: byId("eqZone").value, eqRate: num(byId("eqZone").dataset.rate),
            annexure: rows, totalSumInsured: rows.reduce((t, r) => t + r.sumInsured, 0)
        };
        if (!requireField("locCompany", "Company Name is mandatory.")) return;
        if (!requireField("locAddress", "Address is mandatory.")) return;
        if (!p.stateId) { byId("state").focus(); return showMessage("Please select a State.", false); }
        if (!p.districtId) { byId("district").focus(); return showMessage("Please select a District.", false); }
        if (!p.occupancy) return showMessage("Occupancy is required.", false);
        if (rows.some(r => r.mfgYear && !/^\d{4}$/.test(r.mfgYear))) return showMessage("Manufacturing Year must be 4 digits (YYYY).", false);
        if (!p.id && locations.length >= MAX_LOCATIONS) return showMessage(`Maximum ${MAX_LOCATIONS} locations allowed.`, false);
        if (locations.some(x => Number(x.id) !== p.id && String(x.locationNo) === p.locationNo))
            return showMessage(`Location No. ${p.locationNo} already exists.`, false);

        if (p.id) locations = locations.map(x => Number(x.id) === p.id ? { ...x, ...p } : x);
        else { p.id = nextTempId(); locations.push(p); }
        locations.sort((a, b) => Number(a.locationNo) - Number(b.locationNo));

        try { showMessage("Location added. Click Save Quotation to store it.", true); } catch (e) { console.error(e); }
        clearLocation(true);
        clearLocationFieldsHard();                        // Company Name -> Select and Address -> empty, even if the browser refills them
    }
    function editLocation(id) {
        const l = locations.find(x => Number(x.id) === id); if (!l) return;
        byId("locationId").value = l.id; byId("locationNo").value = l.locationNo; setCompanyValue("locCompany", l.companyName);
        byId("locAddress").value = l.address ?? ""; byId("occupancy").value = l.occupancy ?? "";
        byId("country").value = l.countryId || ""; byId("state").value = l.stateId || "";
        loadDistricts().then(() => {
            byId("district").value = l.districtId || ""; byId("eqZone").value = l.eqZone ?? ""; byId("eqZone").dataset.rate = num(l.eqRate);
        });
        byId("annexureRows").innerHTML = ""; (l.annexure?.length ? l.annexure : [{}]).forEach(addAnnexureRow);
        byId("btnSaveLoc").textContent = "Update Location"; window.scrollTo({ top: 0, behavior: "smooth" });
    }
    function deleteLocation(id) {
        if (!confirm("Delete this location?")) return;
        locations = locations.filter(x => Number(x.id) !== id);
        if (Number(byId("locationId").value) === id) clearLocation(); else renderLocations();
    }
    // Company Name -> "Select", Address -> empty (also drops any red mandatory border)
    function resetLocationFields() {
        const c = byId("locCompany"), a = byId("locAddress");
        if (![...c.options].some(o => o.value === "")) c.insertAdjacentHTML("afterbegin", '<option value="">Select</option>');
        [...c.options].forEach(o => { o.selected = false; o.removeAttribute("selected"); });
        c.selectedIndex = [...c.options].findIndex(o => o.value === "");
        a.value = ""; a.defaultValue = "";                // defaultValue too, so the browser cannot restore the old text
        [c, a].forEach(el => el.classList.remove("field-error"));
    }
    // clear now and again a moment later (beats browser autofill / re-render that put the old values back)
    function clearLocationFieldsHard() {
        resetLocationFields();
        [0, 50, 250].forEach(ms => setTimeout(resetLocationFields, ms));
        if (window.requestAnimationFrame) requestAnimationFrame(resetLocationFields);
    }
    function clearLocation(keepGeo = false) {
        byId("locationId").value = 0;
        resetLocationFields();
        // after "Save Location" State, District and EQ Zone stay selected (keepGeo = true)
        (keepGeo ? ["locCompany", "locAddress"] : ["locCompany", "locAddress", "state", "district", "eqZone"]).forEach(id => byId(id).value = "");
        ["locCompany", "locAddress"].forEach(id => byId(id).classList.remove("field-error"));
        if (!keepGeo) byId("eqZone").dataset.rate = 0;
        byId("occupancy").value = "LIDARs at various locations";
        byId("annexureRows").innerHTML = ""; addAnnexureRow(); byId("btnSaveLoc").textContent = "Save Location";
        renderLocations();
    }

    // ---------- Claims ----------
    function renderClaimYears(rows = []) {
        const thisYear = new Date().getFullYear();
        // always show the full year list (5 years); on Edit the saved values are placed against their own year,
        // and any saved year outside that list is kept too
        const years = Array.from({ length: 5 }, (_, i) => `${thisYear - 5 + i}-${thisYear - 4 + i}`);
        rows.forEach(r => { if (!years.includes(r.year)) years.push(r.year); });
        years.sort();
        byId("claimYearRows").innerHTML = years.map(y => {
            const r = rows.find(x => x.year === y) || {};
            return `<tr><td>${escapeHtml(y)}</td>
            <td><input class="c-prem dec-input" type="text" inputmode="decimal" autocomplete="off" placeholder="0.00" value="${escapeHtml(r.premium)}"></td>
            <td><input class="c-claim dec-input" type="text" inputmode="decimal" autocomplete="off" placeholder="0.00" value="${escapeHtml(r.claim)}"></td>
            <td class="c-ratio">0%</td><td><input class="c-inc" value="${escapeHtml(r.incident)}"></td></tr>`;
        }).join("");
        byId("claimYearRows").querySelectorAll("input").forEach(i => i.addEventListener("input", claimTotals));
        claimTotals();
    }
    function claimRows() {
        return [...byId("claimYearRows").rows].map(tr => ({
            year: tr.cells[0].textContent, premium: num(tr.querySelector(".c-prem").value),
            claim: num(tr.querySelector(".c-claim").value), incident: tr.querySelector(".c-inc").value.trim()
        }));
    }
    function claimTotals() {
        let tp = 0, tc = 0;
        [...byId("claimYearRows").rows].forEach(tr => {
            const p = num(tr.querySelector(".c-prem").value), c = num(tr.querySelector(".c-claim").value);
            tr.querySelector(".c-ratio").textContent = (p ? c / p * 100 : 0).toFixed(2) + "%"; tp += p; tc += c;
        });
        byId("claimTotalPremium").textContent = fmt(tp); byId("claimTotalClaim").textContent = fmt(tc);
        byId("claimTotalRatio").textContent = (tp ? tc / tp * 100 : 0).toFixed(2) + "%";
    }
    async function loadClaims() {
        const qid = Number(byId("quotationId").value);
        const srcId = qid > 0 ? qid : cloneSourceId;        // clone: read the SOURCE quotation's claims
        if (srcId > 0) {
            try {
                claims = await getJson(`/claims?quotationId=${srcId}`);
                if (qid <= 0) claims = claims.map(c => { const { quotationId, ...rest } = c; return { ...rest, id: nextTempId() }; });   // clone: new temp ids
            }
            catch (e) { showMessage(e.message, false); }
        }
        renderClaims();
    }
    function renderClaims() {
        byId("claimGridCount").textContent = `${claims.length} Claims`;
        byId("claimBody").innerHTML = claims.length ? claims.map(c => `
        <tr><td>${escapeHtml(c.companyName)}</td><td>${escapeHtml(c.year)}</td><td>${escapeHtml(c.lineOfBusiness)}</td>
        <td>${fmt(c.premium)}</td><td>${fmt(c.claim)}</td><td>${fmt(c.claimRatio)}</td><td>${escapeHtml(c.incident)}</td>
        <td><div class="action-links">
            <button class="btn secondary small" onclick="editClaim('${escapeHtml(c.companyName)}')">Edit</button>
            <button class="btn danger small" onclick="deleteClaim(${Number(c.id)})">Delete</button></div></td></tr>`).join("")
            : `<tr><td colspan="8" class="empty">No claims added yet.</td></tr>`;
    }
    // Adds / updates the claim rows in this page only. They are stored when "Save Quotation" is clicked.
    function saveClaim() {
        const company = byId("claimCompany").value;
        if (!company) return showMessage("Select a company for the claim.", false);
        const original = byId("claimOriginalCompany").value;
        const lob = byId("lineOfBusiness").value.trim();
        const rows = claimRows().filter(r => r.premium || r.claim);
        if (!rows.length) return showMessage("Please enter Premium or Claim value for at least one year.", false);

        const same = (a, b) => String(a).toLowerCase() === String(b).toLowerCase();
        if (original) claims = claims.filter(c => !same(c.companyName, original));      // rename = replace the old company's rows
        rows.forEach(r => {
            claims = claims.filter(c => !(same(c.companyName, company) && c.year === r.year));
            claims.push({
                id: nextTempId(), companyName: company, year: r.year, lineOfBusiness: lob,
                premium: r.premium, claim: r.claim, claimRatio: r.premium ? Math.round(r.claim / r.premium * 10000) / 100 : 0, incident: r.incident
            });
        });
        claims.sort((a, b) => a.companyName.localeCompare(b.companyName) || String(a.year).localeCompare(String(b.year)));

        showMessage("Claim added. Click Save Quotation to store it.", true);
        clearClaim(); renderClaims();
    }
    function editClaim(company) {
        const rows = claims.filter(c => c.companyName === company);
        setCompanyValue("claimCompany", company); byId("claimOriginalCompany").value = company;
        byId("lineOfBusiness").value = rows[0]?.lineOfBusiness ?? "";
        renderClaimYears(rows.map(c => ({ year: c.year, premium: c.premium, claim: c.claim, incident: c.incident })));
    }
    function deleteClaim(id) {
        if (!confirm("Delete this claim record?")) return;
        claims = claims.filter(c => Number(c.id) !== id);
        renderClaims();
    }
    function clearClaim() {
        byId("claimCompany").value = ""; byId("claimOriginalCompany").value = ""; byId("lineOfBusiness").value = ""; renderClaimYears();
    }

    // ---------- Reset ----------
    function resetAll() {
        byId("quotationId").value = 0; cloneSourceId = 0;
        document.querySelectorAll(".peei-left input:not([type=checkbox]):not([type=number]):not(.sc-in):not(.ad-amt), .peei-left textarea, .peei-left select")
            .forEach(el => { if (el.multiple) [...el.options].forEach(o => o.selected = false); else el.value = ""; });
        ["chkEq", "chkStfi", "chkTerror"].forEach(id => byId(id).checked = true);
        ["discFire", "discEq", "discStfi", "discTerror"].forEach(id => byId(id).value = 0);
        byId("btnSave").textContent = "Save Quotation"; setDefaults(); buildMulti();
        byId("addonRows").querySelectorAll("input[type=checkbox]").forEach(c => c.checked = false);
        byId("addonRows").querySelectorAll(".ad-amt").forEach(t => t.value = "");
        locations = []; claims = []; clearLocation(); clearClaim(); renderClaims(); hideMessage();
    }

    // ---------- Helpers ----------
    // Same values the old .aspx read from Session / QueryString. Adjust the sessionStorage keys if yours differ.
    function currentHeaders() {
        const store = k => sessionStorage.getItem(k);
        const loginId = store("loginId") || store("OTPUserID");
        const locationId = store("locationId") || store("LocationID") || store("TempLocation");
        const loginType = store("loginType") || store("TempLoginType");
        const productId = new URLSearchParams(window.location.search).get("Info") || store("productId");
        // JWT token from browser storage
        // const token =
        //     sessionStorage.getItem("authToken") ||
        //     localStorage.getItem("authToken") ||
        //     "";
        const h = {};
        // JWT authentication
        // if (token) {
        //     h["Authorization"] = `Bearer ${token}`;
        // }
        // console.log("Session token:", !!sessionStorage.getItem("authToken"));
        // console.log("Local token:", !!localStorage.getItem("authToken"));
        if (loginId) h["X-Login-Id"] = loginId;
        if (locationId) h["X-Location-Id"] = locationId;
        if (loginType) h["X-Login-Type"] = loginType;
        if (productId) h["X-Product-Id"] = productId;
        return h;
    }
    async function getJson(path, single = false) {
        const res = await fetch(apiBase + path, { headers: currentHeaders() });
        if (!res.ok) {
            const txt = await res.text().catch(() => "");
            let msg = ""; try { msg = JSON.parse(txt).message; } catch { msg = (txt || "").substring(0, 300); }
            throw new Error(msg || `Unable to load data (${path.split("?")[0]}) - HTTP ${res.status}.`);
        }
        const raw = await res.json();
        return single ? raw : (Array.isArray(raw) ? raw : Array.isArray(raw?.data) ? raw.data : []);
    }
    async function postJson(path, body) {
        const res = await fetch(apiBase + path, {
            method: "POST", headers: { "Content-Type": "application/json", ...currentHeaders() }, body: JSON.stringify(body)
        });
        const result = await res.json().catch(() => ({}));
        if (!res.ok) throw new Error(result.message || result.title || "Request failed.");
        return result;
    }
    const num = v => { const n = parseFloat(v); return isNaN(n) ? 0 : n; };
    const fmt = v => num(v).toLocaleString("en-IN", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    function toDateInput(v) {
        if (!v) return "";
        const s = String(v).trim(), m = s.match(/^(\d{1,2})[\/-](\d{1,2})[\/-](\d{4})/);   // dd/MM/yyyy -> yyyy-MM-dd
        return m ? `${m[3]}-${m[2].padStart(2, "0")}-${m[1].padStart(2, "0")}` : s.substring(0, 10);
    }
    function showMessage(m, ok) { const el = byId("message"); el.textContent = m; el.className = `message ${ok ? "success" : "error"}`; window.scrollTo({ top: 0, behavior: "smooth" }); clearTimeout(window._msgTimer); window._msgTimer = setTimeout(hideMessage, 4000); }
    function hideMessage() { byId("message").className = "message hidden"; }
    function escapeHtml(value) {
        return String(value ?? "").replaceAll("&", "&amp;").replaceAll("<", "&lt;").replaceAll(">", "&gt;")
            .replaceAll('"', "&quot;").replaceAll("'", "&#039;");
    }

    // ---------- Start ----------
    safe(ensureDates);   // dates are filled the moment the script loads
    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", initPage); else initPage();
    window.addEventListener("load", () => safe(ensureDates));

    // inline onclick handlers need these on window
    window.editLocation = editLocation; window.deleteLocation = deleteLocation;
    window.editClaim = editClaim; window.deleteClaim = deleteClaim;
})();