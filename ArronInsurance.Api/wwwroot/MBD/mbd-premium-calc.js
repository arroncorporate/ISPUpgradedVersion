/**
 * wwwroot/MBD/mbd-premium-calc.js
 *
 * MBD (Machinery Breakdown) premium calculator — replaces MBD/MBD.aspx.
 * Implementation pattern, client-information flow, insurance-company dropdown and
 * Excel template flow are the same as /CPM/mbd-premium-calc.js.
 * Premium formulas are the old MBD.aspx.cs ones (server recomputes them on save):
 *   description premium = round(Value × Rate / 100)
 *   add-on premium      = round(Amount × AddonRate / 100)
 *   total               = round(descriptions + add-ons)
 *   discount            = total × disc% / 100
 *   net                 = total − discount
 *   GST                 = net × GST% / 100
 *   payable             = net + GST
 * Rounding is banker's rounding (half to even) to match C# Math.Round in the old page.
 *
 * API route map:
 *  Entity list        → /api/master/entity/listed-entities   (same as CPM)
 *  Company codes      → /api/common/entities/:id/companies   (same as CPM)
 *  Insurance co.      → /api/common/insurance-companies      (same as CPM)
 *  Add-ons            → /api/mbd/lookups/addons
 *  GST %              → /api/mbd/lookups/service-tax
 *  Descriptions       → /api/mbd/lookups/descriptions
 *  Excel file         → /api/mbd/description-file (stored on save / update)
 *  Excel row import   → /api/mbd/upload-descriptions
 *  Load / Save / Upd  → /api/mbd/quotes/:id · POST /api/mbd/quotation · PUT /api/mbd/quotation
 */
(function () {
    'use strict';

    const $ = id => document.getElementById(id);

    // Same exclusion list as CPM / SAT
    const excludedInsurerWords = ['life', 'adani', 'health', 'uiic', 'hdfc general', 'testing company'];

    const state = {
        loginId: sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || '',
        loginName: sessionStorage.getItem('loginName') || sessionStorage.getItem('welcomeUser') || '',
        productId: (function () {
            const p = new URLSearchParams(location.search);
            const v = parseInt(p.get('Info') || p.get('productId') || '0', 10);
            return v > 0 ? v : 10;   // 10 = MBD
        }()),

        // Company picker (same as CPM)
        entityId: 0,
        entityName: '',
        companies: [],
        companiesLoading: false,
        companiesLoadedForEntity: null,
        companyRequestId: 0,
        selectedCompanyIds: [],
        savedCompanyNames: [],

        quoteId: 0,
        quotationId: 0,
        quoteNumber: '',

        riskRows: [],
        descriptions: [],
        descriptionFile: null,    // { path, fileName } — stored Excel file
        addons: [],
        gstRate: 18,

        uploadedAnnexure: null,   // { path, fileName } — new upload or the stored file
        claimRecords: [],         // [{ companyName, lineOfBusiness, rows: [...] }] — same as CPM
    };

    // ── Auth (same as CPM) ────────────────────────────────────────────────
    function getToken() {
        return sessionStorage.getItem('authToken')
            || localStorage.getItem('authToken')
            || sessionStorage.getItem('token')
            || localStorage.getItem('token')
            || '';
    }

    function authHeaders(extra) {
        const token = getToken();
        const loc = sessionStorage.getItem('LocationID') || sessionStorage.getItem('TempLocation') || '';
        return {
            'X-Login-Id': state.loginId,
            'X-Login-Name': state.loginName,
            ...(loc ? { 'X-Location-Id': loc } : {}),
            ...(token ? { 'Authorization': `Bearer ${token}` } : {}),
            ...(extra || {}),
        };
    }

    async function api(url, options) {
        if (!getToken()) throw new Error('Login token missing. Please log in again.');
        const response = await fetch(url, { ...options, headers: authHeaders(options?.headers) });
        const body = await response.json().catch(() => null);
        if (!response.ok) {
            let msg = body?.message || body?.title || `Request failed (${response.status}).`;
            if (body?.errors) {
                msg = Object.entries(body.errors).map(([f, m]) => `${f}: ${m.join(', ')}`).join(' | ') || msg;
            }
            throw new Error(msg);
        }
        return body;
    }

    function apiFetch(url, options) {
        if (!getToken()) throw new Error('Login token missing. Please log in again.');
        return fetch(url, { ...options, headers: authHeaders(options?.headers) });
    }

    // ── Helpers ───────────────────────────────────────────────────────────
    /** C# Math.Round(decimal, 0) — round half to even. */
    function round0(x) {
        const n = Number(x) || 0;
        const f = Math.floor(n);
        const diff = n - f;
        if (Math.abs(diff - 0.5) < 1e-9) return f % 2 === 0 ? f : f + 1;
        return Math.round(n);
    }
    function fmt(n) { return round0(n).toLocaleString('en-IN'); }
    function parseNum(id) { return parseFloat($(id)?.value ?? '0') || 0; }
    function parseTxt(id) { return $(id)?.value?.trim() ?? ''; }
    function dateVal(v) { return v ? String(v).slice(0, 10) : ''; }
    function escHtml(s) {
        return String(s ?? '').replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');
    }

    /**
     * Success / error popup (SweetAlert2 — same look as the Surety Bond / CGL pages).
     * Falls back to window.alert if the library could not be loaded.
     */
    function showMsg(text, type = 'info') {
        const icon = type === 'success' ? 'success' : type === 'error' ? 'error' : 'info';
        const title = icon === 'success' ? 'Success' : icon === 'error' ? 'Error' : 'Information';
        if (window.Swal) {
            // Multi-line messages (validation lists) are shown one per line.
            const lines = String(text ?? '').split('\n');
            return lines.length > 1
                ? window.Swal.fire({ icon, title, html: lines.map(escHtml).join('<br>') })
                : window.Swal.fire({ icon, title, text });
        }
        window.alert(`${title}: ${text}`);
        return Promise.resolve();
    }

    // ══════════════════════════════════════════════════════════════════════
    // INIT
    // ══════════════════════════════════════════════════════════════════════
    document.addEventListener('DOMContentLoaded', async () => {
        const welcome = $('welcomeUser');
        if (welcome) welcome.textContent = state.loginName ? `Welcome, ${state.loginName}` : 'Welcome';

        $('logoutBtn')?.addEventListener('click', () => {
            sessionStorage.clear();
            localStorage.removeItem('authToken');
            localStorage.removeItem('token');
            window.location.replace('/AdminLogin.html');
        });

        try {
            await Promise.all([loadEntities(), loadInsuranceCompanies(), loadAddons(), loadDescriptions()]);
        } catch (err) {
            showMsg(err.message, 'error');
        }

        const qnId = parseInt(new URLSearchParams(location.search).get('quotationId') || '0', 10);
        if (qnId > 0) {
            await loadQuotation(qnId).catch(err => showMsg(err.message, 'error'));
            $('btnSave').hidden = true;
            $('btnUpdate').hidden = false;
        }

        bindEvents();
        renderRiskTable();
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
                    unique.set(key, { id: c.pkCompanyId ?? c.PkCompanyId ?? c.companyId ?? c.id, name });
                }
            });

        const sel = $('insuranceCompany');
        sel.replaceChildren(new Option('Select', ''));
        [...unique.values()]
            .sort((a, b) => a.name.localeCompare(b.name))
            .forEach(c => sel.add(new Option(c.name, c.id)));
    }

    async function loadAddons() {
        const result = await api('/api/mbd/lookups/addons');
        state.addons = Array.isArray(result) ? result : (result?.data || []);
        renderAddonTable();
    }

    /** Static first option of the Risk Description list (not in the master table); its rate is 0. */
    const ATTACHED_LIST = 'As per attached list';
    const isAttachedList = name => String(name ?? '').trim().toLowerCase() === ATTACHED_LIST.toLowerCase();

    /** Master descriptions are offered as suggestions; picking one fills its rate. */
    async function loadDescriptions() {
        const result = await api('/api/mbd/lookups/descriptions');
        const master = Array.isArray(result) ? result : (result?.data || []);
        state.descriptions = [{ id: 0, description: ATTACHED_LIST, rate: 0, riskCode: '' },
            ...master.filter(d => !isAttachedList(d.description ?? d.Description))];
        $('descriptionOptions').replaceChildren(...state.descriptions.map(d => new Option(d.description ?? d.Description ?? '')));
    }

    async function loadServiceTax() {
        const inc = $('inceptionDate').value;
        if (!inc) return;
        try {
            const d = await api(`/api/mbd/lookups/service-tax?inceptionDate=${encodeURIComponent(inc)}`);
            state.gstRate = +(d.serviceTaxRate ?? d.ServiceTaxRate ?? 18);
        } catch (err) {
            console.warn('Service-tax fetch failed:', err.message);
        }
        recalculate();
    }

    // ══════════════════════════════════════════════════════════════════════
    // COMPANY PICKER (identical to CPM)
    // ══════════════════════════════════════════════════════════════════════

    function onEntityChanged() {
        ++state.companyRequestId;
        closeCompanyOptions();
        state.entityId = Number($('entity').value || 0);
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

        const addMsg = (text, cls = 'mbd-ms-empty') => {
            const div = document.createElement('div');
            div.className = cls;
            div.textContent = text;
            container.appendChild(div);
        };

        if (state.companiesLoading) { addMsg('Loading companies…', 'mbd-ms-loading'); return; }
        if (!state.entityId) { addMsg('Select an entity first.'); return; }

        const available = state.companies.filter(c => {
            const name = c.entityName ?? c.EntityName ?? '';
            const code = c.coCode ?? c.CoCode ?? '';
            return `${name} ${code}`.toLowerCase().includes(filter);
        });

        if (!available.length) {
            addMsg(state.companiesLoadedForEntity === state.entityId ? 'No matching companies.' : 'Open to load companies.');
            return;
        }

        available.forEach(c => {
            const id = Number(c.id ?? c.Id);
            const name = c.entityName ?? c.EntityName ?? '';
            const code = c.coCode ?? c.CoCode ?? '';
            const selected = state.selectedCompanyIds.includes(id);

            const opt = document.createElement('div');
            opt.className = 'mbd-ms-opt';
            opt.setAttribute('role', 'option');
            opt.setAttribute('aria-selected', String(selected));
            opt.innerHTML = `
                <span class="mbd-ms-opt-check">${selected ? '✓' : ''}</span>
                <span>${escHtml(name)} <span style="color:#6b7280">(${escHtml(code)})</span></span>`;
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
            chip.className = 'mbd-ms-chip';
            chip.title = name;
            const label = document.createElement('span');
            label.className = 'mbd-ms-chip-label';
            label.textContent = code ? `${name} (${code})` : name;
            const btn = document.createElement('button');
            btn.type = 'button';
            btn.className = 'mbd-ms-chip-remove';
            btn.setAttribute('aria-label', `Remove ${name}`);
            btn.textContent = '×';
            btn.addEventListener('click', e => { e.stopPropagation(); toggleCompany(id); });
            chip.append(label, btn);
            chips.appendChild(chip);
        });
    }

    // ══════════════════════════════════════════════════════════════════════
    // DYNAMIC ROWS (hypothecation)
    // ══════════════════════════════════════════════════════════════════════

    function addDynamicRow(containerId, placeholder, value = '') {
        const row = document.createElement('div');
        row.className = 'mbd-dynamic-row';
        const inp = document.createElement('input');
        inp.className = 'mbd-input';
        inp.placeholder = placeholder;
        inp.value = value;
        const btn = document.createElement('button');
        btn.type = 'button';
        btn.className = 'mbd-btn-remove';
        btn.textContent = '×';
        btn.addEventListener('click', () => row.remove());
        row.append(inp, btn);
        $(containerId).appendChild(row);
    }

    function getDynamicValues(containerId) {
        return [...$(containerId).querySelectorAll('input')].map(i => i.value.trim()).filter(Boolean);
    }

    // ══════════════════════════════════════════════════════════════════════
    // DESCRIPTION TABLE
    // ══════════════════════════════════════════════════════════════════════

    function round3(x) { return Math.round((Number(x) || 0) * 1000) / 1000; }

    function normaliseRow(r, idx) {
        const si = round0(+(r.sumInsured ?? r.SumInsured ?? 0));
        const rate = round3(r.rate ?? r.Rate);
        return {
            srNo: idx + 1,
            descriptionId: +(r.descriptionId ?? r.DescriptionId ?? 0),
            description: r.description ?? r.Description ?? '',
            details: r.details ?? r.Details ?? '',
            sumInsured: si,
            riskCode: String(r.riskCode ?? r.RiskCode ?? ''),
            rate,
            premium: round0(si * rate / 100),
        };
    }

    function renderRiskTable() {
        state.riskRows = state.riskRows.map(normaliseRow);
        const tbody = $('riskTableBody');
        tbody.replaceChildren();

        if (!state.riskRows.length) {
            tbody.innerHTML = '<tr><td colspan="7" style="color:#9ca3af">No rows yet. Click "+ Add Row".</td></tr>';
        }

        state.riskRows.forEach((row, idx) => {
            const tr = document.createElement('tr');
            tr.innerHTML = `
                <td class="mbd-num">${row.srNo}</td>
                <td><input type="text" class="mbd-input" data-field="description" list="descriptionOptions"
                        value="${escHtml(row.description)}" placeholder="Description" aria-label="Description"></td>
                <td><input type="text" class="mbd-input" data-field="details"
                        value="${escHtml(row.details)}" placeholder="Details" aria-label="Details"></td>
                <td><input type="number" class="mbd-input" data-field="sumInsured"
                        value="${row.sumInsured || ''}" min="0" step="1" placeholder="0" aria-label="Sum Insured"></td>
                <td><input type="number" class="mbd-input" data-field="rate"
                        value="${row.rate || (isAttachedList(row.description) ? 0 : '')}" min="0" max="100" step="0.001" placeholder="0.000" aria-label="Rate"></td>
                <td class="mbd-num risk-prem-cell">${fmt(row.premium)}</td>
                <td><button type="button" class="mbd-btn-remove" aria-label="Remove row">×</button></td>`;
            tbody.appendChild(tr);

            tr.querySelectorAll('input').forEach(inp => {
                inp.addEventListener('input', () => {
                    const field = inp.dataset.field;
                    if (field === 'details') { row.details = inp.value; return; }
                    if (field === 'description') {
                        row.description = inp.value;
                        const name = inp.value.trim().toLowerCase();
                        const match = state.descriptions.find(d => String(d.description ?? d.Description).trim().toLowerCase() === name);
                        row.descriptionId = match ? Number(match.id ?? match.Id) : 0;
                        row.riskCode = match ? String(match.riskCode ?? match.RiskCode ?? '') : '';
                        if (match) {
                            row.rate = round3(match.rate ?? match.Rate);
                            tr.querySelector('[data-field="rate"]').value = row.rate || (isAttachedList(row.description) ? 0 : '');
                        }
                    } else if (field === 'sumInsured') {
                        row.sumInsured = round0(parseFloat(inp.value) || 0);
                    } else {
                        row.rate = round3(inp.value);
                    }
                    row.premium = round0(row.sumInsured * row.rate / 100);
                    tr.querySelector('.risk-prem-cell').textContent = fmt(row.premium);
                    updateSubtotals();
                    recalculate();
                });
            });

            tr.querySelector('.mbd-btn-remove').addEventListener('click', () => {
                state.riskRows.splice(idx, 1);
                renderRiskTable();
            });
        });

        updateSubtotals();
        recalculate();
    }

    function addRiskRow() {
        state.riskRows.push({});
        renderRiskTable();
        $('riskTableBody').querySelector('tr:last-child [data-field="description"]').focus();
    }

    // ── Excel preview (read-only, same library as Office Package) ─────────
    const EXCEL_RE = /\.(xlsx|xls|xlsm|xlsb|xltx|xltm)$/i;

    function loadSheetLibrary() {
        if (window.XLSX) return Promise.resolve();
        return new Promise((resolve, reject) => {
            const el = document.createElement('script');
            el.src = 'https://cdn.jsdelivr.net/npm/xlsx@0.18.5/dist/xlsx.full.min.js';
            el.onload = resolve;
            el.onerror = () => { el.remove(); reject(new Error('Preview library could not be loaded. Check the internet connection.')); };
            document.head.appendChild(el);
        });
    }

    async function previewRiskFile() {
        const file = $('riskFile').files[0];
        const stored = state.descriptionFile;
        if (!file && !stored) return;
        const body = $('previewBody');
        $('previewTitle').textContent = file ? file.name : stored.fileName;
        body.textContent = 'Loading preview…';
        $('previewOverlay').hidden = false;
        try {
            await loadSheetLibrary();
            let source = file;
            if (!source) {
                const res = await fetch(stored.path);
                if (!res.ok) throw new Error('The saved file could not be opened.');
                source = await res.blob();
            }
            const wb = window.XLSX.read(await source.arrayBuffer(), { type: 'array' });
            body.innerHTML = wb.SheetNames.map(name => {
                const rows = window.XLSX.utils.sheet_to_json(wb.Sheets[name], { header: 1, defval: '', raw: false });
                return `<h4>${escHtml(name)}</h4><table class="mbd-sheet">${rows.slice(0, 500).map(r => `<tr>${r.map(v => `<td>${escHtml(v)}</td>`).join('')}</tr>`).join('')}</table>`
                    + (rows.length > 500 ? '<p>Showing the first 500 rows.</p>' : '');
            }).join('');
        } catch (err) {
            body.textContent = err.message || 'This file could not be previewed.';
        }
    }

    // ── Excel file: kept on the page, stored when the quotation is saved ──
    function renderRiskFile() {
        const st = $('riskFileStatus');
        const a = state.descriptionFile;
        st.hidden = !a;
        st.innerHTML = a ? `📎 Saved file: <a href="${escHtml(a.path)}" target="_blank" rel="noopener" download="${escHtml(a.fileName)}">${escHtml(a.fileName)}</a>` : '';
        $('btnPreviewRisks').hidden = !a && !$('riskFile').files.length;
    }

    async function storeRiskFile() {
        const file = $('riskFile').files[0];
        if (!file) return;
        const fd = new FormData();
        fd.append('file', file);
        const d = await api('/api/mbd/description-file', { method: 'POST', body: fd });
        state.descriptionFile = { path: d.path, fileName: d.fileName };
        $('riskFile').value = '';
        renderRiskFile();
    }

    /** Fills an empty grid when the sheet has recognisable columns; any other layout is simply attached. */
    async function importRows(file) {
        if (state.riskRows.length) return;
        const fd = new FormData();
        fd.append('file', file);
        try {
            const d = await api('/api/mbd/upload-descriptions', { method: 'POST', body: fd });
            if (!d.rows?.length || state.riskRows.length || $('riskFile').files[0] !== file) return;
            state.riskRows = d.rows;
            renderRiskTable();
        } catch (err) {
            console.warn('Rows not imported from the Excel file:', err.message);
        }
    }

    function closePreview() {
        $('previewOverlay').hidden = true;
        $('previewBody').replaceChildren();
    }
    function updateSubtotals() {
        $('subtotalSumInsured').textContent = fmt(state.riskRows.reduce((s, r) => s + r.sumInsured, 0));
        $('subtotalPremium').textContent = fmt(state.riskRows.reduce((s, r) => s + r.premium, 0));
    }

    // ══════════════════════════════════════════════════════════════════════
    // ADD-ONS
    // ══════════════════════════════════════════════════════════════════════

    function addonRate(a) { return +(a.Rate ?? a.rate ?? 0); }

    function renderAddonTable() {
        const tbody = $('addonTableBody');
        tbody.replaceChildren();

        if (!state.addons.length) {
            tbody.innerHTML = '<tr><td colspan="5" style="color:#9ca3af">No add-ons available.</td></tr>';
            return;
        }

        state.addons.forEach(a => {
            const id = a.MBD_AddonID ?? a.mbD_AddonID ?? a.addonId;
            const name = a.MBD_AddonName ?? a.addonName ?? '';
            const rate = addonRate(a);

            const tr = document.createElement('tr');
            tr.dataset.id = id;
            tr.innerHTML = `
                <td><input type="checkbox" class="addon-chk"></td>
                <td>${escHtml(name)}</td>
                <td class="mbd-num"><input type="number" class="mbd-addon-amount" min="0" step="1" value="0"></td>
                <td class="mbd-num addon-rate">${rate.toFixed(3)}</td>
                <td class="mbd-num addon-prem">0</td>`;
            tbody.appendChild(tr);

            const chk = tr.querySelector('.addon-chk');
            const amt = tr.querySelector('.mbd-addon-amount');

            chk.addEventListener('change', () => {
                if (chk.checked && (parseFloat(amt.value) || 0) <= 0) {
                    chk.checked = false;
                    showMsg(`Please enter Sum Insured for "${name || 'this add-on'}" before selecting it.`, 'error');
                    amt.focus();
                    amt.classList.add('invalid');
                    return;
                }
                if (!chk.checked) amt.value = 0;
                amt.classList.remove('invalid');
                recalculate();
            });

            amt.addEventListener('input', () => {
                amt.classList.remove('invalid');
                if ((parseFloat(amt.value) || 0) <= 0 && chk.checked) chk.checked = false;
                recalculate();
            });
        });
    }

    function getAddonData() {
        return [...$('addonTableBody').querySelectorAll('tr[data-id]')]
            .filter(tr => tr.querySelector('.addon-chk')?.checked)
            .map(tr => {
                const amount = round0(parseFloat(tr.querySelector('.mbd-addon-amount').value) || 0);
                const rate = parseFloat(tr.querySelector('.addon-rate').textContent) || 0;
                return { addonId: Number(tr.dataset.id), amount, rate, premium: round0(amount * rate / 100) };
            });
    }

    // ══════════════════════════════════════════════════════════════════════
    // RECALCULATE — old MBD.aspx.cs calculateNetPremium()
    // ══════════════════════════════════════════════════════════════════════

    function computeTotals() {
        const addons = getAddonData();
        const addonPrem = addons.reduce((s, a) => s + a.premium, 0);
        const descPrem = state.riskRows.reduce((s, r) => s + r.premium, 0);
        const discPct = parseNum('odDiscount');

        const total = round0(addonPrem + descPrem);
        const discAmt = total * discPct / 100;
        const net = total - discAmt;
        const gst = net * state.gstRate / 100;
        const payable = net + gst;

        return { addons, addonPrem, descPrem, discPct, total, discAmt, net, gst, payable };
    }

    function recalculate() {
        const t = computeTotals();

        $('addonTableBody').querySelectorAll('tr[data-id]').forEach(tr => {
            const a = t.addons.find(x => x.addonId === Number(tr.dataset.id));
            tr.querySelector('.addon-prem').textContent = fmt(a ? a.premium : 0);
        });

        $('descPremium').textContent = fmt(t.descPrem);
        $('addonTotal').textContent = fmt(t.addonPrem);
        $('totalPremium').textContent = fmt(t.total);
        $('discountRate').textContent = `${t.discPct}%`;
        $('discountAmount').textContent = fmt(t.discAmt);
        $('netPremium').textContent = fmt(t.net);
        $('gstLabel').textContent = `GST (${state.gstRate}%)`;
        $('gstAmount').textContent = fmt(t.gst);
        $('premiumPayable').textContent = fmt(t.payable);
    }

    // ══════════════════════════════════════════════════════════════════════
    // PAYLOAD / VALIDATION
    // ══════════════════════════════════════════════════════════════════════

    function buildPayload() {
        const t = computeTotals();
        return {
            quoteId: state.quoteId,
            quotationId: state.quotationId,
            productId: state.productId,
            clientName: parseTxt('insuredName'),
            clientAddress: parseTxt('clientAddress'),
            mobileNo: parseTxt('mobileNo'),
            emailId: parseTxt('emailId'),
            entityName: state.entityName,
            entityCode: state.selectedCompanyIds.join(','),
            inceptionDate: parseTxt('inceptionDate'),
            expiryDate: parseTxt('expiryDate'),
            previousPolicyExpiryDate: parseTxt('previousPolicyDate'),
            expiringYearPolicyNo: parseTxt('expiringYearPolicyNo'),
            locationCover: parseTxt('locationCover'),
            shortPeriodInsurance: Number($('shortPeriod').value) || 0,
            insuranceCompanyId: Number($('insuranceCompany').value) || 0,
            excess: parseTxt('excess'),
            hypothecation: getDynamicValues('hypothecationList'),
            coverage: parseTxt('coverage'),
            otherTerms: parseTxt('otherTerms'),
            annexurePath: state.uploadedAnnexure?.path ?? null,
            descriptionFilePath: state.descriptionFile?.path ?? null,
            riskRows: state.riskRows,
            addons: t.addons,
            claimRecords: getClaimRecords(),
            discountPercent: t.discPct,
            serviceTaxRate: state.gstRate,
        };
    }

    const MOBILE_RE = /^[6-9]\d{9}$/;
    const EMAIL_RE = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

    function markField(id, valid, msg) {
        const el = $(id);
        if (!el) return;
        el.classList.toggle('mbd-input-invalid', !valid);
        const hint = $(`${id}Err`);
        if (hint) hint.textContent = valid ? '' : msg;
    }

    function validate() {
        const errors = [];
        if (!state.entityId) errors.push('Please select an Entity.');
        if (!parseTxt('insuredName')) errors.push('Insured Name is required (select company codes).');
        if (!parseTxt('clientAddress')) errors.push('Insured Address is required.');
        if (!parseTxt('inceptionDate')) errors.push('Inception Date is required.');
        if (!parseTxt('expiryDate')) errors.push('Expiry Date is required.');
        if (!Number($('insuranceCompany').value)) errors.push('Please select an Insurance Company.');
        if (!state.riskRows.length) errors.push('Please add or upload at least one description row.');
        if (state.riskRows.some(r => !String(r.description ?? '').trim())) errors.push('Description is required for every row.');
        if (state.riskRows.some(r => !(r.sumInsured > 0))) errors.push('Sum Insured must be greater than 0 for every description row.');
        if (state.riskRows.some(r => !((r.rate > 0 || (r.rate === 0 && isAttachedList(r.description))) && r.rate <= 100))) errors.push('Rate must be greater than 0 and not more than 100 for every description row.');

        state.claimRecords.forEach((rec, i) => {
            if (!rec.companyName) errors.push(`Claim Record #${i + 1}: please select the Company Name.`);
            if (!String(rec.lineOfBusiness ?? '').trim()) errors.push(`Claim Record #${i + 1}: Line of Business is required.`);
        });

        const disc = parseNum('odDiscount');
        if (disc < 0 || disc > 100) errors.push('Discount must be between 0 and 100.');

        const mobile = parseTxt('mobileNo');
        const mobileOk = MOBILE_RE.test(mobile);
        markField('mobileNo', mobileOk, mobile ? 'Enter a valid 10-digit mobile number.' : 'Mobile Number is required.');
        if (!mobileOk) errors.push(mobile ? 'Mobile number must be a valid 10-digit Indian number (starts with 6-9).' : 'Mobile Number is required.');

        const email = parseTxt('emailId');
        const emailOk = EMAIL_RE.test(email);
        markField('emailId', emailOk, email ? 'Enter a valid email address.' : 'Email Address is required.');
        if (!emailOk) errors.push(email ? 'Email address is not valid.' : 'Email Address is required.');

        if (errors.length) { showMsg(errors.join('\n'), 'error'); return false; }
        return true;
    }

    // ══════════════════════════════════════════════════════════════════════
    // CLAIMS DETAILS (same behaviour as CPM)
    //   Outstanding = max(0, Premium − Claims Paid)
    //   Incurred    = Claims Paid + Outstanding
    //   Ratio %     = Incurred / Premium × 100
    // ══════════════════════════════════════════════════════════════════════

    const CLAIM_YEARS = ['2021-2022', '2022-2023', '2023-2024', '2024-2025', '2025-2026'];

    function claimRow(year, src) {
        const prem = parseFloat(src.premBefGst ?? src.PremBefGst ?? 0) || 0;
        const paid = parseFloat(src.claimsPaid ?? src.ClaimsPaid ?? 0) || 0;
        const outstanding = Math.max(0, prem - paid);
        const incurred = paid + outstanding;
        return {
            year,
            premBefGst: prem,
            claimsPaid: paid,
            outstanding,
            incurred,
            claimsRatio: prem > 0 ? parseFloat((incurred / prem * 100).toFixed(2)) : null,
            remarks: src.remarks ?? src.Remarks ?? '',
        };
    }

    function getClaimRecords() {
        return state.claimRecords.map(rec => ({
            companyName: rec.companyName ?? '',
            lineOfBusiness: rec.lineOfBusiness ?? '',
            rows: (rec.rows ?? []).map(r => claimRow(r.year, r)),
        }));
    }

    function setClaimCollapsed(collapsed) {
        $('claimCollapseBody').hidden = collapsed;
        $('claimCollapseBtn').setAttribute('aria-expanded', String(!collapsed));
        $('claimCollapseArrow').textContent = collapsed ? '▶' : '▼';
    }

    function renderClaimSection() {
        const list = $('claimEntriesList');
        list.replaceChildren();
        $('claimEmptyState').hidden = state.claimRecords.length > 0;
        state.claimRecords.forEach((rec, recIdx) => renderClaimEntry(list, rec, recIdx));
    }

    function renderClaimEntry(container, rec, recIdx) {
        const entry = document.createElement('div');
        entry.className = 'mbd-claim-entry';

        // Company Name options = companies picked in Client Information (same as CPM).
        const companyOptions = [...state.savedCompanyNames];
        if (rec.companyName && !companyOptions.includes(rec.companyName)) companyOptions.unshift(rec.companyName);
        const opts = ['<option value="">Select…</option>',
            ...companyOptions.map(n =>
                `<option value="${escHtml(n)}"${n === rec.companyName ? ' selected' : ''}>${escHtml(n)}</option>`)].join('');

        const ro = 'readonly style="background:#f0f9ff"';
        entry.innerHTML = `
            <div class="mbd-claim-entry-header">
                <span class="mbd-claim-entry-title">Claim Record #${recIdx + 1}</span>
                <button type="button" class="mbd-btn-remove mbd-claim-remove" aria-label="Remove">×</button>
            </div>
            <div class="mbd-row" style="margin-bottom:12px;gap:12px">
                <div class="mbd-col-6">
                    <label class="mbd-label">Company Name <span class="mbd-req">*</span></label>
                    <select class="mbd-input mbd-claim-company">${opts}</select>
                </div>
                <div class="mbd-col-6">
                    <label class="mbd-label">Line of Business <span class="mbd-req">*</span></label>
                    <input class="mbd-input mbd-claim-lob" type="text" placeholder="e.g. MBD"
                           value="${escHtml(rec.lineOfBusiness ?? '')}">
                </div>
            </div>
            <div class="mbd-claim-table-wrap">
                <table class="mbd-claim-table">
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
                        ${rec.rows.map((r, yi) => `<tr data-yi="${yi}">
                            <td class="mbd-claim-yr">${r.year}</td>
                            <td><input class="mbd-input" type="number" min="0" step="0.01" data-field="premBefGst" value="${r.premBefGst || 0}"></td>
                            <td><input class="mbd-input" type="number" min="0" step="0.01" data-field="claimsPaid" value="${r.claimsPaid || 0}"></td>
                            <td><input class="mbd-input" type="number" data-field="outstanding" value="${r.outstanding.toFixed(2)}" ${ro}></td>
                            <td><input class="mbd-input" type="number" data-field="incurred" value="${r.incurred.toFixed(2)}" ${ro}></td>
                            <td><input class="mbd-input" type="text" data-field="claimsRatio" value="${r.claimsRatio ?? ''}" ${ro}></td>
                            <td><input class="mbd-input" type="text" data-field="remarks" value="${escHtml(r.remarks)}"></td>
                        </tr>`).join('')}
                    </tbody>
                </table>
            </div>`;

        entry.querySelector('.mbd-claim-company').addEventListener('change', e => { rec.companyName = e.target.value; });
        entry.querySelector('.mbd-claim-lob').addEventListener('input', e => { rec.lineOfBusiness = e.target.value; });

        entry.querySelectorAll('tbody tr').forEach(tr => {
            const yi = Number(tr.dataset.yi);
            tr.addEventListener('input', () => {
                const src = {
                    premBefGst: tr.querySelector('[data-field="premBefGst"]').value,
                    claimsPaid: tr.querySelector('[data-field="claimsPaid"]').value,
                    remarks: tr.querySelector('[data-field="remarks"]').value,
                };
                const r = rec.rows[yi] = claimRow(rec.rows[yi].year, src);
                tr.querySelector('[data-field="outstanding"]').value = r.outstanding.toFixed(2);
                tr.querySelector('[data-field="incurred"]').value = r.incurred.toFixed(2);
                tr.querySelector('[data-field="claimsRatio"]').value = r.claimsRatio ?? '';
            });
        });

        entry.querySelector('.mbd-claim-remove').addEventListener('click', () => {
            state.claimRecords.splice(recIdx, 1);
            renderClaimSection();
        });

        container.appendChild(entry);
    }

    // ══════════════════════════════════════════════════════════════════════
    // EXPIRY POLICY (ANNEXURE) — same flow as CPM
    // ══════════════════════════════════════════════════════════════════════

    function renderAnnexureStatus(prefix) {
        const st = $('annexureStatus');
        const a = state.uploadedAnnexure;
        if (!a) { st.replaceChildren(); st.hidden = true; return; }
        st.innerHTML = `📎 ${escHtml(prefix)}: <a href="${escHtml(a.path)}" target="_blank" rel="noopener"
            style="color:#1d4ed8;text-decoration:underline">${escHtml(a.fileName)}</a>` +
            (prefix === 'Existing file'
                ? ' <span style="color:#6b7280;font-size:0.85em;margin-left:6px">(choose a new file above to replace it)</span>'
                : '');
        st.hidden = false;
    }

    async function uploadAnnexure() {
        const f = $('annexureFile').files[0];
        if (!f) return;
        const st = $('annexureStatus');
        st.textContent = `Uploading ${f.name}…`;
        st.hidden = false;
        const previous = state.uploadedAnnexure;
        try {
            const fd = new FormData();
            fd.append('file', f);
            const res = await apiFetch('/api/mbd/annexure', { method: 'POST', body: fd });
            const d = await res.json().catch(() => null);
            if (!res.ok || !d?.path) throw new Error(d?.message ?? 'Upload failed.');
            state.uploadedAnnexure = { path: d.path, fileName: d.fileName };
            renderAnnexureStatus('Attached');
            showMsg(`Expiry policy "${d.fileName}" uploaded. It will be saved with the quotation.`, 'success');
        } catch (err) {
            $('annexureFile').value = '';
            state.uploadedAnnexure = previous;
            renderAnnexureStatus(previous ? 'Existing file' : '');
            showMsg('Expiry policy upload failed: ' + err.message, 'error');
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    // SAVE / UPDATE / LOAD
    // ══════════════════════════════════════════════════════════════════════

    async function saveQuotation() {
        if (!validate()) return;
        try {
            await storeRiskFile();
            const d = await api('/api/mbd/quotation', {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify(buildPayload()),
            });
            if (!d.success) { showMsg(d.message ?? 'Save failed.', 'error'); return; }
            state.quoteId = d.quoteId;
            state.quotationId = d.quotationId;
            state.quoteNumber = d.quoteNumber ?? '';
            $('btnSave').hidden = true;
            $('btnUpdate').hidden = false;
            const qn = state.quoteNumber ? ` | Quote No: ${state.quoteNumber}` : '';
            showMsg(`Saved successfully${qn}${d.warning ? '\n' + d.warning : ''}`, 'success');
            // Reload so the screen shows exactly what the server stored.
            await loadQuotation(state.quotationId);
        } catch (err) { showMsg(err.message, 'error'); }
    }

    async function updateQuotation() {
        if (!validate()) return;
        try {
            await storeRiskFile();
            const d = await api('/api/mbd/quotation', {
                method: 'PUT',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify(buildPayload()),
            });
            if (!d.success) { showMsg(d.message ?? 'Update failed.', 'error'); return; }
            showMsg(`Updated successfully.${d.warning ? '\n' + d.warning : ''}`, 'success');
            await loadQuotation(state.quotationId);
        } catch (err) { showMsg(err.message, 'error'); }
    }

    async function loadQuotation(quotationId) {
        const q = await api(`/api/mbd/quotes/${quotationId}`);
        const pick = (a, b) => q[a] ?? q[b];

        state.quoteId = pick('quoteId', 'QuoteId') ?? 0;
        state.quotationId = pick('quotationId', 'QuotationId') ?? quotationId;
        state.quoteNumber = pick('quoteNumber', 'QuoteNumber') ?? '';

        // A saved quotation can open its Generate Slip page (old: MBD_print_policy.aspx).
        const slipBtn = $('btnSlip');
        if (slipBtn) {
            slipBtn.disabled = !(state.quoteId > 0 && state.quotationId > 0);
            slipBtn.title = slipBtn.disabled ? 'Save the quotation first' : 'Open the MBD Generate Slip';
        }

        // Entity + company codes (same restore logic as CPM)
        const savedEntityName = String(pick('entityName', 'EntityName') ?? '').trim();
        const savedEntityCode = String(pick('entityCode', 'EntityCode') ?? '').trim();
        if (savedEntityName) {
            const sel = $('entity');
            const opt = [...sel.options].find(o => o.text.trim().toLowerCase() === savedEntityName.toLowerCase());
            if (opt) {
                sel.value = opt.value;
                state.entityId = Number(opt.value) || 0;
                state.entityName = opt.text.trim();
            }
        }
        if (state.entityId > 0) {
            try {
                state.companies = await loadCompaniesForEntity(state.entityId);
                state.companiesLoadedForEntity = state.entityId;
            } catch { /* chips stay empty */ }
        }
        if (savedEntityCode) {
            const ids = savedEntityCode.split(',').map(s => Number(s.trim())).filter(n => n > 0);
            state.selectedCompanyIds = state.companies.length
                ? ids.filter(id => state.companies.some(c => Number(c.id ?? c.Id) === id))
                : ids;
        }
        refreshSavedCompanyNames();
        renderCompanyChips();

        const setVal = (id, v) => { const el = $(id); if (el) el.value = v ?? ''; };
        setVal('insuredName', pick('clientName', 'ClientName'));
        setVal('clientAddress', pick('clientAddress', 'ClientAddress'));
        setVal('mobileNo', pick('mobileNo', 'MobileNo'));
        setVal('emailId', pick('emailId', 'EmailId'));
        setVal('inceptionDate', dateVal(pick('inceptionDate', 'InceptionDate')));
        setVal('expiryDate', dateVal(pick('expiryDate', 'ExpiryDate')));
        setVal('previousPolicyDate', dateVal(pick('previousPolicyExpiryDate', 'PreviousPolicyExpiryDate')));
        setVal('expiringYearPolicyNo', pick('expiringYearPolicyNo', 'ExpiringYearPolicyNo'));
        setVal('locationCover', pick('locationCover', 'LocationCover'));
        setVal('shortPeriod', String(pick('shortPeriodInsurance', 'ShortPeriodInsurance') ?? 0));
        setVal('insuranceCompany', pick('insuranceCompanyId', 'InsuranceCompanyId'));
        // Older quotes have no stored text — keep the page defaults for those.
        const keepDefault = (id, v) => { if (String(v ?? '').trim()) setVal(id, v); };
        keepDefault('excess', pick('excess', 'Excess'));
        keepDefault('coverage', pick('coverage', 'Coverage'));
        setVal('otherTerms', pick('otherTerms', 'OtherTerms'));

        // Expiry policy (annexure)
        const savedPath = pick('annexurePath', 'AnnexurePath');
        state.uploadedAnnexure = savedPath
            ? { path: savedPath, fileName: pick('annexureFileName', 'AnnexureFileName') || 'Expiry policy' }
            : null;
        $('annexureFile').value = '';
        renderAnnexureStatus(state.uploadedAnnexure ? 'Existing file' : '');

        // Excel file
        const filePath = pick('descriptionFilePath', 'DescriptionFilePath');
        state.descriptionFile = filePath
            ? { path: filePath, fileName: pick('descriptionFileName', 'DescriptionFileName') || 'Excel file' }
            : null;
        $('riskFile').value = '';
        renderRiskFile();

        // Claims
        state.claimRecords = (pick('claimRecords', 'ClaimRecords') ?? []).map(rec => {
            const byYear = {};
            (rec.rows ?? rec.Rows ?? []).forEach(r => { byYear[r.year ?? r.Year ?? ''] = r; });
            return {
                companyName: rec.companyName ?? rec.CompanyName ?? '',
                lineOfBusiness: rec.lineOfBusiness ?? rec.LineOfBusiness ?? '',
                rows: CLAIM_YEARS.map(yr => claimRow(yr, byYear[yr] ?? {})),
            };
        });
        renderClaimSection();
        if (state.claimRecords.length) setClaimCollapsed(false);
        setVal('odDiscount', pick('discountPercent', 'DiscountPercent') ?? 0);
        state.gstRate = +(pick('serviceTaxRate', 'ServiceTaxRate') ?? state.gstRate);

        $('hypothecationList').replaceChildren();
        (pick('hypothecation', 'Hypothecation') ?? []).forEach(v => addDynamicRow('hypothecationList', 'Enter hypothecation…', v));

        // Add-ons
        const saved = pick('addons', 'Addons') ?? [];
        $('addonTableBody').querySelectorAll('tr[data-id]').forEach(tr => {
            const a = saved.find(x => Number(x.addonId ?? x.AddonId) === Number(tr.dataset.id));
            tr.querySelector('.addon-chk').checked = !!a;
            tr.querySelector('.mbd-addon-amount').value = a ? round0(a.amount ?? a.Amount ?? 0) : 0;
        });

        state.riskRows = pick('riskRows', 'RiskRows') ?? [];
        renderRiskTable();
    }

    // ══════════════════════════════════════════════════════════════════════
    // EVENTS
    // ══════════════════════════════════════════════════════════════════════

    function bindEvents() {
        $('entity').addEventListener('change', onEntityChanged);

        $('companyControl').addEventListener('click', e => {
            if (e.target.closest('.mbd-ms-chip button')) return;
            void openCompanyOptions();
            $('companySearch').focus();
        });
        $('companySearch').addEventListener('input', renderCompanyOptions);
        $('companySearch').addEventListener('focus', () => void openCompanyOptions());
        $('companySearch').addEventListener('keydown', e => {
            if (e.key === 'Escape') { closeCompanyOptions(); $('companySearch').blur(); }
        });
        document.addEventListener('click', e => {
            if (!e.target.closest('.mbd-ms-wrapper')) closeCompanyOptions();
        });

        $('addHypothecation').addEventListener('click', () => addDynamicRow('hypothecationList', 'Enter hypothecation…'));

        // Old ASPX txtInceptionDate_TextChanged: expiry = inception + 1 year − 1 day, then GST % by date.
        $('inceptionDate').addEventListener('change', () => {
            const v = $('inceptionDate').value;
            if (!v) return;
            const [y, m, d] = v.split('-').map(Number);
            const exp = new Date(Date.UTC(y + 1, m - 1, d - 1));
            $('expiryDate').value = exp.toISOString().slice(0, 10);
            loadServiceTax();
        });

        $('odDiscount').addEventListener('input', () => {
            const el = $('odDiscount');
            const v = parseFloat(el.value);
            if (el.value !== '' && (isNaN(v) || v < 0 || v > 100)) {
                showMsg('Discount must be between 0 and 100.', 'error');
                el.value = Math.min(100, Math.max(0, v || 0));
            }
            recalculate();
        });

        $('mobileNo').addEventListener('input', () => {
            $('mobileNo').value = $('mobileNo').value.replace(/\D/g, '').slice(0, 10);
        });
        $('mobileNo').addEventListener('blur', () => {
            const v = parseTxt('mobileNo');
            markField('mobileNo', !v || MOBILE_RE.test(v), 'Enter a valid 10-digit mobile number (starts with 6–9).');
        });
        $('emailId').addEventListener('blur', () => {
            const v = parseTxt('emailId');
            markField('emailId', !v || EMAIL_RE.test(v), 'Enter a valid email address.');
        });

        $('btnAddRiskRow').addEventListener('click', addRiskRow);
        $('riskFile').addEventListener('change', () => {
            const file = $('riskFile').files[0];
            if (file && (!EXCEL_RE.test(file.name) || file.size > 10 * 1024 * 1024)) {
                $('riskFile').value = '';
                showMsg('Please choose an Excel file up to 10 MB.', 'error');
            } else if (file) {
                void importRows(file);
            }
            renderRiskFile();
        });
        $('btnPreviewRisks').addEventListener('click', previewRiskFile);
        $('previewClose').addEventListener('click', closePreview);
        $('previewOverlay').addEventListener('click', e => { if (e.target.id === 'previewOverlay') closePreview(); });
        document.addEventListener('keydown', e => { if (e.key === 'Escape' && !$('previewOverlay').hidden) closePreview(); });

        $('annexureFile').addEventListener('change', uploadAnnexure);

        $('claimCollapseBtn').addEventListener('click', () =>
            setClaimCollapsed(!$('claimCollapseBody').hidden));
        $('btnAddClaim').addEventListener('click', () => {
            state.claimRecords.push({
                companyName: '',
                lineOfBusiness: '',
                rows: CLAIM_YEARS.map(yr => claimRow(yr, {})),
            });
            renderClaimSection();
            setClaimCollapsed(false);
        });

        $('btnSave').addEventListener('click', saveQuotation);
        $('btnUpdate').addEventListener('click', updateQuotation);
        // Same as CPM: open the Generate Slip page; it marks the slip as generated when it loads.
        $('btnSlip').addEventListener('click', () => {
            if (!(state.quoteId > 0 && state.quotationId > 0)) { showMsg('Please save the quotation first.', 'error'); return; }
            location.href = '/MBD/mbd-generate-slip.html?' + new URLSearchParams({
                Info: state.productId, quoteId: state.quoteId, quotationId: state.quotationId,
            });
        });
        // Same as the Engineering page's Cancel button.
        $('btnCancelQuotation').addEventListener('click', () => {
            window.location.href = '/Default.html';
        });
    }
})();
