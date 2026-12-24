/**
 * wwwroot/Boiler/boiler-premium-calc.js  v20261204-1
 *
 * Boiler & Pressure Plant premium calculator — replaces Boiler/Boiler_Risk_Calc_Master.aspx.
 * Page structure, client-information flow and insurance-company dropdown are the same as
 * /MBD/mbd-premium-calc.js (CPM flow). Premium formulas are the OLD BOILER PAGE ones
 * (server recomputes them on save — BoilerService.CalculatePremium):
 *   Boiler premium   = round2(Boiler SI × Boiler Premium Rate / 1000)
 *   Surr. premium    = round2(Surr. SI × Stipulated rate / 1000)
 *   Boiler rate      = highest Boiler Premium Rate in the category list
 *   add-on rate      = Percentage/100 (or Percentage when "Sum Insured" is set),
 *                      else Boiler rate (× PerMile% / 1000), else Boiler rate for the "Boiler Rate" factor
 *   add-on premium   = round2(Amount × rate / 100), or round2(round6(rate) / 1000) when Amount = 0
 *   TPL              = round2(Σ add-on premiums)
 *   total            = round2(Boiler + Surrounding + TPL)
 *   discount         = n2(total × disc% / 100)          (half away from zero, like ToString("n2"))
 *   after discount   = total − discount
 *   GST              = round2(after discount × GST% / 100)
 *   payable          = round2(GST + after discount)
 * round2 / round6 are banker's rounding (C# Math.Round on decimal).
 *
 * API route map:
 *  Entity list        → /api/master/entity/listed-entities   (same as CPM / MBD)
 *  Company codes      → /api/common/entities/:id/companies   (same as CPM / MBD)
 *  Insurance co.      → /api/common/insurance-companies      (same as CPM / MBD)
 *  Descriptions       → /api/boiler/lookups/descriptions · /api/boiler/lookups/description-rates
 *  Add-ons            → /api/boiler/lookups/addons
 *  GST %              → /api/boiler/lookups/service-tax
 *  Duplicate check    → POST /api/boiler/check-duplicate
 *  Load / Save / Upd  → /api/boiler/quotes/:id · POST /api/boiler/quotation · PUT /api/boiler/quotation
 */
(function () {
    'use strict';

    const $ = id => document.getElementById(id);

    // Same exclusion list as CPM / MBD / SAT
    const excludedInsurerWords = ['life', 'adani', 'health', 'uiic', 'hdfc general', 'testing company'];

    const state = {
        loginId: sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || '',
        loginName: sessionStorage.getItem('loginName') || sessionStorage.getItem('welcomeUser') || '',
        loginType: sessionStorage.getItem('loginType') || sessionStorage.getItem('TempLoginType') || '',
        productId: (function () {
            const p = new URLSearchParams(location.search);
            const v = parseInt(p.get('Info') || p.get('productId') || '0', 10);
            return v > 0 ? v : 12;   // 12 = Boiler
        }()),

        // Company picker (same as CPM / MBD)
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

        descriptions: [],     // Boiler_Risk_Desc_Master
        pendingRates: null,   // rates of the description typed in "Add Category"
        categories: [],       // old GridCategory rows
        addons: [],           // SP_Get_Boiler_Risk_Desc_Addon_Master
        gstRate: 18,
        claimRecords: [],     // [{ companyName, lineOfBusiness, rows: [...] }] — same as MBD / CPM
    };

    // ── Auth (same as CPM / MBD) ──────────────────────────────────────────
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
            ...(state.loginType ? { 'X-Login-Type': state.loginType } : {}),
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
            const err = new Error(msg);
            err.status = response.status;
            throw err;
        }
        return body;
    }

    // ── Helpers ───────────────────────────────────────────────────────────
    /** C# Math.Round(decimal, d) — round half to even. */
    function roundEven(x, d) {
        const m = Math.pow(10, d);
        const n = +((Number(x) || 0) * m).toFixed(8);
        const f = Math.floor(n);
        const diff = n - f;
        if (Math.abs(diff - 0.5) < 1e-7) return (f % 2 === 0 ? f : f + 1) / m;
        return Math.round(n) / m;
    }
    /** decimal.ToString("n2") — half away from zero. */
    function roundAway(x, d) {
        const m = Math.pow(10, d);
        const v = Number(x) || 0;
        return Math.sign(v) * Math.round(+(Math.abs(v) * m).toFixed(8)) / m;
    }
    const r2 = x => roundEven(x, 2);
    const fmt2 = n => (Number(n) || 0).toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    const fmt0 = n => Math.round(Number(n) || 0).toLocaleString('en-IN');
    const fmt6 = n => (Number(n) || 0).toLocaleString('en-IN', { minimumFractionDigits: 6, maximumFractionDigits: 6 });
    function parseNum(id) { return parseFloat($(id)?.value ?? '0') || 0; }
    function parseTxt(id) { return $(id)?.value?.trim() ?? ''; }
    function dateVal(v) { return v ? String(v).slice(0, 10) : ''; }
    function escHtml(s) {
        return String(s ?? '').replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');
    }

    /** Success / error popup (SweetAlert2 — same as MBD), with window.alert fallback. */
    function showMsg(text, type = 'info') {
        const icon = type === 'success' ? 'success' : type === 'error' ? 'error' : 'info';
        const title = icon === 'success' ? 'Success' : icon === 'error' ? 'Error' : 'Information';
        if (window.Swal) {
            const lines = String(text ?? '').split('\n');
            return lines.length > 1
                ? window.Swal.fire({ icon, title, html: lines.map(escHtml).join('<br>') })
                : window.Swal.fire({ icon, title, text });
        }
        window.alert(`${title}: ${text}`);
        return Promise.resolve();
    }

    async function confirmMsg(title, html, confirmText) {
        if (window.Swal) {
            const r = await window.Swal.fire({
                icon: 'warning', title, html, width: 720,
                showCancelButton: true, confirmButtonText: confirmText, cancelButtonText: 'No',
            });
            return r.isConfirmed;
        }
        return window.confirm(title);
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

        fillYears();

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
        renderCategoryTable();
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
        const result = await api('/api/boiler/lookups/addons');
        state.addons = Array.isArray(result) ? result : (result?.data || []);
        renderAddonTable();
    }

    async function loadDescriptions() {
        const result = await api('/api/boiler/lookups/descriptions');
        state.descriptions = Array.isArray(result) ? result : (result?.data || []);
        const list = $('descriptionList');
        list.replaceChildren();
        state.descriptions.forEach(d => {
            const opt = document.createElement('option');
            opt.value = d.description ?? d.Description ?? '';
            list.appendChild(opt);
        });
    }

    async function loadServiceTax() {
        const inc = $('inceptionDate').value;
        if (!inc) return;
        try {
            const d = await api(`/api/boiler/lookups/service-tax?inceptionDate=${encodeURIComponent(inc)}`);
            state.gstRate = +(d.serviceTaxRate ?? d.ServiceTaxRate ?? 18);
        } catch (err) {
            console.warn('Service-tax fetch failed:', err.message);
        }
        recalculate();
    }

    /** Old ddlyear: current year back 99 years. */
    function fillYears() {
        const sel = $('categoryMfgYear');
        const y = new Date().getFullYear();
        sel.replaceChildren();
        for (let i = 0; i < 100; i++) sel.add(new Option(String(y - i), String(y - i)));
    }

    // ══════════════════════════════════════════════════════════════════════
    // COMPANY PICKER (identical to CPM / MBD)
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

        const addMsg = (text, cls = 'boiler-ms-empty') => {
            const div = document.createElement('div');
            div.className = cls;
            div.textContent = text;
            container.appendChild(div);
        };

        if (state.companiesLoading) { addMsg('Loading companies…', 'boiler-ms-loading'); return; }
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
            opt.className = 'boiler-ms-opt';
            opt.setAttribute('role', 'option');
            opt.setAttribute('aria-selected', String(selected));
            opt.innerHTML = `
                <span class="boiler-ms-opt-check">${selected ? '✓' : ''}</span>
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
            chip.className = 'boiler-ms-chip';
            chip.title = name;
            const label = document.createElement('span');
            label.className = 'boiler-ms-chip-label';
            label.textContent = code ? `${name} (${code})` : name;
            const btn = document.createElement('button');
            btn.type = 'button';
            btn.className = 'boiler-ms-chip-remove';
            btn.setAttribute('aria-label', `Remove ${name}`);
            btn.textContent = '×';
            btn.addEventListener('click', e => { e.stopPropagation(); toggleCompany(id); });
            chip.append(label, btn);
            chips.appendChild(chip);
        });
    }

    // ══════════════════════════════════════════════════════════════════════
    // ADD CATEGORY — old btnAddCategory_Click / TxtDescription_TextChanged
    // ══════════════════════════════════════════════════════════════════════

    let rateRequestId = 0;
    async function onCategoryDescriptionChanged() {
        const text = parseTxt('categoryDescription');
        const reqId = ++rateRequestId;
        state.pendingRates = null;
        $('categoryRates').hidden = true;
        if (!text) return;

        // Same lookup as the old page: SP_Get_Boiler_Risk_Desc_Master_AutoComplete(@Description).
        try {
            const d = await api(`/api/boiler/lookups/description-rates?description=${encodeURIComponent(text)}`);
            if (reqId !== rateRequestId) return;
            state.pendingRates = {
                description: d.description ?? d.Description ?? text,
                basicRate: +(d.basicRate ?? d.BasicRate ?? 0),
                stipulatedRate: +(d.stipulatedRate ?? d.StipulatedRate ?? 0),
            };
            $('categoryBasicRate').textContent = fmt2(state.pendingRates.basicRate);
            $('categoryStipulatedRate').textContent = fmt2(state.pendingRates.stipulatedRate);
            $('categoryRates').hidden = false;
        } catch (err) {
            if (reqId !== rateRequestId) return;
            if (err.status !== 404) showMsg(err.message, 'error');
        }
    }

    async function addCategory() {
        const desc = $('categoryDescription');
        const regNo = $('categoryRegNo');
        desc.classList.toggle('boiler-input-invalid', !parseTxt('categoryDescription'));
        regNo.classList.toggle('boiler-input-invalid', !parseTxt('categoryRegNo'));

        // Old checkMinimumCategoryRequirement(): Description and Reg No. are required.
        if (!parseTxt('categoryDescription') || !parseTxt('categoryRegNo')) {
            showMsg('Please enter the Type of Boiler (description) and Reg No.', 'error');
            return;
        }
        if (!state.pendingRates) await onCategoryDescriptionChanged();
        if (!state.pendingRates) {
            desc.classList.add('boiler-input-invalid');
            showMsg('Please pick the Type of Boiler from the description list so its rates can be applied.', 'error');
            return;
        }

        // New row: SI 0 / premium 0, rates from the description master (old dt.Rows.Add(...)).
        state.categories.push({
            index: state.categories.length + 1,
            description: parseTxt('categoryDescription'),
            regNo: parseTxt('categoryRegNo'),
            mfgYear: Number($('categoryMfgYear').value) || 0,
            boilerSumInsured: 0,
            boilerRate: state.pendingRates.basicRate,
            boilerPremium: 0,
            surrSumInsured: 0,
            surrRate: state.pendingRates.stipulatedRate,
            surrPremium: 0,
        });

        // Old Clear()
        desc.value = '';
        regNo.value = '';
        $('categoryMfgYear').selectedIndex = 0;
        desc.classList.remove('boiler-input-invalid');
        regNo.classList.remove('boiler-input-invalid');
        state.pendingRates = null;
        $('categoryRates').hidden = true;

        renderCategoryTable();
    }

    /** Old CalculateBoilerSumInsured / CalculateSurrSumInsured: SI "0" → 0, else round2(SI × rate / 1000). */
    const categoryPremium = (si, rate) => (si === 0 ? 0 : r2(si * rate / 1000));

    function renderCategoryTable() {
        const tbody = $('categoryTableBody');
        tbody.replaceChildren();

        state.categories.forEach((c, idx) => {
            c.index = idx + 1;
            c.boilerPremium = categoryPremium(c.boilerSumInsured, c.boilerRate);
            c.surrPremium = categoryPremium(c.surrSumInsured, c.surrRate);

            const meta = [c.regNo ? `Reg No: ${escHtml(c.regNo)}` : '', c.mfgYear ? `Year of Mfg: ${c.mfgYear}` : '']
                .filter(Boolean).join(' · ');

            const tr1 = document.createElement('tr');
            tr1.innerHTML = `
                <td class="boiler-num" rowspan="2">${c.index}</td>
                <td class="boiler-cat-name" rowspan="2">${escHtml(c.description)}<span class="boiler-cat-meta">${meta}</span></td>
                <td class="boiler-cat-cover">Boiler Premium Rate</td>
                <td class="boiler-num"><input type="number" class="boiler-si-input" data-field="boilerSumInsured"
                        min="0" step="1" value="${c.boilerSumInsured}"></td>
                <td class="boiler-num">${fmt2(c.boilerRate)}</td>
                <td class="boiler-num cat-boiler-prem">${fmt2(c.boilerPremium)}</td>
                <td rowspan="2"><button type="button" class="boiler-btn-remove" aria-label="Delete boiler ${c.index}">×</button></td>`;

            const tr2 = document.createElement('tr');
            tr2.className = 'boiler-cat-second';
            tr2.innerHTML = `
                <td class="boiler-cat-cover">Stipulated Age For Basic rate</td>
                <td class="boiler-num"><input type="number" class="boiler-si-input" data-field="surrSumInsured"
                        min="0" step="1" value="${c.surrSumInsured}"></td>
                <td class="boiler-num">${fmt2(c.surrRate)}</td>
                <td class="boiler-num cat-surr-prem">${fmt2(c.surrPremium)}</td>`;

            tbody.append(tr1, tr2);

            [tr1, tr2].forEach(tr => tr.querySelectorAll('.boiler-si-input').forEach(inp => {
                inp.addEventListener('input', () => {
                    const v = parseFloat(inp.value);
                    c[inp.dataset.field] = isNaN(v) || v < 0 ? 0 : v;
                    c.boilerPremium = categoryPremium(c.boilerSumInsured, c.boilerRate);
                    c.surrPremium = categoryPremium(c.surrSumInsured, c.surrRate);
                    tr1.querySelector('.cat-boiler-prem').textContent = fmt2(c.boilerPremium);
                    tr2.querySelector('.cat-surr-prem').textContent = fmt2(c.surrPremium);
                    recalculate();
                });
            }));

            // Old LnkDelete_Click: remove the row and renumber Index 1..n.
            tr1.querySelector('.boiler-btn-remove').addEventListener('click', () => {
                state.categories.splice(idx, 1);
                renderCategoryTable();
            });
        });

        $('categoryTableWrapper').hidden = state.categories.length === 0;
        $('categoryEmpty').hidden = state.categories.length !== 0;
        recalculate();
    }

    // ══════════════════════════════════════════════════════════════════════
    // ADD-ONS — old fillAddons / getAddonRates / calculateAddonPremium
    // ══════════════════════════════════════════════════════════════════════

    const addonId = a => Number(a.Boiler_AddonId ?? a.boiler_AddonId ?? a.addonId ?? 0);

    /** ViewState["BoilerRate"]: highest Boiler Premium Rate in the category list. */
    function boilerRate() {
        return state.categories.reduce((m, c) => Math.max(m, Number(c.boilerRate) || 0), 0);
    }

    /** Old getAddonRates(addonId). */
    function addonRate(a, higherRate) {
        const pct = +(a.Boiler_Percentage ?? 0);
        const perMille = +(a.Boiler_PerMille ?? 0);
        const perMilePct = +(a.Boiler_PerMile_Percent ?? 0);
        const onSumInsured = !!(a.Boiler_SumInsured);
        const factors = String(a.Boiler_Factors ?? '');
        let rate = 0;
        if (pct > 0) {
            rate = pct / 100;
            if (onSumInsured) rate = pct;
        } else if (perMille > 0) {
            rate = higherRate;
            if (perMilePct > 0) rate = rate * perMilePct / 1000;
        } else if (factors.length > 0 && factors.split(',').some(f => f === 'Boiler Rate')) {
            rate = higherRate;
        }
        return rate;
    }

    function renderAddonTable() {
        const tbody = $('addonTableBody');
        tbody.replaceChildren();

        if (!state.addons.length) {
            tbody.innerHTML = '<tr><td colspan="5" style="color:#9ca3af">No add-ons available.</td></tr>';
            return;
        }

        state.addons.forEach(a => {
            const tr = document.createElement('tr');
            tr.dataset.id = addonId(a);
            tr.innerHTML = `
                <td><input type="checkbox" class="addon-chk" aria-label="Select ${escHtml(a.Boiler_AddonName)}"></td>
                <td>${escHtml(a.Boiler_AddonName ?? '')}</td>
                <td class="boiler-num"><input type="number" class="boiler-addon-amount" min="0" step="1" value="0" disabled></td>
                <td class="boiler-num addon-rate">0</td>
                <td class="boiler-num addon-prem">0.00</td>`;
            tbody.appendChild(tr);

            const chk = tr.querySelector('.addon-chk');
            const amt = tr.querySelector('.boiler-addon-amount');

            // Old chkAddons_CheckedChanged: unchecked rows reset amount / rate / premium to 0.
            chk.addEventListener('change', () => {
                amt.disabled = !chk.checked;
                if (!chk.checked) amt.value = 0;
                recalculate();
            });
            amt.addEventListener('input', recalculate);
        });
    }

    /** Checked add-ons with the old page's rate and premium. */
    function getAddonData() {
        const higherRate = boilerRate();
        return [...$('addonTableBody').querySelectorAll('tr[data-id]')]
            .filter(tr => tr.querySelector('.addon-chk')?.checked)
            .map(tr => {
                const id = Number(tr.dataset.id);
                const master = state.addons.find(a => addonId(a) === id) || {};
                const amount = Math.max(0, parseFloat(tr.querySelector('.boiler-addon-amount').value) || 0);
                const rate = addonRate(master, higherRate);
                const displayRate = roundEven(rate, 6);
                const premium = r2(amount !== 0 ? amount * rate / 100 : displayRate / 1000);
                return { addonId: id, amount, rate: displayRate, premium };
            });
    }

    // ══════════════════════════════════════════════════════════════════════
    // RECALCULATE — old PremiumCalculation()
    // ══════════════════════════════════════════════════════════════════════

    function computeTotals() {
        const addons = getAddonData();
        const tpl = r2(addons.reduce((s, a) => s + a.premium, 0));
        const boilerPre = r2(state.categories.reduce((s, c) => s + c.boilerPremium, 0));
        const surrPre = r2(state.categories.reduce((s, c) => s + c.surrPremium, 0));
        const total = r2(boilerPre + surrPre + tpl);
        const discPct = parseNum('discount');
        const discAmt = roundAway(discPct * total / 100, 2);
        const after = discPct !== 0 ? roundAway(total - discAmt, 2) : total;
        const gst = r2(after * state.gstRate / 100);
        const payable = r2(gst + after);
        return { addons, tpl, boilerPre, surrPre, total, discPct, discAmt, after, gst, payable };
    }

    function recalculate() {
        const t = computeTotals();

        $('addonTableBody').querySelectorAll('tr[data-id]').forEach(tr => {
            const a = t.addons.find(x => x.addonId === Number(tr.dataset.id));
            tr.querySelector('.addon-rate').textContent = a ? fmt6(a.rate) : '0';
            tr.querySelector('.addon-prem').textContent = fmt2(a ? a.premium : 0);
        });

        $('subtotalCategoryPremium').textContent = fmt2(r2(t.boilerPre + t.surrPre));

        // One consolidated premium for all boilers (Boiler + Surrounding Property).
        $('categoryPremium').textContent = fmt2(r2(t.boilerPre + t.surrPre));
        $('tplPremium').textContent = fmt2(t.tpl);
        $('totalPremium').textContent = fmt2(t.total);
        $('discountLabel').textContent = `Discount (${t.discPct}%)`;
        $('discountAmount').textContent = fmt2(t.discAmt);
        $('afterDiscount').textContent = fmt2(t.after);
        $('gstLabel').textContent = `GST (${state.gstRate}%)`;
        $('gstAmount').textContent = fmt2(t.gst);
        $('premiumPayable').textContent = fmt2(t.payable);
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
            clientType: 'Corporate',
            entityName: state.entityName,
            entityCode: state.selectedCompanyIds.join(','),
            // Other Detail is no longer captured on this page: null keeps any stored value on update.
            otherDetail: null,
            previousPolicyNo: parseTxt('previousPolicyNo'),
            previousPolicyExpiryDate: parseTxt('previousPolicyDate'),
            inceptionDate: parseTxt('inceptionDate'),
            expiryDate: parseTxt('expiryDate'),
            insuranceCompanyId: Number($('insuranceCompany').value) || 0,
            coverAt: parseTxt('coverAt'),
            boilerDescription: parseTxt('boilerDescription'),
            categories: state.categories.map(c => ({
                index: c.index,
                description: c.description,
                regNo: c.regNo,
                mfgYear: c.mfgYear,
                boilerSumInsured: c.boilerSumInsured,
                boilerRate: c.boilerRate,
                boilerPremium: c.boilerPremium,
                surrSumInsured: c.surrSumInsured,
                surrRate: c.surrRate,
                surrPremium: c.surrPremium,
            })),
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
        el.classList.toggle('boiler-input-invalid', !valid);
        const hint = $(`${id}Err`);
        if (hint) hint.textContent = valid ? '' : msg;
    }

    /** Old checkMinimumRequirement() + the CPM client-information checks. */
    function validate() {
        const errors = [];
        if (!state.entityId) errors.push('Please select an Entity.');
        if (!parseTxt('insuredName')) errors.push('Insured Name is required (select company codes).');
        if (!parseTxt('clientAddress')) errors.push('Insured Address is required.');
        if (!parseTxt('inceptionDate')) errors.push('Inception Date is required.');
        if (!parseTxt('expiryDate')) errors.push('Expiry Date is required.');
        if (!Number($('insuranceCompany').value)) errors.push('Please select an Insurance Company.');

        const disc = parseNum('discount');
        if (disc < 0 || disc > 100) errors.push('Discount must be between 0 and 100.');

        const mobile = parseTxt('mobileNo');
        const mobileOk = MOBILE_RE.test(mobile);
        markField('mobileNo', mobileOk, mobile ? 'Enter a valid 10-digit mobile number.' : 'Mobile Number is required.');
        if (!mobileOk) errors.push(mobile ? 'Mobile number must be a valid 10-digit Indian number (starts with 6-9).' : 'Mobile Number is required.');

        const email = parseTxt('emailId');
        const emailOk = EMAIL_RE.test(email);
        markField('emailId', emailOk, email ? 'Enter a valid email address.' : 'Email Address is required.');
        if (!emailOk) errors.push(email ? 'Email address is not valid.' : 'Email Address is required.');

        // Claims Details (same checks as MBD / CPM)
        state.claimRecords.forEach((rec, i) => {
            if (!rec.companyName) errors.push(`Claim Record #${i + 1}: please select the Company Name.`);
            if (!String(rec.lineOfBusiness ?? '').trim()) errors.push(`Claim Record #${i + 1}: Line of Business is required.`);
        });

        if (errors.length) { showMsg(errors.join('\n'), 'error'); return false; }
        return true;
    }

    // ══════════════════════════════════════════════════════════════════════
    // CLAIMS DETAILS (same behaviour as MBD / CPM)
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
        entry.className = 'boiler-claim-entry';

        // Company Name options = companies picked in Client Information (same as MBD / CPM).
        const companyOptions = [...state.savedCompanyNames];
        if (rec.companyName && !companyOptions.includes(rec.companyName)) companyOptions.unshift(rec.companyName);
        const opts = ['<option value="">Select…</option>',
            ...companyOptions.map(n =>
                `<option value="${escHtml(n)}"${n === rec.companyName ? ' selected' : ''}>${escHtml(n)}</option>`)].join('');

        const ro = 'readonly style="background:#f0f9ff"';
        entry.innerHTML = `
            <div class="boiler-claim-entry-header">
                <span class="boiler-claim-entry-title">Claim Record #${recIdx + 1}</span>
                <button type="button" class="boiler-btn-remove boiler-claim-remove" aria-label="Remove">×</button>
            </div>
            <div class="boiler-row" style="margin-bottom:12px;gap:12px">
                <div class="boiler-col-6">
                    <label class="boiler-label">Company Name <span class="boiler-req">*</span></label>
                    <select class="boiler-input boiler-claim-company">${opts}</select>
                </div>
                <div class="boiler-col-6">
                    <label class="boiler-label">Line of Business <span class="boiler-req">*</span></label>
                    <input class="boiler-input boiler-claim-lob" type="text" placeholder="e.g. Boiler"
                           value="${escHtml(rec.lineOfBusiness ?? '')}">
                </div>
            </div>
            <div class="boiler-claim-table-wrap">
                <table class="boiler-claim-table">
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
                            <td class="boiler-claim-yr">${r.year}</td>
                            <td><input class="boiler-input" type="number" min="0" step="0.01" data-field="premBefGst" value="${r.premBefGst || 0}"></td>
                            <td><input class="boiler-input" type="number" min="0" step="0.01" data-field="claimsPaid" value="${r.claimsPaid || 0}"></td>
                            <td><input class="boiler-input" type="number" data-field="outstanding" value="${r.outstanding.toFixed(2)}" ${ro}></td>
                            <td><input class="boiler-input" type="number" data-field="incurred" value="${r.incurred.toFixed(2)}" ${ro}></td>
                            <td><input class="boiler-input" type="text" data-field="claimsRatio" value="${r.claimsRatio ?? ''}" ${ro}></td>
                            <td><input class="boiler-input" type="text" data-field="remarks" value="${escHtml(r.remarks)}"></td>
                        </tr>`).join('')}
                    </tbody>
                </table>
            </div>`;

        entry.querySelector('.boiler-claim-company').addEventListener('change', e => { rec.companyName = e.target.value; });
        entry.querySelector('.boiler-claim-lob').addEventListener('input', e => { rec.lineOfBusiness = e.target.value; });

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

        entry.querySelector('.boiler-claim-remove').addEventListener('click', () => {
            state.claimRecords.splice(recIdx, 1);
            renderClaimSection();
        });

        container.appendChild(entry);
    }

    /** Old CheckDuplication(): "Already exists Quotation — Do you want to save this Quotation?" */
    async function confirmIfDuplicate(payload) {
        let rows = [];
        try {
            rows = await api('/api/boiler/check-duplicate', {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({
                    clientType: payload.clientType,
                    clientName: payload.clientName,
                    insuranceCompanyId: payload.insuranceCompanyId,
                    previousPolicyNo: payload.previousPolicyNo,
                    inceptionDate: payload.inceptionDate,
                }),
            });
        } catch (err) {
            console.warn('Duplicate check failed:', err.message);
            return true;
        }
        if (!Array.isArray(rows) || rows.length === 0) return true;

        const d = v => { const x = new Date(v); return isNaN(x) || x.getFullYear() <= 1900 ? '' : x.toLocaleDateString('en-GB'); };
        const table = `<div style="max-height:260px;overflow:auto;text-align:left">
            <table style="width:100%;border-collapse:collapse;font-size:13px">
              <thead><tr style="background:#0739b8;color:#fff">
                <th style="padding:6px">Insured Name</th><th style="padding:6px">Insurance Company</th>
                <th style="padding:6px">Inception</th><th style="padding:6px;text-align:right">Premium Payable</th></tr></thead>
              <tbody>${rows.map(r => `<tr>
                <td style="padding:6px;border-bottom:1px solid #e5e7eb">${escHtml(r.insuredName ?? r.InsuredName)}</td>
                <td style="padding:6px;border-bottom:1px solid #e5e7eb">${escHtml(r.insuranceCompany ?? r.InsuranceCompany)}</td>
                <td style="padding:6px;border-bottom:1px solid #e5e7eb">${d(r.inceptionDate ?? r.InceptionDate)}</td>
                <td style="padding:6px;border-bottom:1px solid #e5e7eb;text-align:right">${fmt2(r.payablePremium ?? r.PayablePremium)}</td></tr>`).join('')}
              </tbody></table></div>
            <p style="margin-top:12px">Do you want to save this Quotation?</p>`;
        return confirmMsg('Already exists Quotation', table, 'Yes, save');
    }

    // ══════════════════════════════════════════════════════════════════════
    // SAVE / UPDATE / LOAD
    // ══════════════════════════════════════════════════════════════════════

    async function saveQuotation() {
        if (!validate()) return;
        const payload = buildPayload();
        if (!(await confirmIfDuplicate(payload))) return;
        try {
            const d = await api('/api/boiler/quotation', {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify(payload),
            });
            if (!d.success) { showMsg(d.message ?? 'Save failed.', 'error'); return; }
            state.quoteId = d.quoteId;
            state.quotationId = d.quotationId;
            state.quoteNumber = d.quoteNumber ?? '';
            $('btnSave').hidden = true;
            $('btnUpdate').hidden = false;
            const qn = state.quoteNumber ? ` | Quote No: ${state.quoteNumber}` : '';
            showMsg(`Saved successfully${qn}`, 'success');
            history.replaceState(null, '', location.pathname + '?' + new URLSearchParams({
                Info: state.productId, quoteId: state.quoteId, quotationId: state.quotationId,
            }));
            // Reload so the screen shows exactly what the server stored.
            await loadQuotation(state.quotationId);
        } catch (err) { showMsg(err.message, 'error'); }
    }

    async function updateQuotation() {
        if (!validate()) return;
        try {
            const d = await api('/api/boiler/quotation', {
                method: 'PUT',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify(buildPayload()),
            });
            if (!d.success) { showMsg(d.message ?? 'Update failed.', 'error'); return; }
            showMsg('Updated successfully.', 'success');
            await loadQuotation(state.quotationId);
        } catch (err) { showMsg(err.message, 'error'); }
    }

    async function loadQuotation(quotationId) {
        const q = await api(`/api/boiler/quotes/${quotationId}`);
        const pick = (a, b) => q[a] ?? q[b];

        state.quoteId = pick('quoteId', 'QuoteId') ?? 0;
        state.quotationId = pick('quotationId', 'QuotationId') ?? quotationId;
        state.quoteNumber = pick('quoteNumber', 'QuoteNumber') ?? '';
        $('quoteNumber').textContent = state.quoteNumber;
        $('quoteNumberLine').hidden = !state.quoteNumber;

        // A saved quotation can open its Generate Slip page (old: Print_Boiler_Risk_Calc_Master.aspx).
        const slipBtn = $('btnSlip');
        slipBtn.disabled = !(state.quoteId > 0 && state.quotationId > 0);
        slipBtn.title = slipBtn.disabled ? 'Save the quotation first' : 'Open the Boiler Generate Slip';

        // Entity + company codes (same restore logic as CPM / MBD)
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
        setVal('previousPolicyNo', pick('previousPolicyNo', 'PreviousPolicyNo'));
        setVal('previousPolicyDate', dateVal(pick('previousPolicyExpiryDate', 'PreviousPolicyExpiryDate')));
        setVal('insuranceCompany', pick('insuranceCompanyId', 'InsuranceCompanyId'));
        setVal('coverAt', pick('coverAt', 'CoverAt'));
        setVal('boilerDescription', pick('boilerDescription', 'BoilerDescription'));
        setVal('discount', +(pick('discountPercent', 'DiscountPercent') ?? 0));
        state.gstRate = +(pick('serviceTaxRate', 'ServiceTaxRate') ?? state.gstRate);

        // Add-ons
        const saved = pick('addons', 'Addons') ?? [];
        $('addonTableBody').querySelectorAll('tr[data-id]').forEach(tr => {
            const a = saved.find(x => Number(x.addonId ?? x.AddonId) === Number(tr.dataset.id));
            const chk = tr.querySelector('.addon-chk');
            const amt = tr.querySelector('.boiler-addon-amount');
            chk.checked = !!a;
            amt.disabled = !a;
            amt.value = a ? +(a.amount ?? a.Amount ?? 0) : 0;
        });

        // Categories (stored rates are kept, as the old FillDetail did)
        state.categories = (pick('categories', 'Categories') ?? []).map((c, i) => ({
            index: i + 1,
            description: c.description ?? c.Description ?? '',
            regNo: c.regNo ?? c.RegNo ?? '',
            mfgYear: +(c.mfgYear ?? c.MfgYear ?? 0),
            boilerSumInsured: +(c.boilerSumInsured ?? c.BoilerSumInsured ?? 0),
            boilerRate: +(c.boilerRate ?? c.BoilerRate ?? 0),
            boilerPremium: 0,
            surrSumInsured: +(c.surrSumInsured ?? c.SurrSumInsured ?? 0),
            surrRate: +(c.surrRate ?? c.SurrRate ?? 0),
            surrPremium: 0,
        }));
        renderCategoryTable();

        // Claims Details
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
    }

    // ══════════════════════════════════════════════════════════════════════
    // EVENTS
    // ══════════════════════════════════════════════════════════════════════

    function bindEvents() {
        $('entity').addEventListener('change', onEntityChanged);

        $('companyControl').addEventListener('click', e => {
            if (e.target.closest('.boiler-ms-chip button')) return;
            void openCompanyOptions();
            $('companySearch').focus();
        });
        $('companySearch').addEventListener('input', renderCompanyOptions);
        $('companySearch').addEventListener('focus', () => void openCompanyOptions());
        $('companySearch').addEventListener('keydown', e => {
            if (e.key === 'Escape') { closeCompanyOptions(); $('companySearch').blur(); }
        });
        document.addEventListener('click', e => {
            if (!e.target.closest('.boiler-ms-wrapper')) closeCompanyOptions();
        });

        // Old txtInceptionDate_TextChanged: expiry = inception + 1 year − 1 day, then GST % by date.
        $('inceptionDate').addEventListener('change', () => {
            const v = $('inceptionDate').value;
            if (!v) return;
            const [y, m, d] = v.split('-').map(Number);
            const exp = new Date(Date.UTC(y + 1, m - 1, d - 1));
            $('expiryDate').value = exp.toISOString().slice(0, 10);
            loadServiceTax();
        });

        $('discount').addEventListener('input', () => {
            const el = $('discount');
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

        // Add Category
        $('categoryDescription').addEventListener('change', onCategoryDescriptionChanged);
        $('categoryDescription').addEventListener('input', () => {
            state.pendingRates = null;
            $('categoryRates').hidden = true;
            $('categoryDescription').classList.remove('boiler-input-invalid');
            // A full pick from the list fires "input" with the whole value: look it up straight away.
            const v = parseTxt('categoryDescription').toLowerCase();
            if (v && state.descriptions.some(d => String(d.description ?? d.Description ?? '').trim().toLowerCase() === v))
                onCategoryDescriptionChanged();
        });
        $('categoryRegNo').addEventListener('input', () => $('categoryRegNo').classList.remove('boiler-input-invalid'));
        $('btnAddCategory').addEventListener('click', addCategory);

        // Claims Details (same as MBD / CPM)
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
        // Same as MBD / CPM: open the Generate Slip page; it marks the slip as generated when it loads.
        $('btnSlip').addEventListener('click', () => {
            if (!(state.quoteId > 0 && state.quotationId > 0)) { showMsg('Please save the quotation first.', 'error'); return; }
            location.href = '/Boiler/boiler-generate-slip.html?' + new URLSearchParams({
                Info: state.productId, quoteId: state.quoteId, quotationId: state.quotationId,
            });
        });
        // Same as the MBD / Engineering page's Cancel button.
        $('btnCancelQuotation').addEventListener('click', () => {
            window.location.href = '/Default.html';
        });
    }
})();
