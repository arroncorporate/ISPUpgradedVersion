/**
 * wwwroot/CPM/cpm-premium-calc.js  v20261129-fix
 *
 * Changes vs v20261120-fix:
 *  FIX A — ProductID: state now reads ?Info= from the URL query string on
 *           startup and stores it as state.productId (fallback: 13).
 *           buildPayload() sends productId so the C# controller receives the
 *           correct value instead of 0 every time.
 *  FIX B — FK_LocationID: authHeaders() now reads LocationID from
 *           sessionStorage (same keys as EAR's premium-calc.js) and sends it
 *           as the X-Location-Id request header on every API call.
 *           The CpmController.LocationId property already reads that header,
 *           so no C# change is needed — the value was simply never sent.
 *
 * Changes from v20261120-fix (kept):
 *  FIX 4 — Template download: apiFetch now always sends Authorization header
 *           via authHeaders(); previously apiFetch skipped the token-check guard
 *           so a missing token caused a silent 401 with no feedback.
 *           Added explicit 401 handling and a loading indicator on the button.
 *  FIX 6 — Checkbox validation / page-scroll:
 *           showMsg() no longer calls scrollIntoView() — it shows the message
 *           in-place using a fixed/sticky banner so the page never jumps.
 *           All checkbox change-handlers (EQ, STFI, Floater, addon, clause,
 *           excess) already called showMsg() correctly; removing the scroll
 *           call is the only change needed.
 *
 * API route map:
 *  Entity list        → /api/master/entity/listed-entities        (same as SAT ✅)
 *  Company codes      → /api/common/entities/:id/companies        (same as SAT ✅)
 *  Insurance co.      → /api/common/insurance-companies           (same as SAT ✅)
 *  States             → /api/cpm/lookups/states                   (CPM SP: SelectState)
 *  Districts          → /api/cpm/lookups/districts/:stateId       (CPM SP: sp_get_District_byStateId)
 *  Zone + rates       → /api/cpm/lookups/zone-rates               (CPM SP: sp_get_fireZone)
 *  Addons             → /api/cpm/lookups/addons                   (CPM SP: sp_getAll_CPM_Addon_Master)
 *  Clauses            → /api/cpm/lookups/clauses                  (CPM SP: sp_getAll_CPM_Clauses_master)
 *  Excess             → /api/cpm/lookups/excess                   (CPM table: Excess_Masters WHERE Page='CPM')
 *  Template download  → /api/cpm/template
 *  Risk upload        → /api/cpm/upload-risks
 *  Save               → POST /api/cpm/quotation
 *  Update             → PUT  /api/cpm/quotation
 */
(function () {
    'use strict';

    const $ = id => document.getElementById(id);

    // Same exclusion list as SAT
    const excludedInsurerWords = ['life', 'adani', 'health', 'uiic', 'hdfc general', 'testing company'];

    // ── State ─────────────────────────────────────────────────────────────
    const state = {
        // Auth — read same keys as SAT / dashboard.js
        loginId: sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || '',
        loginName: sessionStorage.getItem('loginName') || sessionStorage.getItem('welcomeUser') || '',

        // ── FIX A: ProductID from URL query string (?Info=13) ─────────────
        // The page URL is  /CPM/cpm-premium-calc.html?Info=13
        // 13 is the CPM product discriminator stored in CPM_QuotationHeader_Master.ProductID.
        // Previously this was never read, so ProductID was always 0 in the DB
        // (the C# repo had a fallback of 13, but reading it from the URL is correct).
        productId: (function () {
            const p = new URLSearchParams(location.search);
            // Support both ?Info= (CPM convention) and ?productId= (generic fallback)
            const v = parseInt(p.get('Info') || p.get('productId') || '0', 10);
            return v > 0 ? v : 13;
        }()),

        // Company picker (mirrors SAT exactly)
        entityId: 0,
        entityName: '',          // ── Issue 4: selected entity name used in QuoteNumber
        companies: [],
        companiesLoading: false,
        companiesLoadedForEntity: null,
        companyRequestId: 0,
        selectedCompanyIds: [],
        savedCompanyNames: [],

        // Quote IDs
        quoteId: 0,
        quotationId: 0,
        quoteNumber: '',         // ── Issue 4: generated quote number returned from server
        // Original header creation date — must be echoed back on Update so the SP
        // receives its required @CPM_Cdate parameter (it has no default value).
        cpmCdate: null,

        // Lookup data
        riskRows: [],
        addons: [],
        clauses: [],
        excess: [],

        // Rates fetched from server
        zone: '',
        eqRate: 0,
        stfiRate: 0,
        gstRate: 18,

        uploadedAnnexure: null,

        // ── Issue 2: Claim experience records ────────────────────────────
        claimRecords: [],        // array of { companyName, lineOfBusiness, rows: [{year,premBefGst,claimsPaid,outstanding,incurred,remarks}] }
    };

    // ── Auth ──────────────────────────────────────────────────────────────
    function getToken() {
        return sessionStorage.getItem('authToken')
            || localStorage.getItem('authToken')
            || sessionStorage.getItem('token')
            || localStorage.getItem('token')
            || '';
    }

    function authHeaders(extra) {
        const token = getToken();

        // ── FIX B: send X-Location-Id so CpmController.LocationId receives
        // the real value from the logged-in user's session instead of 0.
        // Mirrors the pattern used in EAR's premium-calc.js (authHeaders there
        // reads the same sessionStorage keys and sends the same header name).
        const loc = sessionStorage.getItem('LocationID')
            || sessionStorage.getItem('TempLocation')
            || '';

        return {
            'X-Login-Id': state.loginId,
            'X-Login-Name': state.loginName,
            ...(loc ? { 'X-Location-Id': loc } : {}),
            ...(token ? { 'Authorization': `Bearer ${token}` } : {}),
            ...(extra || {}),
        };
    }

    async function api(url, options) {
        const token = getToken();
        if (!token) throw new Error('Login token missing. Please log in again.');

        const response = await fetch(url, {
            ...options,
            headers: authHeaders(options?.headers),
        });
        const body = await response.json().catch(() => null);

        if (!response.ok) {
            let msg = body?.message || body?.title || `Request failed (${response.status}).`;
            if (body?.errors) {
                msg = Object.entries(body.errors)
                    .map(([f, m]) => `${f}: ${m.join(', ')}`)
                    .join(' | ') || msg;
            }
            throw new Error(msg);
        }
        return body;
    }

    // ── FIX 4 — apiFetch: always send auth headers ────────────────────────
    // Previously apiFetch did not check for a token, causing silent 401s when
    // the user clicked "Download Template". Now it merges authHeaders() and
    // throws clearly when the token is absent.
    function apiFetch(url, options) {
        const token = getToken();
        if (!token) throw new Error('Login token missing. Please log in again.');
        return fetch(url, {
            ...options,
            headers: authHeaders(options?.headers),
        });
    }

    // ── Helpers ───────────────────────────────────────────────────────────
    function fmt(n) { return Math.round(parseFloat(n) || 0).toLocaleString('en-IN'); }
    function parseNum(id) { return parseFloat($(id)?.value ?? '0') || 0; }
    function parseTxt(id) { return $(id)?.value?.trim() ?? ''; }
    function dateVal(v) { return v ? String(v).slice(0, 10) : ''; }

    // ── FIX 6 — showMsg: NO scrollIntoView ───────────────────────────────
    // The original showMsg() called el.scrollIntoView({ behavior: 'smooth' })
    // which caused the page to jump to the top (#message banner) whenever any
    // checkbox was checked or unchecked, even mid-form.
    //
    // Fix: simply show the message in place. The message element should be
    // styled as position:sticky or position:fixed in CSS so it is always
    // visible without the page scrolling. We also add a brief highlight
    // animation class so the user notices it even without scrolling.
    // Success / error / info messages use the same SweetAlert2 popup as MBD and Boiler.
    // The in-page banner below is only a fallback when SweetAlert2 could not load.
    function showMsg(text, type = 'info') {
        const icon = type === 'success' ? 'success' : type === 'error' ? 'error' : 'info';
        const title = icon === 'success' ? 'Success' : icon === 'error' ? 'Error' : 'Information';
        if (window.Swal) {
            const lines = String(text ?? '').split(/\n| \| /);
            return lines.length > 1
                ? window.Swal.fire({ icon, title, html: lines.map(escHtml).join('<br>') })
                : window.Swal.fire({ icon, title, text });
        }
        const el = $('message');
        if (!el) return;
        el.textContent = text;
        el.className = `cpm-message ${type}`;
        el.hidden = false;

        // Briefly flash the banner to draw attention without scrolling
        el.classList.remove('cpm-message-flash');
        // Force reflow so the animation restarts on repeated calls
        void el.offsetWidth;
        el.classList.add('cpm-message-flash');

        // Auto-hide: errors stay 4 s (user may need to read them),
        // success/info messages clear after 3 s.
        const hideMs = type === 'error' ? 4000 : 3000;
        clearTimeout(el._hideTimer);
        el._hideTimer = setTimeout(() => { el.hidden = true; }, hideMs);
    }

    // ══════════════════════════════════════════════════════════════════════
    // INIT
    // ══════════════════════════════════════════════════════════════════════
    document.addEventListener('DOMContentLoaded', async () => {
        const welcome = $('welcomeUser');
        if (welcome) welcome.textContent = state.loginName ? `Welcome, ${state.loginName}` : 'Welcome';

        const logoutBtn = $('logoutBtn');
        if (logoutBtn) {
            logoutBtn.addEventListener('click', () => {
                sessionStorage.clear();
                localStorage.removeItem('authToken');
                localStorage.removeItem('token');
                window.location.replace('/AdminLogin.html');
            });
        }

        try {
            await Promise.all([
                loadEntities(),
                loadInsuranceCompanies(),
                loadStates(),
                loadAddons(),
                loadClauses(),
                loadExcess(),
            ]);
        } catch (err) {
            showMsg(err.message, 'error');
        }

        // Edit mode
        const params = new URLSearchParams(location.search);
        const qnId = parseInt(params.get('quotationId') || '0');
        if (qnId > 0) {
            await loadQuotation(qnId).catch(err => showMsg(err.message, 'error'));
            $('btnSave').hidden = true;
            $('btnUpdate').hidden = false;
            $('btnGenerateSlip').disabled = false; $('btnGenerateSlip').title = '';
            $('btnPlacementSlip').disabled = false; $('btnPlacementSlip').title = '';
        }

        bindEvents();
    });

    // ══════════════════════════════════════════════════════════════════════
    // LOOKUPS
    // ══════════════════════════════════════════════════════════════════════

    async function loadEntities() {
        const result = await api('/api/master/entity/listed-entities');
        const entities = Array.isArray(result) ? result : (result?.data || []);
        const sel = $('entity');
        sel.replaceChildren(new Option('-- Select Entity --', ''));
        entities.forEach(item => sel.add(new Option(
            item.listedEntity ?? item.ListedEntity ?? '',
            item.id ?? item.ID ?? item.Id
        )));
    }

    async function loadInsuranceCompanies() {
        const result = await api('/api/common/insurance-companies');
        const companies = Array.isArray(result) ? result : (result?.data || []);
        const unique = new Map();

        companies
            .filter(c => {
                const name = String(c.companyName ?? c.CompanyName ?? '').trim();
                return name && !excludedInsurerWords.some(w => name.toLowerCase().includes(w));
            })
            .forEach(c => {
                const name = String(c.companyName ?? c.CompanyName ?? '').trim();
                const key = name.toLowerCase();
                if (!unique.has(key)) {
                    unique.set(key, {
                        id: c.pkCompanyId ?? c.PkCompanyId ?? c.companyId ?? c.id,
                        name,
                    });
                }
            });

        const sel = $('insuranceCompany');
        sel.replaceChildren(new Option('Select', ''));
        [...unique.values()]
            .sort((a, b) => a.name.localeCompare(b.name))
            .forEach(c => sel.add(new Option(c.name, c.id)));
    }

    async function loadStates() {
        const result = await api('/api/cpm/lookups/states');
        const items = Array.isArray(result) ? result : (result?.data || []);
        const sel = $('ddlState');
        sel.replaceChildren(new Option('Select Data', '0'));
        items.forEach(s => {
            const name = s.Statename ?? s.stateName ?? s.StateName ?? '';
            const id = s.PK_StateID ?? s.stateId ?? s.StateId ?? '';
            if (name && id) sel.add(new Option(name, id));
        });
    }

    async function loadDistricts(stateId) {
        const sel = $('ddlDistrict');
        sel.replaceChildren(new Option('Select Data', '0'));
        if (!stateId || stateId === '0') return;

        const result = await api(`/api/cpm/lookups/districts/${stateId}`);
        const items = Array.isArray(result) ? result : (result?.data || []);
        items.forEach(d => {
            const name = d.DistrictName ?? d.districtName ?? '';
            const id = d.PK_DistrictId ?? d.districtId ?? d.DistrictId ?? '';
            if (name && id) sel.add(new Option(name, id));
        });
    }

    async function loadZoneRates() {
        const stateId = $('ddlState').value;
        const districtId = $('ddlDistrict').value;
        const incDate = $('inceptionDate').value;
        if (!stateId || stateId === '0' || !districtId || districtId === '0' || !incDate) return;

        try {
            const d = await api(
                `/api/cpm/lookups/zone-rates?stateId=${stateId}&districtId=${districtId}&inceptionDate=${incDate}`
            );
            state.zone = d.zone ?? d.Zone ?? '';
            state.eqRate = d.earthquakeRate ?? d.EarthquakeRate ?? 0;
            state.stfiRate = d.stfiRate ?? d.StfiRate ?? 0;
            state.gstRate = d.serviceTaxRate ?? d.ServiceTaxRate ?? 18;

            $('lblZone').textContent = state.zone || '—';
            $('eqRate').textContent = state.eqRate.toFixed(4);
            $('stfiRate').textContent = state.stfiRate.toFixed(4);
            $('gstLabel').textContent = `GST (${state.gstRate}%)`;
            recalculate();
        } catch (err) {
            console.warn('Zone-rates fetch failed:', err.message);
        }
    }

    async function loadAddons() {
        const result = await api('/api/cpm/lookups/addons');
        state.addons = Array.isArray(result) ? result : (result?.data || []);
        renderAddonTable();
    }

    async function loadClauses() {
        const result = await api('/api/cpm/lookups/clauses');
        state.clauses = Array.isArray(result) ? result : (result?.data || []);
        renderClauses();
    }

    async function loadExcess() {
        const result = await api('/api/cpm/lookups/excess');
        state.excess = Array.isArray(result) ? result : (result?.data || []);
        renderExcess();
    }

    // ══════════════════════════════════════════════════════════════════════
    // COMPANY PICKER  (identical to SAT)
    // ══════════════════════════════════════════════════════════════════════

    function onEntityChanged() {
        ++state.companyRequestId;
        closeCompanyOptions();
        state.entityId = Number($('entity').value || 0);
        // ── Issue 4: capture entity name for QuoteNumber generation ──────
        const sel = $('entity');
        const opt = sel.options[sel.selectedIndex];
        state.entityName = (opt && state.entityId > 0) ? (opt.textContent?.trim() ?? '') : '';
        state.companies = [];
        state.companiesLoading = false;
        state.companiesLoadedForEntity = null;
        state.selectedCompanyIds = [];
        state.savedCompanyNames = [];
        $('insuredName').value = '';
        renderCompanyChips();
        renderCompanyOptions();
    }

    async function loadCompaniesForEntity(entityId) {
        const items = await api(`/api/common/entities/${encodeURIComponent(entityId)}/companies`);
        return Array.isArray(items) ? items : (items?.data || []);
    }

    async function ensureCompaniesLoaded() {
        const entityId = state.entityId;
        if (!entityId || state.companiesLoadedForEntity === entityId || state.companiesLoading) return;

        const requestId = ++state.companyRequestId;
        state.companiesLoading = true;
        renderCompanyOptions();

        try {
            const companies = await loadCompaniesForEntity(entityId);
            if (requestId !== state.companyRequestId || entityId !== state.entityId) return;
            state.companies = companies;
            state.companiesLoadedForEntity = entityId;

            if (state.selectedCompanyIds.length > 0) {
                refreshSavedCompanyNames();
                updateInsuredName();
            }
            renderCompanyChips();
        } finally {
            if (requestId === state.companyRequestId) {
                state.companiesLoading = false;
                renderCompanyOptions();
            }
        }
    }

    function openCompanyOptions() {
        renderCompanyOptions();
        $('companyOptions').hidden = false;
        $('companyControl').setAttribute('aria-expanded', 'true');
        return ensureCompaniesLoaded().catch(err => showMsg(err.message, 'error'));
    }

    function closeCompanyOptions() {
        $('companyOptions').hidden = true;
        $('companyControl').setAttribute('aria-expanded', 'false');
    }

    function renderCompanyOptions() {
        const container = $('companyOptions');
        const filter = $('companySearch').value.trim().toLowerCase();
        container.replaceChildren();

        const addMsg = (text, cls = 'cpm-ms-empty') => {
            const div = document.createElement('div');
            div.className = cls;
            div.textContent = text;
            container.appendChild(div);
        };

        if (state.companiesLoading) { addMsg('Loading companies…', 'cpm-ms-loading'); return; }
        if (!state.entityId) { addMsg('Select an entity first.'); return; }

        const available = state.companies.filter(c => {
            const name = c.entityName ?? c.EntityName ?? '';
            const code = c.coCode ?? c.CoCode ?? '';
            return `${name} ${code}`.toLowerCase().includes(filter);
        });

        if (!available.length) {
            addMsg(state.companiesLoadedForEntity === state.entityId
                ? 'No matching companies.' : 'Open to load companies.');
            return;
        }

        available.forEach(c => {
            const id = Number(c.id ?? c.Id);
            const name = c.entityName ?? c.EntityName ?? '';
            const code = c.coCode ?? c.CoCode ?? '';
            const selected = state.selectedCompanyIds.includes(id);

            const opt = document.createElement('div');
            opt.className = 'cpm-ms-opt';
            opt.setAttribute('role', 'option');
            opt.setAttribute('aria-selected', String(selected));
            opt.innerHTML = `
                <span class="cpm-ms-opt-check">${selected ? '✓' : ''}</span>
                <span>${name} <span style="color:#6b7280">(${code})</span></span>`;
            opt.addEventListener('click', e => { e.stopPropagation(); toggleCompany(id); });
            container.appendChild(opt);
        });
    }

    function toggleCompany(id) {
        state.selectedCompanyIds = state.selectedCompanyIds.includes(id)
            ? state.selectedCompanyIds.filter(x => x !== id)
            : [...state.selectedCompanyIds, id];
        refreshSavedCompanyNames();
        updateInsuredName();
        renderCompanyChips();
        renderCompanyOptions();
    }

    function refreshSavedCompanyNames() {
        state.savedCompanyNames = state.selectedCompanyIds
            .map(id => {
                const c = state.companies.find(item => Number(item.id ?? item.Id) === id);
                return c?.entityName ?? c?.EntityName ?? '';
            })
            .filter(Boolean);
    }

    function updateInsuredName() {
        $('insuredName').value = state.savedCompanyNames.join(', ');
    }

    function renderCompanyChips() {
        const chips = $('companyChips');
        chips.replaceChildren();
        $('companySearch').placeholder = state.selectedCompanyIds.length ? 'Search companies...' : 'Search Company Code / Name';
        state.selectedCompanyIds.forEach(id => {
            const c = state.companies.find(item => Number(item.id ?? item.Id) === id);
            const name = c?.entityName ?? c?.EntityName ?? String(id);
            const code = c?.coCode ?? c?.CoCode ?? '';
            const chip = document.createElement('span');
            chip.className = 'cpm-ms-chip';
            chip.title = name;
            const label = document.createElement('span');
            label.className = 'cpm-ms-chip-label';
            label.textContent = code ? `${name} (${code})` : name;
            chip.appendChild(label);
            const btn = document.createElement('button');
            btn.type = 'button';
            btn.className = 'cpm-ms-chip-remove';
            btn.setAttribute('aria-label', `Remove ${name}`);
            btn.textContent = '×';
            btn.addEventListener('click', e => { e.stopPropagation(); toggleCompany(id); });
            chip.appendChild(btn);
            chips.appendChild(chip);
        });
    }

    // ══════════════════════════════════════════════════════════════════════
    // DYNAMIC ROWS
    // ══════════════════════════════════════════════════════════════════════

    function addDynamicRow(containerId, placeholder) {
        const list = $(containerId);
        const row = document.createElement('div');
        row.className = 'cpm-dynamic-row';
        const inp = document.createElement('input');
        inp.className = 'cpm-input';
        inp.placeholder = placeholder;
        const btn = document.createElement('button');
        btn.type = 'button';
        btn.className = 'cpm-btn-remove';
        btn.textContent = '×';
        btn.addEventListener('click', () => row.remove());
        row.append(inp, btn);
        list.appendChild(row);
    }

    function getDynamicValues(containerId) {
        return [...$(containerId).querySelectorAll('input')]
            .map(i => i.value.trim())
            .filter(Boolean);
    }

    function setDynamicValues(containerId, values) {
        const list = $(containerId);
        list.replaceChildren();
        (values || []).forEach(v => {
            addDynamicRow(containerId, '');
            list.lastElementChild.querySelector('input').value = v;
        });
    }

    // ══════════════════════════════════════════════════════════════════════
    // RENDER
    // ══════════════════════════════════════════════════════════════════════

    // ── renderRiskTable ───────────────────────────────────────────────────
    // Editable fields: Machine Description, Location, Year, Quantity, Sum Insured.
    // Read-only fields: Sr No, Risk Description, Risk Code, Risk Group, Rate, Premium.
    // Premium = round(SumInsured * Rate / 1000) — same formula as old CPM ASPX.
    // Any change to an editable cell updates state.riskRows[idx] and calls recalculate().
    function renderRiskTable(rows) {
        const tbody = $('riskTableBody');
        tbody.replaceChildren();

        rows.forEach((r, idx) => {
            // Normalise — state rows may use camelCase (from upload) or PascalCase (from API)
            const srNo = r.srNo ?? r.SrNo ?? (idx + 1);
            const desc = escHtml(r.riskDescription ?? r.RiskDescription ?? '');
            const code = escHtml(String(r.riskCode ?? r.RiskCode ?? ''));
            const group = escHtml(String(r.riskGroup ?? r.RiskGroup ?? ''));
            const rate = +(r.rate ?? r.Rate ?? 0);
            const machD = escHtml(r.machineDescription ?? r.MachineDescription ?? '');
            const loc = escHtml(r.location ?? r.Location ?? '');
            const year = +(r.year ?? r.Year ?? 0);
            const qty = +(r.quantity ?? r.Quantity ?? 1);
            const si = +(r.sumInsured ?? r.SumInsured ?? 0);
            const prem = Math.round(si * rate / 1000);

            // Keep state normalised to camelCase
            state.riskRows[idx] = {
                ...state.riskRows[idx],
                srNo, riskDescription: r.riskDescription ?? r.RiskDescription ?? '',
                riskCode: r.riskCode ?? r.RiskCode ?? '',
                riskGroup: r.riskGroup ?? r.RiskGroup ?? '',
                machineDescription: r.machineDescription ?? r.MachineDescription ?? '',
                location: r.location ?? r.Location ?? '',
                year, quantity: qty, sumInsured: si, rate, premium: prem,
            };

            const tr = document.createElement('tr');
            tr.dataset.idx = idx;
            tr.innerHTML = `
                <td class="cpm-num">${srNo}</td>
                <td>${desc}</td>
                <td>${code}</td>
                <td>${group}</td>
                <td><input type="text"   class="cpm-risk-input" data-field="machineDescription"
                        value="${machD}" placeholder="Machine description" style="min-width:120px"></td>
                <td><input type="text"   class="cpm-risk-input" data-field="location"
                        value="${loc}"  placeholder="Location" style="min-width:90px"></td>
                <td class="cpm-num"><input type="number" class="cpm-risk-input cpm-num" data-field="year"
                        value="${year}" min="2000" max="2099" style="width:68px;text-align:right"></td>
                <td class="cpm-num"><input type="number" class="cpm-risk-input cpm-num" data-field="quantity"
                        value="${qty}"  min="1" style="width:60px;text-align:right"></td>
                <td class="cpm-num"><input type="number" class="cpm-risk-input cpm-num" data-field="sumInsured"
                        value="${si}"   min="0" step="1" style="width:120px;text-align:right"></td>
                <td class="cpm-num risk-rate-cell">${rate.toFixed(4)}</td>
                <td class="cpm-num risk-prem-cell">${fmt(prem)}</td>`;
            tbody.appendChild(tr);

            // Wire live recalc on every editable input in this row
            tr.querySelectorAll('.cpm-risk-input').forEach(inp => {
                inp.addEventListener('input', () => {
                    const field = inp.dataset.field;
                    let val = inp.value;
                    if (field === 'sumInsured' || field === 'quantity' || field === 'year') {
                        val = parseFloat(val) || 0;
                    }
                    state.riskRows[idx][field] = val;

                    // Recalculate this row's premium immediately
                    const curSI = +(state.riskRows[idx].sumInsured ?? 0);
                    const curRate = +(state.riskRows[idx].rate ?? 0);
                    const curPrem = Math.round(curSI * curRate / 1000);
                    state.riskRows[idx].premium = curPrem;

                    // Update the premium cell in this row
                    tr.querySelector('.risk-prem-cell').textContent = fmt(curPrem);

                    // Recompute subtotals
                    const totalSI_ = state.riskRows.reduce((s, row) => s + (+(row.sumInsured ?? 0)), 0);
                    const totalPrem_ = state.riskRows.reduce((s, row) => s + (+(row.premium ?? 0)), 0);
                    $('subtotalSumInsured').textContent = fmt(totalSI_);
                    $('subtotalPremium').textContent = fmt(totalPrem_);

                    // Trigger full premium summary recalculation (discount, EQ, STFI, GST…)
                    recalculate();
                });
            });
        });

        // Initial subtotals
        const totalSI = state.riskRows.reduce((s, r) => s + (+(r.sumInsured ?? 0)), 0);
        const totalPrem = state.riskRows.reduce((s, r) => s + (+(r.premium ?? 0)), 0);
        $('subtotalSumInsured').textContent = fmt(totalSI);
        $('subtotalPremium').textContent = fmt(totalPrem);
        $('riskTableWrapper').hidden = rows.length === 0;
        recalculate();
    }

    function renderAddonTable() {
        const tbody = $('addonTableBody');
        tbody.replaceChildren();
        state.addons.forEach((a, idx) => {
            const id = a.CPM_AddonId ?? a.addonId ?? a.AddonId ?? idx;
            const name = a.CPM_AddonName ?? a.addonName ?? a.AddonName ?? '';
            const rate = +(a.CPM_Percentage ?? a.CPM_PerMille ?? a.percentRate ?? a.PercentRate ?? 0);
            const disc = !!(a.CPM_subDiscount ?? a.discStatus ?? a.DiscStatus);

            const tr = document.createElement('tr');
            tr.innerHTML = `
                <td><input type="checkbox" class="addon-chk" data-id="${id}"></td>
                <td>${name || '<em style="color:#9ca3af">—</em>'}</td>
                <td class="cpm-num">
                    <input type="number" class="cpm-addon-amount" data-id="${id}"
                           min="0" step="1" value="0" placeholder="0">
                </td>
                <td class="cpm-num addon-rate" data-id="${id}">${rate.toFixed(4)}</td>
                <td class="cpm-num addon-prem" data-id="${id}">0</td>
                <td><input type="checkbox" class="addon-disc" data-id="${id}" ${disc ? 'checked' : ''}></td>`;
            tbody.appendChild(tr);

            const chk = tr.querySelector('.addon-chk');
            const amtInput = tr.querySelector('.cpm-addon-amount');

            // ── FIX 6 — checkbox handler: validate inline, no page scroll ─
            chk.addEventListener('change', () => {
                if (!chk.checked) {
                    amtInput.value = 0;
                    const premCell = tr.querySelector(`.addon-prem[data-id="${id}"]`);
                    if (premCell) premCell.textContent = '0';
                    recalculate();
                    return;
                }
                const amt = parseFloat(amtInput.value) || 0;
                if (amt <= 0) {
                    chk.checked = false;          // revert immediately — no page jump
                    showMsg(`Please enter Sum Insured for "${name || 'this add-on'}" before selecting it.`, 'error');
                    amtInput.focus();
                    amtInput.classList.add('invalid');
                    return;
                }
                amtInput.classList.remove('invalid');
                recalculate();
            });

            amtInput.addEventListener('input', () => {
                amtInput.classList.remove('invalid');
                const amt = parseFloat(amtInput.value) || 0;
                if (amt <= 0 && chk.checked) {
                    chk.checked = false;
                    const premCell = tr.querySelector(`.addon-prem[data-id="${id}"]`);
                    if (premCell) premCell.textContent = '0';
                    // No alert — the checkbox visual state is enough feedback
                }
                recalculate();
            });

            const discChk = tr.querySelector('.addon-disc');
            discChk.addEventListener('change', () => {
                if (discChk.checked && !chk.checked) {
                    discChk.checked = false;
                    showMsg(`Please select the add-on "${name || 'this row'}" first before applying discount.`, 'error');
                    return;
                }
                recalculate();
            });
        });

        tbody.addEventListener('input', recalculate);
        tbody.addEventListener('change', recalculate);
    }

    function renderClauses() {
        const container = $('clausesList');
        container.replaceChildren();

        if (!state.clauses.length) {
            container.innerHTML = '<span style="color:#9ca3af;font-size:13px;">No clauses available.</span>';
            return;
        }

        state.clauses.forEach(cl => {
            const id = cl.CPM_ClauseId ?? cl.clauseId ?? cl.ClauseId ?? '';
            const name = cl.CPM_ClauseName ?? cl.clauseName ?? cl.ClauseName ?? '';
            if (!id && !name) return;

            const lbl = document.createElement('label');
            lbl.className = 'cpm-clause-item';

            const cb = document.createElement('input');
            cb.type = 'checkbox';
            cb.value = id ?? '';

            const sp = document.createElement('span');
            sp.textContent = name || `Clause #${id}`;
            if (!name) sp.style.color = '#9ca3af';

            // ── FIX 3 — clause checkbox: NO message on normal selection.
            // Alert should only appear on validation errors, not on every
            // checkbox toggle. The UI state (checked/unchecked) is feedback enough.
            // cb.addEventListener('change') intentionally left empty here.

            lbl.append(cb, sp);
            container.appendChild(lbl);
        });
    }

    function renderExcess() {
        const container = $('excessList');
        container.replaceChildren();

        if (!state.excess.length) {
            container.innerHTML = '<span style="color:#9ca3af;font-size:13px;">No excess options available.</span>';
            return;
        }

        state.excess.forEach(e => {
            const id = e.ExcessId ?? e.excessId ?? '';
            const name = e.ValueOfEquipments ?? e.valueOfEquipments ?? '';
            if (!id && !name) return;

            const lbl = document.createElement('label');
            lbl.className = 'cpm-clause-item';

            const cb = document.createElement('input');
            cb.type = 'checkbox';
            cb.value = id ?? '';

            const sp = document.createElement('span');
            sp.textContent = name || `Excess #${id}`;
            if (!name) sp.style.color = '#9ca3af';

            // ── FIX 3 — excess checkbox: NO message on normal selection.
            // Same rationale as clauses above — alerts only for errors.

            lbl.append(cb, sp);
            container.appendChild(lbl);
        });
    }

    // ══════════════════════════════════════════════════════════════════════
    // RECALCULATE
    // ══════════════════════════════════════════════════════════════════════

    function recalculate() {
        const totalSI = state.riskRows.reduce((s, r) => s + (+(r.sumInsured ?? r.SumInsured ?? 0)), 0);
        const totalPrem = state.riskRows.reduce((s, r) => s + (+(r.premium ?? r.Premium ?? 0)), 0);

        const discPct = parseNum('odDiscount');
        const discAmt = Math.round(totalPrem * discPct / 100);
        const afterDisc = totalPrem - discAmt;

        const eqEnabled = $('chkEarthquake').checked;
        // ── FIX 1 — EQ & STFI rates are per-mille (‰) not per-cent.
        // Old ASPX line 3680: (totalSumInsured * eqRate)   / 1000
        // Old ASPX line 3683: (totalSumInsured * stfiRate) / 1000
        const eqPrem = eqEnabled ? Math.round(totalSI * state.eqRate / 1000) : 0;
        const stfiEnabled = $('chkStfi').checked;
        const stfiPrem = stfiEnabled ? Math.round(totalSI * state.stfiRate / 1000) : 0;

        let addonTotal = 0;
        $('addonTableBody').querySelectorAll('tr').forEach(tr => {
            const chk = tr.querySelector('.addon-chk');
            if (!chk?.checked) return;
            const id = chk.dataset.id;
            const amt = parseFloat(tr.querySelector(`.cpm-addon-amount[data-id="${id}"]`)?.value || 0);
            const rate = parseFloat(tr.querySelector(`.addon-rate[data-id="${id}"]`)?.textContent || 0);
            const prem = Math.round(amt * rate / 100);
            const cell = tr.querySelector(`.addon-prem[data-id="${id}"]`);
            if (cell) cell.textContent = fmt(prem);
            addonTotal += prem;
        });

        const allTotal = afterDisc + eqPrem + stfiPrem + addonTotal;
        const floterEnabled = $('chkFloter').checked;
        const floterPrem = floterEnabled ? Math.round(allTotal * 0.10) : 0;
        const netPrem = allTotal + floterPrem;
        const gst = Math.round(netPrem * state.gstRate / 100);
        const payable = netPrem + gst;

        // const spPct = parseFloat($('shortPeriod').value) || 0;
        // let shortRatePrem = 0, shortGstPrem = 0, sortPeriodPrem = 0;
        // if (spPct > 0) {
        //     shortRatePrem = Math.round(netPrem * spPct / 100);
        //     shortGstPrem = Math.round(shortRatePrem * state.gstRate / 100);
        //     sortPeriodPrem = shortRatePrem + shortGstPrem;
        // }

        $('eqRate').textContent = state.eqRate.toFixed(4);
        $('stfiRate').textContent = state.stfiRate.toFixed(4);
        $('eqPremium').textContent = fmt(eqPrem);
        $('stfiPremium').textContent = fmt(stfiPrem);
        $('floterPremium').textContent = fmt(floterPrem);

        $('totalPremium').textContent = fmt(totalPrem);
        $('discountRate').textContent = `${discPct}%`;
        $('discountAmount').textContent = fmt(discAmt);
        $('premAfterDisc').textContent = fmt(afterDisc);
        $('eqPremDisplay').textContent = fmt(eqPrem);
        $('stfiPremDisplay').textContent = fmt(stfiPrem);
        $('addonTotal').textContent = fmt(addonTotal);
        $('allTotalPremium').textContent = fmt(allTotal);
        $('floterPremDisplay').textContent = fmt(floterPrem);
        $('netPremium').textContent = fmt(netPrem);
        $('gstLabel').textContent = `GST (${state.gstRate}%)`;
        $('gstAmount').textContent = fmt(gst);
        $('premiumPayable').textContent = fmt(payable);
    }

    // ══════════════════════════════════════════════════════════════════════
    // PAYLOAD BUILDERS
    // ══════════════════════════════════════════════════════════════════════

    function getAddonData() {
        return [...$('addonTableBody').querySelectorAll('tr')]
            .filter(tr => tr.querySelector('.addon-chk')?.checked)
            .map(tr => {
                const id = tr.querySelector('.addon-chk').dataset.id;
                const amt = parseFloat(tr.querySelector(`.cpm-addon-amount[data-id="${id}"]`)?.value || 0);
                const rate = parseFloat(tr.querySelector(`.addon-rate[data-id="${id}"]`)?.textContent || 0);
                const prem = Math.round(amt * rate / 100);
                const disc = tr.querySelector(`.addon-disc[data-id="${id}"]`)?.checked ?? false;
                const cdateaddon = new Date();
                return { addonId: Number(id), amount: amt, rate, premium: prem, discStatus: disc, actualRate: rate, cdate: cdateaddon };
            });
    }

    function getSelectedClauses() {
        return [...$('clausesList').querySelectorAll('input[type="checkbox"]:checked')]
            .map(cb => cb.value).join(',');
    }

    function getSelectedExcess() {
        return [...$('excessList').querySelectorAll('input[type="checkbox"]:checked')]
            .map(cb => cb.value).join(',');
    }

    function buildPayload() {
        const totalSI = state.riskRows.reduce((s, r) => s + (+(r.sumInsured ?? r.SumInsured ?? 0)), 0);
        const totalPrem = state.riskRows.reduce((s, r) => s + (+(r.premium ?? r.Premium ?? 0)), 0);
        const discPct = parseNum('odDiscount');
        const discAmt = Math.round(totalPrem * discPct / 100);
        const afterDisc = totalPrem - discAmt;

        const eqEnabled = $('chkEarthquake').checked;
        // ── FIX 1 — per-mille (same fix as recalculate above)
        const eqPrem = eqEnabled ? Math.round(totalSI * state.eqRate / 1000) : 0;
        const stfiEnabled = $('chkStfi').checked;
        const stfiPrem = stfiEnabled ? Math.round(totalSI * state.stfiRate / 1000) : 0;

        const addonData = getAddonData();
        const addonTotal = addonData.reduce((s, a) => s + a.premium, 0);
        const allTotal = afterDisc + eqPrem + stfiPrem + addonTotal;

        const floterEnabled = $('chkFloter').checked;
        const floterPrem = floterEnabled ? Math.round(allTotal * 0.10) : 0;
        const netPrem = allTotal + floterPrem;
        const gst = Math.round(netPrem * state.gstRate / 100);
        const payable = netPrem + gst;

        // Null-safe reads — shortPeriod and intermediary are hidden inputs
        // added to the HTML so they always exist, but guard anyway.
        const spPct = parseFloat($('shortPeriod')?.value ?? '0') || 0;
        let shortRatePrem = 0, shortGstPrem = 0, sortPeriodPrem = 0;
        if (spPct > 0) {
            shortRatePrem = Math.round(netPrem * spPct / 100);
            shortGstPrem = Math.round(shortRatePrem * state.gstRate / 100);
            sortPeriodPrem = shortRatePrem + shortGstPrem;
        }

        return {
            quoteId: state.quoteId, quotationId: state.quotationId,
            // Echo original header creation date back so sp_update_CPM_QuotationHeader_master
            // receives its required @CPM_Cdate parameter (the SP has no default for it).
            cpmCdate: state.cpmCdate,
            // ── FIX A: send the product ID read from ?Info= ───────────────
            // Previously productId was never included in the payload, so the
            // C# repo always saw 0 and fell back to the hardcoded value of 13.
            // Sending it explicitly is correct and future-proof.
            productId: state.productId,
            clientName: parseTxt('insuredName'),
            clientAddress: parseTxt('clientAddress'),
            mobileNo: parseTxt('mobileNo'),
            emailId: parseTxt('emailId'),
            intermediary: parseTxt('intermediary') || '',
            inceptionDate: parseTxt('inceptionDate'),
            expiryDate: parseTxt('expiryDate'),
            shortPeriodInsurance: parseFloat($('shortPeriod')?.value ?? '0') || 0,
            insuranceCompanyId: Number($('insuranceCompany').value) || 0,
            stateId: Number($('ddlState').value) || 0,
            districtId: Number($('ddlDistrict').value) || 0,
            zone: state.zone,
            hypothication: getDynamicValues('hypothicationList'),
            additionalInsured: getDynamicValues('additionalInsuredList'),
            riskRows: state.riskRows,
            totalSumInsured: totalSI,
            totalPremium: totalPrem,
            discountPercent: discPct,
            discountAmount: discAmt,
            premiumAfterDiscount: afterDisc,
            earthquakeIsDisc: eqEnabled,
            earthquakeAmount: eqEnabled ? totalSI : 0,
            earthquakeRate: state.eqRate,
            earthquakePremium: eqPrem,
            stfiIsDisc: stfiEnabled,
            stfiAmount: stfiEnabled ? totalSI : 0,
            stfiRate: state.stfiRate,
            stfiPremium: stfiPrem,
            floterIsDisc: floterEnabled,
            floterPremium: floterPrem,
            allTotalPremium: allTotal,
            netPremium: netPrem,
            serviceTaxRate: state.gstRate,
            serviceTax: gst,
            payablePremium: payable,
            shortRatePremium: shortRatePrem,
            shortRateGstPremium: shortGstPrem,
            sortPeriodPremium: sortPeriodPrem,
            addons: addonData,
            clauses: getSelectedClauses(),
            excessIds: getSelectedExcess(),
            annexurePath: state.uploadedAnnexure?.path ?? state.uploadedAnnexure?.existingPath ?? null,
            annexureFileName: state.uploadedAnnexure?.fileName ?? null,
            annexureFileType: state.uploadedAnnexure?.fileType ?? null,
            annexureUploadDate: state.uploadedAnnexure?.uploadDate ?? null,
            // ── Issue 4: Entity fields ────────────────────────────────────
            entityName: state.entityName,
            entityCode: state.selectedCompanyIds.join(','),
            notes: null,          // kept NULL per requirements
            // ── Issue 2: Claim records ─────────────────────────────────────
            claimRecords: getClaimRecords(),
        };
    }

    // ══════════════════════════════════════════════════════════════════════
    // CLAIM EXPERIENCE (Issue 2)
    // ══════════════════════════════════════════════════════════════════════

    /** Fixed 5-year labels (FY format) */
    const CLAIM_YEARS = ['2021-2022', '2022-2023', '2023-2024', '2024-2025', '2025-2026'];

    function getClaimRecords() {
        return state.claimRecords.map(rec => ({
            companyName: rec.companyName ?? '',
            lineOfBusiness: rec.lineOfBusiness ?? '',
            rows: (rec.rows ?? []).map(r => {
                const prem = parseFloat(r.premBefGst ?? 0) || 0;
                const incurred = parseFloat(r.incurred ?? 0) || 0;
                return {
                    year: r.year ?? '',
                    premBefGst: prem,
                    claimsPaid: parseFloat(r.claimsPaid ?? 0) || 0,
                    outstanding: parseFloat(r.outstanding ?? 0) || 0,
                    incurred: incurred,
                    // Send the calculated ratio so the server can persist it
                    claimsRatio: prem > 0 ? parseFloat((incurred / prem * 100).toFixed(2)) : null,
                    remarks: r.remarks ?? '',
                };
            }),
        }));
    }

    function renderClaimSection() {
        const list = $('claimEntriesList');
        const empty = $('claimEmptyState');
        list.replaceChildren();
        if (!state.claimRecords.length) { empty.hidden = false; return; }
        empty.hidden = true;
        state.claimRecords.forEach((rec, recIdx) => renderClaimEntry(list, rec, recIdx));
    }

    function renderClaimEntry(container, rec, recIdx) {
        const entry = document.createElement('div');
        entry.className = 'cpm-claim-entry';
        entry.dataset.idx = recIdx;

        // ── Issue 4: Company Name = selected companies from Company Code picker
        // Build option list from state.savedCompanyNames (the chip labels already
        // set when user picks companies via the company code multi-select).
        const companyOptions = (state.savedCompanyNames ?? []);

        // ── Issue 4: Insured Name = dropdown of company names
        const insuredOptions = companyOptions.length
            ? companyOptions
            : (state.companies ?? []).map(c => c.insuredName ?? c.InsuredName ?? c.name ?? '').filter(Boolean);

        const makeOpts = (arr, selectedVal) =>
            [`<option value="">Select…</option>`,
                ...arr.map(name =>
                    `<option value="${escHtml(name)}"${name === selectedVal ? ' selected' : ''}>${escHtml(name)}</option>`)
            ].join('');

        entry.innerHTML = `
            <div class="cpm-claim-entry-header">
                <span class="cpm-claim-entry-title">Claim Record #${recIdx + 1}</span>
                <button type="button" class="cpm-btn-remove cpm-claim-remove" aria-label="Remove">×</button>
            </div>
            <div class="cpm-row" style="margin-bottom:12px;gap:12px">
                <div class="cpm-col-6">
                    <label class="cpm-label">Company Name <span class="cpm-req">*</span></label>
                    <select class="cpm-input cpm-claim-company" required>
                        ${makeOpts(companyOptions, rec.companyName ?? '')}
                    </select>
                </div>
                                <div class="cpm-col-6">
                    <label class="cpm-label">Line of Business <span class="cpm-req">*</span></label>
                    <input class="cpm-input cpm-claim-lob" type="text" placeholder="e.g. CPM"
                           value="${escHtml(rec.lineOfBusiness ?? '')}">
                </div>
            </div>
            <div class="cpm-claim-table-wrap">
                <table class="cpm-claim-table">
                    <thead>
                        <tr>
                            <th>Year</th>
                            <th>Premium bef. GST (Rs.)</th>
                            <th>Claims Paid</th>
                            <th>Outstanding Claims<br><small style="font-weight:400;font-size:10px">(Prem − Claims Paid)</small></th>
                            <th>Incurred Claims (Rs.)</th>
                            <th>Claims Ratio (%)<br><small style="font-weight:400;font-size:10px">(Incurred / Prem) × 100</small></th>
                            <th>Remarks</th>
                        </tr>
                    </thead>
                    <tbody>
                        ${CLAIM_YEARS.map((yr, yi) => {
            const row = (rec.rows ?? [])[yi] ?? {};
            const prem = parseFloat(row.premBefGst ?? 0) || 0;
            const paid = parseFloat(row.claimsPaid ?? 0) || 0;
            // Issue 5: Outstanding = PremBefGST − ClaimsPaid
            const outstanding = Math.max(0, prem - paid);
            // Incurred = ClaimsPaid + Outstanding
            const incurred = paid + outstanding;
            // Claims Ratio = (Incurred / PremBefGST) × 100; blank when prem is zero
            const claimsRatio = prem > 0 ? (incurred / prem * 100).toFixed(2) : '';
            return `<tr>
                                <td class="cpm-claim-yr">${yr}</td>
                                <td><input class="cpm-input cpm-claim-prem" type="number" min="0" step="0.01"
                                    data-field="premBefGst" data-yi="${yi}"
                                    value="${prem || 0}"></td>
                                <td><input class="cpm-input cpm-claim-paid" type="number" min="0" step="0.01"
                                    data-field="claimsPaid" data-yi="${yi}"
                                    value="${paid || 0}"></td>
                                <td><input class="cpm-input cpm-claim-outstanding" type="number" min="0" step="0.01"
                                    data-field="outstanding" data-yi="${yi}"
                                    value="${outstanding}" readonly style="background:#f0f9ff"></td>
                                <td><input class="cpm-input" type="number" min="0" step="0.01"
                                    data-field="incurred" data-yi="${yi}"
                                    value="${incurred}" readonly style="background:#f0f9ff"></td>
                                <td><input class="cpm-input" type="text"
                                    data-field="claimsRatio" data-yi="${yi}"
                                    value="${claimsRatio}" readonly style="background:#f0f9ff;text-align:right"></td>
                                <td><input class="cpm-input" type="text" data-field="remarks" data-yi="${yi}"
                                    value="${escHtml(row.remarks ?? '')}"></td>
                            </tr>`;
        }).join('')}
                    </tbody>
                </table>
            </div>`;

        // ── Issue 5: Recalculate Outstanding & Incurred on PremBefGST or ClaimsPaid change
        function recalcClaimRow(tbody, yi) {
            const tr = tbody.querySelectorAll('tr')[yi];
            if (!tr) return;
            const prem = parseFloat(tr.querySelector('[data-field="premBefGst"]')?.value ?? 0) || 0;
            const paid = parseFloat(tr.querySelector('[data-field="claimsPaid"]')?.value ?? 0) || 0;
            const outstanding = Math.max(0, prem - paid);
            const incurred = paid + outstanding;
            const outCell = tr.querySelector('[data-field="outstanding"]');
            const incCell = tr.querySelector('[data-field="incurred"]');
            const ratioCell = tr.querySelector('[data-field="claimsRatio"]');
            if (outCell) outCell.value = outstanding.toFixed(2);
            if (incCell) incCell.value = incurred.toFixed(2);
            if (ratioCell) ratioCell.value = prem > 0 ? (incurred / prem * 100).toFixed(2) : '';
        }

        const tbody = entry.querySelector('tbody');
        entry.querySelectorAll('.cpm-claim-prem, .cpm-claim-paid').forEach(inp => {
            inp.addEventListener('input', () => {
                recalcClaimRow(tbody, Number(inp.dataset.yi));
                syncClaimRecord(entry, recIdx);
            });
        });
        entry.querySelectorAll('[data-field="remarks"]').forEach(inp => {
            inp.addEventListener('input', () => syncClaimRecord(entry, recIdx));
        });

        // Company / LoB field sync
        entry.querySelector('.cpm-claim-company').addEventListener('change', () => syncClaimRecord(entry, recIdx));
        // NOTE: .cpm-claim-insured was removed from the template; guard against null
        const insuredEl = entry.querySelector('.cpm-claim-insured');
        if (insuredEl) insuredEl.addEventListener('change', () => syncClaimRecord(entry, recIdx));
        entry.querySelector('.cpm-claim-lob').addEventListener('input', () => syncClaimRecord(entry, recIdx));

        // Remove button
        entry.querySelector('.cpm-claim-remove').addEventListener('click', () => {
            state.claimRecords.splice(recIdx, 1);
            renderClaimSection();
        });

        container.appendChild(entry);
    }

    function syncClaimRecord(entry, recIdx) {
        const rec = state.claimRecords[recIdx];
        if (!rec) return;
        rec.companyName = entry.querySelector('.cpm-claim-company')?.value ?? '';
        rec.insuredName = entry.querySelector('.cpm-claim-insured')?.value ?? '';
        rec.lineOfBusiness = entry.querySelector('.cpm-claim-lob')?.value ?? '';
        const tbody = entry.querySelector('tbody');
        CLAIM_YEARS.forEach((yr, yi) => {
            const tr = tbody?.querySelectorAll('tr')[yi];
            if (!tr || !rec.rows) return;
            if (!rec.rows[yi]) rec.rows[yi] = { year: yr };
            const prem = parseFloat(tr.querySelector('[data-field="premBefGst"]')?.value ?? 0) || 0;
            const paid = parseFloat(tr.querySelector('[data-field="claimsPaid"]')?.value ?? 0) || 0;
            const outstanding = Math.max(0, prem - paid);
            const incurred = paid + outstanding;
            rec.rows[yi].premBefGst = prem;
            rec.rows[yi].claimsPaid = paid;
            rec.rows[yi].outstanding = outstanding;
            rec.rows[yi].incurred = incurred;
            // Store claimsRatio so it is included in the save payload
            rec.rows[yi].claimsRatio = prem > 0 ? parseFloat((incurred / prem * 100).toFixed(2)) : null;
            rec.rows[yi].remarks = tr.querySelector('[data-field="remarks"]')?.value ?? '';
        });
    }

    function escHtml(s) {
        return String(s ?? '').replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');
    }

    // ══════════════════════════════════════════════════════════════════════
    // VALIDATION
    // ══════════════════════════════════════════════════════════════════════

    // ── Issue 3: validation helpers ───────────────────────────────────────
    const MOBILE_RE = /^[6-9]\d{9}$/;        // Indian 10-digit mobile
    const EMAIL_RE = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

    function markField(id, valid, msg) {
        const el = $(id);
        if (!el) return;
        el.classList.toggle('cpm-input-invalid', !valid);
        // Look for dedicated error span (id + 'Err'), fall back to sibling
        const hint = $(`${id}Err`) ?? el.parentElement?.querySelector('.cpm-field-error');
        if (hint) hint.textContent = valid ? '' : msg;
    }

    function validate() {
        const errors = [];
        if (!parseTxt('insuredName')) errors.push('Insured Name is required.');
        if (!parseTxt('inceptionDate')) errors.push('Inception Date is required.');
        if (!parseTxt('expiryDate')) errors.push('Expiry Date is required.');
        if (!Number($('insuranceCompany')?.value)) errors.push('Please select an Insurance Company.');
        if (!state.riskRows.length) errors.push('Please upload the risk Excel template.');

        // ── Issue 3 — mobile validation ───────────────────────────────────
        const mobile = parseTxt('mobileNo');
        if (!mobile) {
            errors.push('Mobile Number is required.');
            markField('mobileNo', false, 'Mobile Number is required.');
        } else if (!MOBILE_RE.test(mobile)) {
            errors.push('Mobile number must be a valid 10-digit Indian number (starts with 6-9).');
            markField('mobileNo', false, 'Enter a valid 10-digit mobile number.');
        } else {
            markField('mobileNo', true, '');
        }

        // ── Issue 3 — email validation ────────────────────────────────────
        const email = parseTxt('emailId');
        if (!email) {
            errors.push('Email Address is required.');
            markField('emailId', false, 'Email Address is required.');
        } else if (!EMAIL_RE.test(email)) {
            errors.push('Email address is not valid.');
            markField('emailId', false, 'Enter a valid email address.');
        } else {
            markField('emailId', true, '');
        }

        if (errors.length) { showMsg(errors.join(' | '), 'error'); return false; }
        return true;
    }

    // ══════════════════════════════════════════════════════════════════════
    // SAVE / UPDATE
    // ══════════════════════════════════════════════════════════════════════

    async function saveQuotation() {
        if (!validate()) return;
        try {
            const d = await api('/api/cpm/quotation', {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify(buildPayload()),
            });
            if (d.success) {
                state.quoteId = d.quoteId; state.quotationId = d.quotationId;
                state.quoteNumber = d.quoteNumber ?? '';
                // Null-safe — hidden inputs must exist but guard to be safe
                const hfQ = $('hfQuoteId'); if (hfQ) hfQ.value = d.quoteId;
                const hfQn = $('hfQuotationId'); if (hfQn) hfQn.value = d.quotationId;
                const btnS = $('btnSave'); if (btnS) btnS.hidden = true;
                const btnU = $('btnUpdate'); if (btnU) btnU.hidden = false;
                const btnG = $('btnGenerateSlip'); if (btnG) btnG.disabled = false; btnG.title = '';
                const btnP = $('btnPlacementSlip'); if (btnP) btnP.disabled = false; btnP.title = '';
                const qnLabel = state.quoteNumber ? ` | Quote No: ${state.quoteNumber}` : '';
                showMsg(`Saved successfully${qnLabel}`, 'success');
            } else { showMsg(d.message ?? 'Save failed.', 'error'); }
        } catch (err) { showMsg(err.message, 'error'); }
    }

    async function updateQuotation() {
        if (!validate()) return;
        try {
            const d = await api('/api/cpm/quotation', {
                method: 'PUT',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify(buildPayload()),
            });
            if (d.success) {
                const btnG = $('btnGenerateSlip'); if (btnG) btnG.disabled = false; btnG.title = '';
                const btnP = $('btnPlacementSlip'); if (btnP) btnP.disabled = false; btnP.title = '';
                showMsg('Updated successfully.', 'success');
            } else { showMsg(d.message ?? 'Update failed.', 'error'); }
        } catch (err) { showMsg(err.message, 'error'); }
    }

    // ══════════════════════════════════════════════════════════════════════
    // LOAD EXISTING QUOTATION
    // ══════════════════════════════════════════════════════════════════════

    async function loadQuotation(quotationId) {
        const q = await api(`/api/cpm/quotes/${quotationId}`);

        state.quoteId = q.quoteId ?? q.QuoteId ?? 0;
        state.quotationId = q.quotationId ?? q.QuotationId ?? quotationId;
        // Preserve original header creation date for the Update payload (@CPM_Cdate)
        state.cpmCdate = q.cpmCdate ?? q.CpmCdate ?? null;

        // ── FIX (Edit): Entity dropdown has no "entityId" in the saved DTO.
        // The DB stores Entity_Name (option text) and Entity_Code (csv of company IDs).
        // Restore: find the option whose visible text matches q.entityName → set .value,
        // then fire the same path as ensureCompaniesLoaded so companies populate.
        const savedEntityName = (q.entityName ?? q.EntityName ?? '').trim();
        const savedEntityCode = String(q.entityCode ?? q.EntityCode ?? '').trim();

        if (savedEntityName) {
            const entitySel = $('entity');
            // Match option text to saved entity name (case-insensitive trim)
            const matchedOpt = Array.from(entitySel.options)
                .find(o => o.text.trim().toLowerCase() === savedEntityName.toLowerCase());
            if (matchedOpt) {
                entitySel.value = matchedOpt.value;
                state.entityId = Number(matchedOpt.value) || 0;
                state.entityName = matchedOpt.text.trim();
            }
        }

        // Load companies for the restored entity, then restore selected IDs from entityCode
        if (state.entityId > 0) {
            try {
                state.companies = await loadCompaniesForEntity(state.entityId);
                state.companiesLoadedForEntity = state.entityId;
            } catch { /* ignore — chips will be empty but won't throw */ }
        }

        // entityCode = "id1,id2,..." (the same csv written on save)
        if (savedEntityCode) {
            const ids = savedEntityCode.split(',')
                .map(s => Number(s.trim()))
                .filter(n => n > 0);
            if (ids.length > 0) {
                // Accept all saved IDs; if companies list is populated filter to valid ones,
                // otherwise keep the IDs so the insured name can still be displayed from the
                // insuredName field directly.
                state.selectedCompanyIds = state.companies.length > 0
                    ? ids.filter(id => state.companies.some(c => Number(c.id ?? c.Id) === id))
                    : ids;
            }
        }
        refreshSavedCompanyNames(); renderCompanyChips();

        // Null-safe assignments — every element access uses ?. so a missing
        // element never throws "Cannot set properties of null (setting 'value')".
        const setVal = (id, v) => { const el = $(id); if (el) el.value = v ?? ''; };
        setVal('insuredName', q.clientName ?? q.ClientName ?? '');
        setVal('clientAddress', q.clientAddress ?? q.ClientAddress ?? '');
        setVal('mobileNo', q.mobileNo ?? q.MobileNo ?? '');
        setVal('emailId', q.emailId ?? q.EmailId ?? '');
        setVal('inceptionDate', dateVal(q.inceptionDate ?? q.InceptionDate));
        setVal('expiryDate', dateVal(q.expiryDate ?? q.ExpiryDate));
        setVal('shortPeriod', q.shortPeriodInsurance ?? q.ShortPeriodInsurance ?? '0');
        setVal('insuranceCompany', q.insuranceCompanyId ?? q.InsuranceCompanyId ?? '');
        setVal('odDiscount', q.discountPercent ?? q.DiscountPercent ?? 0);

        const stateId = q.stateId ?? q.StateId ?? 0;
        const districtId = q.districtId ?? q.DistrictId ?? 0;
        if (stateId) {
            await loadDistricts(stateId);
            $('ddlState').value = stateId;
            $('ddlDistrict').value = districtId;
            await loadZoneRates();
        }

        setDynamicValues('hypothicationList', q.hypothication ?? q.Hypothication ?? []);
        setDynamicValues('additionalInsuredList', q.additionalInsured ?? q.AdditionalInsured ?? []);

        state.riskRows = q.riskRows ?? q.RiskRows ?? [];
        renderRiskTable(state.riskRows);

        // ── FIX (Edit): restore saved add-on covers (checked + Sum Insured + discount flag) ──
        const savedAddons = q.addons ?? q.Addons ?? [];
        savedAddons.forEach(sa => {
            const id = String(sa.addonId ?? sa.AddonId ?? '');
            if (!id) return;
            const chk = $('addonTableBody').querySelector(`.addon-chk[data-id="${id}"]`);
            if (!chk) return;
            const amtInput = $('addonTableBody').querySelector(`.cpm-addon-amount[data-id="${id}"]`);
            const discChk = $('addonTableBody').querySelector(`.addon-disc[data-id="${id}"]`);
            if (amtInput) amtInput.value = sa.amount ?? sa.Amount ?? 0;
            chk.checked = true;
            if (discChk) discChk.checked = !!(sa.discStatus ?? sa.DiscStatus);
        });
        if (savedAddons.length) recalculate();

        $('chkEarthquake').checked = !!(q.earthquakeIsDisc ?? q.EarthquakeIsDisc);
        $('chkStfi').checked = !!(q.stfiIsDisc ?? q.StfiIsDisc);
        $('chkFloter').checked = !!(q.floterIsDisc ?? q.FloterIsDisc);

        const clauseSet = new Set(String(q.clauses ?? q.Clauses ?? '').split(',').map(s => s.trim()).filter(Boolean));
        $('clausesList').querySelectorAll('input[type="checkbox"]')
            .forEach(cb => { cb.checked = clauseSet.has(cb.value); });

        const excessSet = new Set(String(q.excessIds ?? q.ExcessIds ?? '').split(',').map(s => s.trim()).filter(Boolean));
        $('excessList').querySelectorAll('input[type="checkbox"]')
            .forEach(cb => { cb.checked = excessSet.has(cb.value); });

        // ── FIX (Edit): Restore previously uploaded annexure so it shows in Edit mode ──
        const savedFileName = q.annexureFileName ?? q.AnnexureFileName ?? '';
        const savedFilePath = q.annexurePath ?? q.AnnexurePath ?? '';
        const savedFileType = q.annexureFileType ?? q.AnnexureFileType ?? '';
        if (savedFileName) {
            state.uploadedAnnexure = {
                fileName: savedFileName,
                fileType: savedFileType,
                uploadDate: q.annexureUploadDate ?? q.AnnexureUploadDate ?? null,
                existingPath: savedFilePath,  // keep so update payload can preserve it
            };
            const st = $('annexureStatus');
            if (st) {
                // Show file name; if a path exists make it a download link
                const linkHtml = savedFilePath
                    ? `<a href="${escHtml(savedFilePath)}" target="_blank" rel="noopener"
                           style="color:#1d4ed8;text-decoration:underline">${escHtml(savedFileName)}</a>`
                    : `<span>${escHtml(savedFileName)}</span>`;
                st.innerHTML = `📎 Existing file: ${linkHtml}
                    <span style="color:#6b7280;font-size:0.85em;margin-left:6px">
                        (choose a new file above to replace it)</span>`;
                st.hidden = false;
            }
        }

        // ── FIX (Edit): Restore claim records – match rows by year STRING not by
        // positional index. The DB may have only the years the user actually filled in,
        // so indexing by [yi] would map the wrong amounts to the wrong year column.
        const apiClaims = q.claimRecords ?? q.ClaimRecords ?? [];
        if (apiClaims.length > 0) {
            state.claimRecords = apiClaims.map(rec => {
                // Build a lookup: yearString → row data
                const dbRows = rec.rows ?? rec.Rows ?? [];
                const byYear = {};
                dbRows.forEach(r => {
                    const yr = r.year ?? r.Year ?? '';
                    if (yr) byYear[yr] = r;
                });

                return {
                    companyName: rec.companyName ?? rec.CompanyName ?? '',
                    lineOfBusiness: rec.lineOfBusiness ?? rec.LineOfBusiness ?? '',
                    rows: CLAIM_YEARS.map(yr => {
                        // Use the saved row for this year, or empty defaults if not saved
                        const r = byYear[yr] ?? {};
                        const prem = parseFloat(r.premBefGst ?? r.PremBefGst ?? 0) || 0;
                        const paid = parseFloat(r.claimsPaid ?? r.ClaimsPaid ?? 0) || 0;
                        const outstanding = Math.max(0, prem - paid);
                        const incurred = paid + outstanding;
                        return {
                            year: yr,
                            premBefGst: prem,
                            claimsPaid: paid,
                            outstanding: outstanding,
                            incurred: incurred,
                            claimsRatio: prem > 0
                                ? parseFloat((incurred / prem * 100).toFixed(2))
                                : null,
                            remarks: r.remarks ?? r.Remarks ?? '',
                        };
                    }),
                };
            });
            // Auto-expand the Claims accordion so restored data is visible
            const claimBody = $('claimCollapseBody');
            const claimBtn = $('claimCollapseBtn');
            const claimArrow = $('claimCollapseArrow');
            if (claimBody && claimBody.hidden) {
                claimBody.hidden = false;
                if (claimBtn) claimBtn.setAttribute('aria-expanded', 'true');
                if (claimArrow) claimArrow.textContent = '▼';
            }
            renderClaimSection();
        }

        recalculate();
    }

    // ══════════════════════════════════════════════════════════════════════
    // EVENT BINDINGS
    // ══════════════════════════════════════════════════════════════════════

    function bindEvents() {
        $('entity').addEventListener('change', onEntityChanged);

        $('companyControl').addEventListener('click', e => {
            if (e.target.closest('.cpm-chip button')) return;
            void openCompanyOptions();
            $('companySearch').focus();
        });
        $('companySearch').addEventListener('input', renderCompanyOptions);
        $('companySearch').addEventListener('focus', () => void openCompanyOptions());
        $('companySearch').addEventListener('keydown', e => {
            if (e.key === 'Escape') { closeCompanyOptions(); $('companySearch').blur(); }
        });

        document.addEventListener('click', e => {
            if (!e.target.closest('.cpm-ms-wrapper')) closeCompanyOptions();
        });

        $('addHypothication').addEventListener('click', () => addDynamicRow('hypothicationList', 'Enter hypothication…'));
        $('addAdditionalInsured').addEventListener('click', () => addDynamicRow('additionalInsuredList', 'Enter insured name…'));

        // ── Claim section: accordion toggle + add record ─────────────────
        // The header is now a <button>, so Enter/Space work automatically.
        const claimBtn = $('claimCollapseBtn');
        const claimBody = $('claimCollapseBody');
        const claimArrow = $('claimCollapseArrow');

        function toggleClaimCollapse() {
            const isNowHidden = !claimBody.hidden;
            claimBody.hidden = isNowHidden;
            claimBtn.setAttribute('aria-expanded', String(!isNowHidden));
            claimArrow.textContent = isNowHidden ? '▶' : '▼';
        }
        claimBtn.addEventListener('click', toggleClaimCollapse);

        $('btnAddClaim').addEventListener('click', () => {
            state.claimRecords.push({
                companyName: '',
                lineOfBusiness: '',
                rows: CLAIM_YEARS.map(yr => ({
                    year: yr, premBefGst: 0, claimsPaid: 0, outstanding: 0, incurred: 0, claimsRatio: null, remarks: ''
                })),
            });
            renderClaimSection();
            // Auto-expand if still collapsed
            if (claimBody.hidden) toggleClaimCollapse();
        });

        $('inceptionDate').addEventListener('change', () => {
            const d = new Date($('inceptionDate').value);
            if (isNaN(d)) return;
            const exp = new Date(d);
            exp.setFullYear(exp.getFullYear() + 1);
            exp.setDate(exp.getDate() - 1);
            $('expiryDate').value = exp.toISOString().slice(0, 10);
            loadZoneRates();
        });

        $('ddlState').addEventListener('change', () => loadDistricts($('ddlState').value));
        $('ddlDistrict').addEventListener('change', loadZoneRates);

        $('odDiscount').addEventListener('input', () => {
            const v = parseFloat($('odDiscount').value);
            if (isNaN(v) || v < 0 || v > 100) {
                $('odDiscount').classList.add('invalid');
                showMsg('Discount must be between 0 and 100.', 'error');
                $('odDiscount').value = Math.min(100, Math.max(0, v || 0));
                $('odDiscount').classList.remove('invalid');
            }
            recalculate();
        });

        // ── Issue 1 FIX: `on` helper must be declared before first use ──────
        // Previously it was defined ~165 lines later (near btnSave), causing
        // "Cannot access 'on' before initialization" at the mobile/email block.
        const on = (id, ev, fn) => { const el = $(id); if (el) el.addEventListener(ev, fn); };

        // ── Inline blur validation for mobile & email ─────────────────────
        on('mobileNo', 'blur', () => {
            const v = parseTxt('mobileNo');
            if (v) markField('mobileNo', MOBILE_RE.test(v), 'Enter a valid 10-digit mobile number (starts with 6–9).');
            else markField('mobileNo', true, '');
        });
        on('mobileNo', 'input', () => {
            // Strip non-digits while typing
            const el = $('mobileNo');
            if (el) el.value = el.value.replace(/\D/g, '').slice(0, 10);
        });
        on('emailId', 'blur', () => {
            const v = parseTxt('emailId');
            if (v) markField('emailId', EMAIL_RE.test(v), 'Enter a valid email address.');
            else markField('emailId', true, '');
        });

        // ── FIX 6 — EQ / STFI / Floater checkboxes: validation only, no scroll ──
        $('chkEarthquake').addEventListener('change', () => {
            const chk = $('chkEarthquake');
            if (!chk.checked) { recalculate(); return; }
            if (!state.riskRows.length) {
                chk.checked = false;
                showMsg('Please upload the risk template before selecting Earthquake cover.', 'error');
                return;
            }
            if (!state.zone) {
                chk.checked = false;
                showMsg('Please select State and District to determine the Zone before enabling Earthquake cover.', 'error');
                return;
            }
            if (!state.eqRate) {
                chk.checked = false;
                showMsg(`No Earthquake rate found for Zone "${state.zone}". Cover cannot be applied.`, 'error');
                return;
            }
            recalculate();
        });

        $('chkStfi').addEventListener('change', () => {
            const chk = $('chkStfi');
            if (!chk.checked) { recalculate(); return; }
            if (!state.riskRows.length) {
                chk.checked = false;
                showMsg('Please upload the risk template before selecting STFI cover.', 'error');
                return;
            }
            if (!state.stfiRate) {
                chk.checked = false;
                showMsg('No STFI rate is configured. Cover cannot be applied.', 'error');
                return;
            }
            recalculate();
        });

        $('chkFloter').addEventListener('change', () => {
            const chk = $('chkFloter');
            if (!chk.checked) { recalculate(); return; }
            if (!state.riskRows.length) {
                chk.checked = false;
                showMsg('Please upload the risk template before enabling the Floater.', 'error');
                return;
            }
            recalculate();
        });

        // ── FIX 4 — Template download ──────────────────────────────────────
        // apiFetch now always sends Authorization header (see updated helper above).
        // Added: button disabled + loading text while fetch is in progress,
        //        explicit 401 message, and content-type validation of the response.
        $('btnDownloadTemplate').addEventListener('click', async () => {
            const btn = $('btnDownloadTemplate');
            const originalText = btn.textContent;
            btn.disabled = true;
            btn.textContent = 'Downloading…';
            try {
                const token = getToken();
                if (!token) {
                    showMsg('Login token missing. Please log in again.', 'error');
                    return;
                }

                const res = await apiFetch('/api/cpm/template');

                if (res.status === 401) {
                    showMsg('Session expired. Please log in again.', 'error');
                    return;
                }
                if (!res.ok) {
                    const body = await res.json().catch(() => null);
                    showMsg(body?.message ?? `Template download failed (${res.status}).`, 'error');
                    return;
                }

                // Validate that the server actually returned an Excel file
                const contentType = res.headers.get('Content-Type') || '';
                if (!contentType.includes('spreadsheet') && !contentType.includes('excel') && !contentType.includes('octet')) {
                    // Server may have returned an error page or empty body
                    const text = await res.text();
                    showMsg(`Unexpected response from server: ${text.slice(0, 120)}`, 'error');
                    return;
                }

                const blob = await res.blob();
                if (blob.size === 0) {
                    showMsg('The server returned an empty template. Check that risk descriptions exist in the database.', 'error');
                    return;
                }

                const url = URL.createObjectURL(blob);
                const a = Object.assign(document.createElement('a'), {
                    href: url, download: 'CPM_Rate_Template.xlsx'
                });
                document.body.appendChild(a);
                a.click();
                a.remove();
                URL.revokeObjectURL(url);
                showMsg('Template downloaded successfully.', 'success');
            } catch (err) {
                showMsg('Template download failed: ' + err.message, 'error');
            } finally {
                btn.disabled = false;
                btn.textContent = originalText;
            }
        });

        // Risk upload — Issue 2: show loader while uploading to prevent double-click
        $('btnUploadRisks').addEventListener('click', async () => {
            const fileInput = $('riskFile');
            if (!fileInput.files.length) { showMsg('Please select an Excel file first.', 'error'); return; }

            const btn = $('btnUploadRisks');
            const originalHtml = btn.innerHTML;
            btn.disabled = true;
            btn.innerHTML = '<span class="cpm-spinner"></span> Uploading…';

            const fd = new FormData();
            fd.append('file', fileInput.files[0]);
            try {
                const res = await apiFetch('/api/cpm/upload-risks', { method: 'POST', body: fd });
                const d = await res.json().catch(() => null);
                if (!res.ok) { showMsg(d?.message ?? 'Upload failed.', 'error'); return; }
                state.riskRows = d.rows ?? [];
                renderRiskTable(state.riskRows);
                recalculate();
                showMsg(`Loaded ${state.riskRows.length} row(s). Subtotal: ₹${fmt(d.subtotal ?? 0)}`, 'success');
            } catch (err) {
                showMsg('Upload error: ' + err.message, 'error');
            } finally {
                // Always restore button regardless of success/failure
                btn.disabled = false;
                btn.innerHTML = originalHtml;
            }
        });

        // Annexure
        // Upload the expiry-policy file to the server right away so its path is saved
        // with the quotation and it can be downloaded later.
        $('annexureFile').addEventListener('change', async () => {
            const f = $('annexureFile').files[0];
            if (!f) return;
            const st = $('annexureStatus');
            st.textContent = `Uploading ${f.name}…`;
            st.hidden = false;
            try {
                const fd = new FormData();
                fd.append('file', f);
                const res = await apiFetch('/api/cpm/annexure', { method: 'POST', body: fd });
                const d = await res.json().catch(() => null);
                if (!res.ok || !d?.path) throw new Error(d?.message ?? 'Upload failed.');
                state.uploadedAnnexure = { fileName: d.fileName, fileType: d.fileType, uploadDate: new Date(), path: d.path };
                st.innerHTML = `📎 Attached: <a href="${escHtml(d.path)}" target="_blank" rel="noopener"
                    style="color:#1d4ed8;text-decoration:underline">${escHtml(d.fileName)}</a>`;
            } catch (err) {
                $('annexureFile').value = '';
                st.textContent = '';
                st.hidden = true;
                showMsg('Expiry policy upload failed: ' + err.message, 'error');
            }
        });

        // Save / Update / Reset  — all null-guarded (uses `on` declared above)
        on('btnSave', 'click', saveQuotation);
        on('btnUpdate', 'click', updateQuotation);
        on('btnCancelQuotation', 'click', () => { window.location.href = '/Default.html'; });

        on('btnGenerateSlip', 'click', async () => {
            if (!state.quotationId || !state.quoteId) { showMsg('Please save a quotation first.', 'error'); return; }
            // Open the Generate Slip page; it marks the slip as generated when it loads.
            location.href = '/CPM/cpm-generate-slip.html?' + new URLSearchParams({
                Info: '13', quoteId: state.quoteId, quotationId: state.quotationId
            });
        });

        on('btnPlacementSlip', 'click', async () => {
            if (!state.quotationId) { showMsg('Please save a quotation first.', 'error'); return; }
            try {
                await api(`/api/cpm/quotation/${state.quotationId}/mark-placement-generated`, { method: 'POST' });
                showMsg('Placement Slip recorded successfully.', 'success');
            } catch (err) { showMsg('Placement Slip failed: ' + err.message, 'error'); }
        });
    }

})();