/* =============================================================================
   wwwroot/OfficePackage/officepackage-premium-calc.js
   Premium calculation page shared by Office Package and Household.
   Section 1 (Client Information) mirrors CPM markup, ids and behaviour.
   ============================================================================= */
(function () {
    'use strict';

    const P = window.Package;
    if (!P) return;
    const { $, num, fmt, esc, product, data: D } = P;

    const MOBILE_RE = /^[6-9]\d{9}$/;
    const EMAIL_RE = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
    const FILE_RE = /\.(xlsx|xls|docx|doc|pdf)$/i;

    const state = {
        quoteId: Number(P.params.get('quoteId')) || 0,
        quotationId: Number(P.params.get('quotationId')) || 0,
        companyIds: [],
        sections: [],
        files: new Map(),   // grid row uid -> File (in memory only until Phase 3)
        pending: Promise.resolve(), // EQ / STFI rate lookups still running
        companies: [],
        busy: false,
        uid: 0
    };

    // ══ PAGE MARKUP ═══════════════════════════════════════════════════════
    function renderShell() {
        document.querySelector('main').innerHTML = `
<h1 class="cpm-title">${esc(product.title)}</h1>

<form id="premiumForm" novalidate>

<section class="cpm-card">
    <h2 class="cpm-section-title">1. Client Information</h2>
    <div class="cpm-row">
        <div class="cpm-col-4">
            <label class="cpm-label" for="entity">Entity <span class="cpm-req">*</span></label>
            <select class="cpm-input" id="entity" required><option value="">-- Select Entity --</option></select>
        </div>
        <div class="cpm-col-8">
            <label class="cpm-label">Company Code(s)</label>
            <div class="cpm-ms-wrapper">
                <div id="companyControl" class="cpm-ms-control" tabindex="0" role="combobox" aria-expanded="false"
                     aria-haspopup="listbox" aria-owns="companyOptions" aria-label="Select company codes">
                    <div id="companyChips" class="cpm-ms-chips"></div>
                    <input id="companySearch" class="cpm-ms-input" type="text" placeholder="Search Company Code / Name…"
                           autocomplete="off" aria-autocomplete="list" aria-controls="companyOptions">
                    <span class="cpm-ms-arrow">▾</span>
                </div>
                <div id="companyOptions" class="cpm-ms-dropdown" role="listbox" aria-label="Company options" hidden></div>
            </div>
        </div>
    </div>
    <div class="cpm-row" style="margin-top:10px"><div class="cpm-col-12">
        <label class="cpm-label" for="insuredName">Insured Name</label>
        <input class="cpm-input" id="insuredName" readonly placeholder="Auto-filled from entity / company">
    </div></div>
    <div class="cpm-row" style="margin-top:10px"><div class="cpm-col-12">
        <label class="cpm-label" for="clientAddress">Insured Address <span class="cpm-req">*</span></label>
        <textarea class="cpm-textarea" id="clientAddress" rows="2" required></textarea>
    </div></div>
    <div class="cpm-row" style="margin-top:10px">
        <div class="cpm-col-6">
            <label class="cpm-label" for="mobileNo">Mobile Number <span class="cpm-req">*</span></label>
            <input class="cpm-input" id="mobileNo" inputmode="numeric" maxlength="10" placeholder="10-digit mobile number">
            <span class="cpm-field-error" id="mobileNoErr"></span>
        </div>
        <div class="cpm-col-6">
            <label class="cpm-label" for="emailId">Email Address <span class="cpm-req">*</span></label>
            <input class="cpm-input" id="emailId" type="email" placeholder="email@example.com">
            <span class="cpm-field-error" id="emailIdErr"></span>
        </div>
    </div>
    <div class="cpm-row" style="margin-top:10px"><div class="cpm-col-12">
        <label class="cpm-label">Additional Insured</label>
        <div id="additionalInsuredList" class="cpm-dynamic-list"></div>
        <button type="button" class="cpm-btn-add-sm" id="addAdditionalInsured">+ Add</button>
    </div></div>
</section>

<section class="cpm-card">
    <h2 class="cpm-section-title">2. Policy Details</h2>
    <div class="cpm-row">
        <div class="pkg-col-num"><label class="cpm-label" for="inceptionDate">Inception Date <span class="cpm-req">*</span></label>
            <input class="cpm-input" id="inceptionDate" type="date" required></div>
        <div class="pkg-col-num"><label class="cpm-label" for="expiryDate">Expiry Date</label>
            <input class="cpm-input" id="expiryDate" type="date" readonly></div>
        <div class="pkg-col-wide"><label class="cpm-label" for="insuranceCompany">Insurance Company <span class="cpm-req">*</span></label>
            <select class="cpm-input" id="insuranceCompany" required><option value="">Select</option></select></div>
        <div class="pkg-col-wide">
            <label class="cpm-label">Hypothication</label>
            <div id="hypothicationList" class="cpm-dynamic-list"></div>
            <button type="button" class="cpm-btn-add-sm" id="addHypothication">+ Add</button>
        </div>
    </div>
</section>

<section class="cpm-card">
    <h2 class="cpm-section-title">3. Premium Calculation</h2>
    <p class="cpm-step-hint">All sections are listed below. Enter a Sum Insured against the sections you need; blank sections are not saved or printed.
        Rate is per mille (₹ per 1,000 of Sum Insured). Premium is shown after discount.</p>
    <div class="cpm-table-scroll"><table class="cpm-table pkg-grid pkg-entry-grid">
        <colgroup><col style="width:7%"><col style="width:17%"><col style="width:10%"><col style="width:23%">
            <col style="width:12.5%"><col style="width:8%"><col style="width:7%"><col style="width:10%"><col style="width:5.5%"></colgroup>
        <thead><tr><th>Section</th><th>Risk Section</th><th>Uploaded Files</th><th>Particulars / Details of Insured Item</th>
            <th class="cpm-num">Sum Insured (₹)</th><th class="cpm-num">Rate</th><th class="cpm-num">Disc. %</th><th class="cpm-num">Premium (₹)</th><th></th></tr></thead>
        <tbody id="gridBody"></tbody>
        <tfoot><tr class="cpm-subtotal-row"><td colspan="4">Total</td><td class="cpm-num" id="gridSI">0</td><td></td><td></td><td class="cpm-num" id="gridPremium">0</td><td></td></tr></tfoot>
    </table></div>
</section>

<section class="cpm-card">
    <h2 class="cpm-section-title">4. Premium Summary</h2>
    <div class="cpm-row">
        <div class="cpm-col-6"><div class="cpm-totals-box">
            <div class="cpm-total-row"><span>Total Sum Insured</span><strong id="sumSI">0</strong></div>
            <div class="cpm-total-row"><span>Risk Section Premium (after discount)</span><strong id="sumBase">0</strong></div>
            <div class="cpm-total-row"><span>Earthquake Premium</span><strong id="sumEq">0</strong></div>
            <div class="cpm-total-row"><span>STFI Premium</span><strong id="sumStfi">0</strong></div>
        </div></div>
        <div class="cpm-col-6"><div class="cpm-totals-box">
            <div class="cpm-total-row cpm-hl"><span>Total Premium</span><strong id="sumTotal">0</strong></div>
            <div class="cpm-total-row"><span>GST (${D.gstRate}%)</span><strong id="sumGst">0</strong></div>
            <div class="cpm-total-row cpm-grand"><span>Premium Payable</span><strong id="sumPayable">0</strong></div>
        </div></div>
    </div>
</section>

<section class="cpm-card" id="addonCard">
    <h2 class="cpm-section-title pkg-toggle" role="button" tabindex="0" aria-expanded="true">5. Add-On Covers <span class="pkg-arrow" aria-hidden="true">&#8963;</span></h2>
    <div class="pkg-collapse"><div class="cpm-table-scroll"><table class="cpm-table">
        <thead><tr><th>Select</th><th>Add-On Name</th><th class="pkg-th-text">Limit</th><th class="pkg-th-text">Remarks</th></tr></thead>
        <tbody id="addonTableBody"></tbody>
    </table></div></div>
</section>

<section class="cpm-card" id="clauseCard">
    <h2 class="cpm-section-title pkg-toggle" role="button" tabindex="0" aria-expanded="true">6. Standard Clauses <span class="pkg-arrow" aria-hidden="true">&#8963;</span></h2>
    <div class="pkg-collapse"><div id="clausesList" class="pkg-clauses"></div></div>
</section>

<section class="cpm-card">
    <h2 class="cpm-section-title">7. Excess / Deductibles</h2>
    <label class="cpm-label" for="excess">Excess / Deductibles</label>
    <textarea class="cpm-textarea" id="excess" rows="3" placeholder="Enter excess / deductible terms">5% of the claim amount, subject to a minimum like ₹15,000</textarea>
</section>

<div class="cpm-actions">
    <button type="button" id="btnSave" class="cpm-action-btn cpm-btn-save">Save Quotation</button>
    <button type="button" id="btnUpdate" class="cpm-action-btn cpm-btn-save" hidden>Update Quotation</button>
    <button type="button" id="btnGenerateSlip" class="cpm-action-btn cpm-btn-blue" disabled title="Save the quotation first">Generate Slip</button>
    <button type="button" id="btnAddToCompare" class="cpm-action-btn cpm-btn-purple" disabled title="Not wired yet">Add to Compare</button>
    <button type="button" id="btnPlacementSlip" class="cpm-action-btn cpm-btn-peach" disabled title="Save the quotation first">Placement Slip</button>
    <button type="button" id="btnCancelQuotation" class="cpm-action-btn cpm-btn-red">Cancel</button>
    <span class="pkg-spacer"></span>
    <button type="button" id="btnList" class="cpm-action-btn cpm-btn-blue">View Quotations</button>
</div>
</form>

<div id="previewOverlay" class="pkg-overlay" hidden>
    <div class="pkg-modal" role="dialog" aria-modal="true" aria-labelledby="previewTitle">
        <div class="pkg-modal-head"><b id="previewTitle"></b><span>Read-only preview</span>
            <button type="button" id="previewClose" aria-label="Close preview">×</button></div>
        <div id="previewBody" class="pkg-modal-body"></div>
    </div>
</div>`;
    }

    const option = (value, text, selected) =>
        `<option value="${esc(value)}"${selected ? ' selected' : ''}>${esc(text)}</option>`;

    // ══ COMPANY PICKER (same behaviour as CPM / SAT) ═══════════════════════
    const companyList = () => state.companies;

    async function loadCompanies() {
        const entityId = $('entity').value;
        state.companies = [];
        renderCompanyOptions();
        const found = entityId ? await P.companies(entityId) : [];
        if ($('entity').value === entityId) state.companies = found;
        renderCompanies();
    }

    function renderCompanyOptions() {
        const box = $('companyOptions');
        const filter = $('companySearch').value.trim().toLowerCase();
        if (!$('entity').value) { box.innerHTML = '<div class="cpm-ms-empty">Select an entity first.</div>'; return; }
        const list = companyList().filter(c => `${c.entityName} ${c.coCode}`.toLowerCase().includes(filter));
        box.innerHTML = list.length ? list.map(c => {
            const on = state.companyIds.includes(c.id);
            return `<div class="cpm-ms-opt" role="option" aria-selected="${on}" data-company="${c.id}">
                <span class="cpm-ms-opt-check">${on ? '✓' : ''}</span>
                <span>${esc(c.entityName)} <span style="color:#6b7280">(${esc(c.coCode)})</span></span></div>`;
        }).join('') : '<div class="cpm-ms-empty">No matching companies.</div>';
    }

    function renderCompanies() {
        const chosen = state.companyIds.map(id => companyList().find(c => c.id === id)).filter(Boolean);
        $('companyChips').innerHTML = chosen.map(c => `<span class="cpm-ms-chip" title="${esc(c.entityName)}">
            <span class="cpm-ms-chip-label">${esc(c.entityName)} (${esc(c.coCode)})</span>
            <button type="button" class="cpm-ms-chip-remove" data-company="${c.id}" aria-label="Remove ${esc(c.entityName)}">×</button></span>`).join('');
        $('companySearch').placeholder = chosen.length ? 'Search companies...' : 'Search Company Code / Name';
        $('insuredName').value = chosen.map(c => c.entityName).join(', ');
        renderCompanyOptions();
    }

    function toggleCompany(id) {
        state.companyIds = state.companyIds.includes(id) ? state.companyIds.filter(x => x !== id) : [...state.companyIds, id];
        renderCompanies();
    }

    function showCompanyOptions(open) {
        if (open) renderCompanyOptions();
        $('companyOptions').hidden = !open;
        $('companyControl').setAttribute('aria-expanded', String(open));
    }

    // ══ DYNAMIC TEXT ROWS (same as CPM) ════════════════════════════════════
    function addDynamicRow(containerId, placeholder, value) {
        const row = document.createElement('div');
        row.className = 'cpm-dynamic-row';
        row.innerHTML = `<input class="cpm-input" placeholder="${esc(placeholder)}"><button type="button" class="cpm-btn-remove">×</button>`;
        row.querySelector('input').value = value || '';
        row.querySelector('button').addEventListener('click', () => row.remove());
        $(containerId).appendChild(row);
    }
    const dynamicValues = id => [...$(id).querySelectorAll('input')].map(i => i.value.trim()).filter(Boolean);

    // ══ 20-SECTION GRID ═══════════════════════════════════════════════════
    // Every Risk Section is listed on load: Section 1 to 20, in master order.
    // state.sections holds one block per section, each with one or more lines.
    // EQ / STFI belong to the block. Only blocks with a Sum Insured are saved.
    const SECTION_COUNT = 20;
    const PERILS = { stfi: 'STFI', eq: 'EQ' };

    const riskOf = s => P.riskById(s.riskId) || { name: s.riskName || '', item: '', rate: 0, eq: s.eqOn, stfi: s.stfiOn };
    const filled = s => s.items.some(i => num(i.si) > 0);
    const lineEntered = i => num(i.si) > 0 || !!String(i.detail).trim() || !!i.fileName;
    const entered = s => s.items.some(lineEntered) || !!s.location.trim() || s.eqOn || s.stfiOn;

    const newItem = (risk, src) => Object.assign(
        { detail: '', si: '', rate: risk.rate, disc: 0, fileName: '', filePath: '' }, src || {}, { uid: ++state.uid });

    function newBlock(sectionNo, risk) {
        return {
            sectionNo, riskId: risk.id, riskName: risk.name, location: '', stateId: '', stateName: '',
            districtId: '', districtName: '', zone: '', eqOn: false, eqRate: 0, stfiOn: false, stfiRate: 0,
            items: [newItem(risk)]
        };
    }

    /** The 20 blank sections, with any saved data placed against its Risk Section. */
    function buildSections(saved) {
        const blocks = product.risks.slice(0, SECTION_COUNT).map((r, i) => newBlock(i + 1, r));
        const used = new Set();
        (saved || []).forEach(src => {
            const s = JSON.parse(JSON.stringify(src));
            let block = blocks.find(b => b.riskId === s.riskId && !used.has(b));
            // A second entry for the same risk, or a risk outside the list, goes after Section 20
            if (!block) {
                block = newBlock(Math.max(SECTION_COUNT, ...blocks.map(b => b.sectionNo)) + 1,
                    P.riskById(s.riskId) || { id: s.riskId, name: s.riskName, rate: 0 });
                blocks.push(block);
            }
            used.add(block);
            const risk = riskOf(block);
            Object.assign(block, {
                location: s.location || '', stateId: s.stateId || '', stateName: s.stateName || '',
                districtId: s.districtId || '', districtName: s.districtName || '', zone: s.zone || '',
                eqOn: !!s.eqOn, eqRate: s.eqRate || 0, stfiOn: !!s.stfiOn, stfiRate: s.stfiRate || 0
            });
            if (s.items?.length) {
                block.items = s.items.map(i => newItem(risk, Object.assign({}, i, { fileName: i.fileName || '', filePath: i.filePath || '' })));
            }
        });
        return blocks;
    }

    const itemById = uid => state.sections.flatMap(s => s.items).find(i => i.uid === uid);

    function fileCell(it) {
        if (!it.fileName) {
            return `<label class="pkg-attach" title="Upload Excel, Word or PDF">📎 Attach
                <input type="file" data-field="file" data-uid="${it.uid}" accept=".xlsx,.xls,.docx,.doc,.pdf" hidden></label>`;
        }
        return `<button type="button" class="pkg-file" data-act="preview" data-uid="${it.uid}">${esc(it.fileName)}</button>
            <button type="button" class="pkg-link" data-act="removeFile" data-uid="${it.uid}">Remove</button>`;
    }

    function blockRows(s, g) {
        const r = riskOf(s);
        const geo = r.eq || r.stfi;
        const several = s.items.length > 1;

        const lines = s.items.map((it, i) => `<tr class="${i ? '' : 'pkg-start'}">
            <td>${i ? '' : `<b>Section ${s.sectionNo}</b>`}</td>
            <td>${i ? '' : `<b>${esc(r.name)}</b>
                <textarea class="cpm-textarea pkg-cell pkg-loc" data-field="location" data-group="${g}" rows="1" maxlength="1000"
                    placeholder="Risk location" aria-label="Risk location, ${esc(r.name)}">${esc(s.location)}</textarea>
                <button type="button" class="pkg-add-line" data-act="addLine" data-group="${g}">+ Add line</button>`}</td>
            <td>${fileCell(it)}</td>
            <td><textarea class="cpm-textarea pkg-cell" data-field="detail" data-uid="${it.uid}" rows="2"
                placeholder="${esc(r.item)}" aria-label="Particulars, ${esc(r.name)}">${esc(it.detail)}</textarea></td>
            <td><input class="cpm-input pkg-cell pkg-n" data-field="si" data-uid="${it.uid}" inputmode="decimal"
                value="${num(it.si) ? fmt(num(it.si)) : ''}" placeholder="0" aria-label="Sum Insured, ${esc(r.name)}"></td>
            <td><input class="cpm-input pkg-cell pkg-n" data-field="rate" data-uid="${it.uid}" type="number" min="0" step="0.0001"
                value="${esc(it.rate)}" aria-label="Rate, ${esc(r.name)}"></td>
            <td><input class="cpm-input pkg-cell pkg-n" data-field="disc" data-uid="${it.uid}" type="number" min="0" max="100" step="0.01"
                value="${num(it.disc)}" aria-label="Discount %, ${esc(r.name)}"></td>
            <td class="cpm-num" id="prem_${it.uid}"></td>
            <td class="pkg-actions">${several ? `<button type="button" class="cpm-btn-remove" data-act="removeLine" data-uid="${it.uid}" title="Remove line" aria-label="Remove line">×</button>` : ''}</td></tr>`).join('');

        const total = geo || several
            ? `<tr class="pkg-total-si"><td></td><td></td><td></td><td class="cpm-num">Total Sum Insured</td><td class="cpm-num" id="tsi_${g}"></td><td></td><td></td><td></td><td></td></tr>` : '';
        if (!geo) return lines + total;

        const location = `<tr class="pkg-peril"><td></td><td></td><td></td><td colspan="6"><div class="pkg-geo-row">
            <label>State <select class="cpm-input pkg-cell" data-field="state" data-group="${g}">
                <option value="">Select</option>${D.states.map(x => option(x.id, x.name, x.id === Number(s.stateId))).join('')}</select></label>
            <label>District <select class="cpm-input pkg-cell" data-field="district" data-group="${g}">
                <option value="">Select</option>${s.districtId ? option(s.districtId, s.districtName, true) : ''}</select></label>
            <span>Zone <b id="zone_${g}">—</b></span></div></td></tr>`;

        const perils = Object.keys(PERILS).filter(k => r[k]).map(k => `<tr class="pkg-peril">
            <td></td><td></td><td></td>
            <td><label class="cpm-chk-label"><input type="checkbox" data-field="${k}On" data-group="${g}"${s[k + 'On'] ? ' checked' : ''}> Add-on: ${PERILS[k]}</label></td>
            <td class="cpm-num" id="${k}Si_${g}"></td><td class="cpm-num" id="${k}Rate_${g}"></td><td class="cpm-num">0%</td>
            <td class="cpm-num" id="${k}Prem_${g}"></td><td></td></tr>`).join('');

        return lines + total + location + perils;
    }

    function renderGrid() {
        $('gridBody').innerHTML = state.sections.map(blockRows).join('')
            || '<tr><td colspan="9" class="cpm-claim-empty">No Risk Sections are available. Run the Office Package master data script.</td></tr>';
        updateTotals();
        state.sections.forEach((s, g) => { if (s.stateId) fillDistricts(s, g); });
    }

    async function fillDistricts(s, g) {
        const found = await P.districts(s.stateId);
        const box = document.querySelector(`#gridBody select[data-field="district"][data-group="${g}"]`);
        if (!box || state.sections[g] !== s) return;
        box.innerHTML = '<option value="">Select</option>' + found.map(d => option(d.id, d.name, d.id === Number(s.districtId))).join('');
    }

    /** Refreshes the calculated cells only, so typing is never interrupted. */
    function updateTotals() {
        let siTotal = 0;
        let premiumTotal = 0;
        const set = (id, text) => { if ($(id)) $(id).textContent = text; };
        state.sections.forEach((s, g) => {
            const c = P.sectionCalc(s);
            siTotal += c.si;
            premiumTotal += c.total;
            s.items.forEach(it => set(`prem_${it.uid}`, num(it.si) ? fmt(P.itemCalc(it).final) : ''));
            set(`tsi_${g}`, c.si ? fmt(c.si) : '');
            if ($(`tsi_${g}`)) $(`tsi_${g}`).parentElement.hidden = !c.si;
            set(`zone_${g}`, s.zone || '—');
            Object.keys(PERILS).forEach(k => {
                set(`${k}Si_${g}`, s[k + 'On'] && c.si ? fmt(c.si) : '');
                set(`${k}Rate_${g}`, s[k + 'On'] ? String(num(s[k + 'Rate'])) : '');
                set(`${k}Prem_${g}`, s[k + 'On'] && c.si ? fmt(c[k]) : '');
            });
        });
        $('gridSI').textContent = fmt(siTotal);
        $('gridPremium').textContent = fmt(premiumTotal);
        recalculate();
    }

    // ── EQ / STFI rates come from the location (State > District > Zone) ──
    async function loadRates(s) {
        const stateId = s.stateId;
        const districtId = s.districtId;
        if (!districtId) return;
        const rates = await P.locationRates(s.riskId, stateId, districtId, $('inceptionDate').value);
        if (s.districtId !== districtId || !rates) return;
        Object.assign(s, { zone: rates.zone, eqRate: rates.eqRate, stfiRate: rates.stfiRate });
        updateTotals();
    }

    /** Queues a rate lookup; save() waits for every queued one. */
    function queueRates(s) {
        state.pending = Promise.all([state.pending, loadRates(s)])
            .then(() => { })
            .catch(err => P.toast(err.message, 'error'));
    }

    function onGridInput(e) {
        const el = e.target;
        const field = el.dataset.field;
        if (field === 'location') { state.sections[el.dataset.group].location = el.value; return; }
        if (!['detail', 'si', 'rate', 'disc'].includes(field)) return;
        const it = itemById(Number(el.dataset.uid));
        it[field] = field === 'si' ? (el.value.trim() ? num(el.value) : '') : el.value;
        updateTotals();
    }

    function onGridChange(e) {
        const el = e.target;
        const field = el.dataset.field;
        const s = state.sections[el.dataset.group];
        if (field === 'si') {
            el.value = num(el.value) ? fmt(num(el.value)) : '';
        } else if (field === 'file') {
            attachFile(el);
        } else if (field === 'state') {
            Object.assign(s, {
                stateId: Number(el.value) || '', stateName: el.value ? el.selectedOptions[0].text : '',
                districtId: '', districtName: '', zone: '', eqRate: 0, stfiRate: 0
            });
            updateTotals();
            fillDistricts(s, Number(el.dataset.group)).catch(err => P.toast(err.message, 'error'));
        } else if (field === 'district') {
            Object.assign(s, {
                districtId: Number(el.value) || '', districtName: el.value ? el.selectedOptions[0].text : '',
                zone: '', eqRate: 0, stfiRate: 0
            });
            updateTotals();
            queueRates(s);
        } else if (field === 'eqOn' || field === 'stfiOn') {
            s[field] = el.checked;
            updateTotals();
            if (el.checked) queueRates(s);
        }
    }

    function attachFile(input) {
        const file = input.files[0];
        if (!file) return;
        if (!FILE_RE.test(file.name) || file.size > 10 * 1024 * 1024) {
            input.value = '';
            P.toast('Choose an Excel, Word or PDF file up to 10 MB.', 'error');
            return;
        }
        const it = itemById(Number(input.dataset.uid));
        Object.assign(it, { fileName: file.name, filePath: '' });
        state.files.set(it.uid, file);
        renderGrid();
    }

    function onGridClick(e) {
        const btn = e.target.closest('[data-act]');
        if (!btn) return;
        const uid = Number(btn.dataset.uid);
        const s = state.sections[btn.dataset.group];
        switch (btn.dataset.act) {
            case 'preview': previewRow(uid); break;
            case 'removeFile':
                Object.assign(itemById(uid), { fileName: '', filePath: '' });
                state.files.delete(uid);
                renderGrid();
                break;
            case 'addLine':
                s.items.push(newItem(riskOf(s)));
                renderGrid();
                document.querySelector(`#gridBody textarea[data-uid="${s.items.at(-1).uid}"]`)?.focus();
                break;
            case 'removeLine': {
                if (lineEntered(itemById(uid)) && !confirm('Remove this line?')) return;
                state.sections.forEach(b => { b.items = b.items.filter(i => i.uid !== uid); });
                state.files.delete(uid);
                renderGrid();
                break;
            }
        }
    }

    // ══ ADD-ONS AND CLAUSES ═══════════════════════════════════════════════
    // Limit and Remarks appear once the add-on is ticked
    function renderAddons(saved) {
        $('addonTableBody').innerHTML = product.addons.map(a => {
            const v = (saved || []).find(x => x.id === a.id);
            return `<tr data-addon="${a.id}">
                <td><input type="checkbox" class="addon-chk" aria-label="Select ${esc(a.name)}"${v ? ' checked' : ''}></td>
                <td>${esc(a.name)}</td>
                <td><textarea class="cpm-textarea pkg-addon-text addon-limit" rows="2" maxlength="500" aria-label="Limit"${v ? '' : ' hidden'}>${esc(v ? v.limit : a.limit)}</textarea></td>
                <td><textarea class="cpm-textarea pkg-addon-text addon-remarks" rows="2" maxlength="1000" aria-label="Remarks"${v ? '' : ' hidden'}>${esc(v ? v.remarks : '')}</textarea></td></tr>`;
        }).join('');
    }

    function selectedAddons() {
        return [...document.querySelectorAll('#addonTableBody tr')]
            .filter(tr => tr.querySelector('.addon-chk').checked)
            .map(tr => {
                const a = product.addons.find(x => x.id === Number(tr.dataset.addon));
                return { id: a.id, name: a.name, limit: tr.querySelector('.addon-limit').value.trim(), remarks: tr.querySelector('.addon-remarks').value.trim() };
            });
    }

    function renderClauses(saved) {
        $('clausesList').innerHTML = product.clauses.map(c =>
            `<label class="cpm-clause-item"><input type="checkbox" value="${c.id}"${(saved || []).includes(c.id) ? ' checked' : ''}><span>${esc(c.name)}</span></label>`).join('');
    }

    // ══ CALCULATION ═══════════════════════════════════════════════════════
    function recalculate() {
        const t = P.quoteCalc({ sections: state.sections, addons: selectedAddons() });
        const out = { sumSI: t.si, sumBase: t.base, sumEq: t.eq, sumStfi: t.stfi, sumTotal: t.total, sumGst: t.gst, sumPayable: t.payable };
        Object.keys(out).forEach(id => { $(id).textContent = fmt(out[id]); });
    }

    // ══ FILE PREVIEW (read-only) ══════════════════════════════════════════
    let previewUrl = '';
    function loadScript(src) {
        return new Promise((resolve, reject) => {
            if (document.querySelector(`script[src="${src}"]`)) return resolve();
            const el = document.createElement('script');
            el.src = src;
            el.onload = resolve;
            el.onerror = () => { el.remove(); reject(new Error('Preview library could not be loaded. Check the internet connection.')); };
            document.head.appendChild(el);
        });
    }

    async function preview(file) {
        const body = $('previewBody');
        $('previewTitle').textContent = file.name;
        body.textContent = 'Loading preview…';
        $('previewOverlay').hidden = false;
        const ext = file.name.split('.').pop().toLowerCase();
        try {
            if (ext === 'pdf') {
                previewUrl = URL.createObjectURL(new Blob([file], { type: 'application/pdf' }));
                body.innerHTML = '<iframe title="PDF preview"></iframe>';
                body.firstChild.src = previewUrl;
            } else if (ext === 'xlsx' || ext === 'xls') {
                await loadScript('https://cdn.jsdelivr.net/npm/xlsx@0.18.5/dist/xlsx.full.min.js');
                const wb = XLSX.read(await file.arrayBuffer(), { type: 'array' });
                body.innerHTML = wb.SheetNames.map(name => {
                    const rows = XLSX.utils.sheet_to_json(wb.Sheets[name], { header: 1, defval: '', raw: false });
                    return `<h4>${esc(name)}</h4><table class="pkg-sheet">${rows.slice(0, 500).map(r => `<tr>${r.map(v => `<td>${esc(v)}</td>`).join('')}</tr>`).join('')}</table>`
                        + (rows.length > 500 ? `<p>Showing the first 500 of ${rows.length} rows.</p>` : '');
                }).join('');
            } else if (ext === 'docx') {
                await loadScript('https://cdn.jsdelivr.net/npm/mammoth@1.8.0/mammoth.browser.min.js');
                const res = await mammoth.convertToHtml({ arrayBuffer: await file.arrayBuffer() });
                body.innerHTML = '<iframe title="Word preview" sandbox=""></iframe>';
                body.firstChild.srcdoc = `<style>body{font:13px Arial;padding:12px}table{border-collapse:collapse}td{border:1px solid #bbb;padding:4px}img{max-width:100%}</style>${res.value}`;
            } else {
                body.textContent = 'Old .doc files cannot be previewed in the browser. Save the file as .docx or PDF to preview it.';
            }
        } catch (err) {
            body.textContent = err.message || 'This file could not be previewed.';
        }
    }

    function closePreview() {
        $('previewOverlay').hidden = true;
        $('previewBody').replaceChildren();
        if (previewUrl) { URL.revokeObjectURL(previewUrl); previewUrl = ''; }
    }

    // A file just chosen is in memory; a saved one is fetched from the server
    async function previewStored(file, name, path) {
        try {
            if (!file && path) file = new File([await (await P.request(`/api/package/files/${path}`)).blob()], name);
            if (file) await preview(file);
        } catch (err) {
            P.toast(err.message, 'error');
        }
    }

    function previewRow(uid) {
        const it = state.sections.flatMap(s => s.items).find(i => i.uid === uid);
        previewStored(state.files.get(uid), it.fileName, it.filePath);
    }


    // ══ FORM <-> DATA ═════════════════════════════════════════════════════
    const selectedText = id => $(id).value ? $(id).selectedOptions[0].text : '';

    function collect() {
        return {
            productId: P.productId,
            quotePrefix: product.quotePrefix,
            quoteId: state.quoteId || null,
            quotationId: state.quotationId || null,
            entityId: Number($('entity').value) || 0,
            entityName: selectedText('entity'),
            companyIds: state.companyIds,
            insuredName: $('insuredName').value,
            address: $('clientAddress').value.trim(),
            mobile: $('mobileNo').value.trim(),
            email: $('emailId').value.trim(),
            additionalInsured: dynamicValues('additionalInsuredList'),
            inceptionDate: $('inceptionDate').value || null,
            expiryDate: $('expiryDate').value || null,
            insurerId: Number($('insuranceCompany').value) || 0,
            insurerName: selectedText('insuranceCompany'),
            hypothication: dynamicValues('hypothicationList'),
            sections: state.sections.filter(filled).map(s => ({
                sectionNo: s.sectionNo, riskId: Number(s.riskId) || 0, location: s.location.trim(),
                stateId: s.stateId || null, stateName: s.stateName, districtId: s.districtId || null, districtName: s.districtName, zone: s.zone,
                eqOn: s.eqOn, eqRate: s.eqOn ? num(s.eqRate) : 0, stfiOn: s.stfiOn, stfiRate: s.stfiOn ? num(s.stfiRate) : 0,
                items: s.items.filter(i => num(i.si) > 0).map(i => ({
                    // A blank Particulars box takes the standard text shown in it
                    detail: String(i.detail).trim() || riskOf(s).item || riskOf(s).name,
                    si: num(i.si), rate: num(i.rate), disc: num(i.disc), fileName: i.fileName, filePath: i.filePath
                }))
            })),
            excess: $('excess').value.trim(),
            addons: selectedAddons(),
            clauseIds: [...document.querySelectorAll('#clausesList input:checked')].map(i => Number(i.value))
        };
    }


    function setExpiry() {
        const v = $('inceptionDate').value;
        if (!v) { $('expiryDate').value = ''; return; }
        const d = new Date(v + 'T00:00:00Z');
        d.setUTCFullYear(d.getUTCFullYear() + 1);
        d.setUTCDate(d.getUTCDate() - 1);
        $('expiryDate').value = d.toISOString().slice(0, 10);
    }

    async function fill(q) {
        $('entity').value = q.entityId || '';
        state.companyIds = [...(q.companyIds || [])];
        await loadCompanies();
        $('clientAddress').value = q.address || '';
        $('mobileNo').value = q.mobile || '';
        $('emailId').value = q.email || '';
        ['additionalInsuredList', 'hypothicationList'].forEach(id => $(id).replaceChildren());
        (q.additionalInsured || []).forEach(v => addDynamicRow('additionalInsuredList', 'Additional insured name', v));
        (q.hypothication || []).forEach(v => addDynamicRow('hypothicationList', 'Bank / financier name', v));
        $('inceptionDate').value = (q.inceptionDate || '').slice(0, 10);
        setExpiry();
        $('insuranceCompany').value = q.insurerId || '';
        state.files.clear();
        state.sections = buildSections(q.sections);
        renderAddons(q.addons);
        renderClauses(q.clauseIds);
        $('excess').value = q.excess || '';
        renderGrid();
    }

    function validate(q) {
        const errors = [];
        const mark = (id, msg) => {
            $(id).classList.toggle('cpm-input-invalid', !!msg);
            $(id + 'Err').textContent = msg;
        };
        if (!q.insuredName) errors.push('Insured Name is required.');
        if (!q.address) errors.push('Insured Address is required.');
        if (!q.inceptionDate) errors.push('Inception Date is required.');
        if (!q.insurerId) errors.push('Please select an Insurance Company.');
        if (!q.sections.length) errors.push('Enter a Sum Insured for at least one section.');
        state.sections.forEach(s => {
            const name = `Section ${s.sectionNo} (${riskOf(s).name})`;
            if (entered(s) && !filled(s)) errors.push(`${name}: enter a Sum Insured.`);
            else if (s.items.some(i => lineEntered(i) && !(num(i.si) > 0))) errors.push(`${name}: enter a Sum Insured on every line that has details or a file.`);
            if ((s.eqOn || s.stfiOn) && !s.districtId) errors.push(`${name}: select State and District for EQ / STFI.`);
        });

        const mobileMsg = !q.mobile ? 'Mobile Number is required.' : MOBILE_RE.test(q.mobile) ? '' : 'Enter a valid 10-digit mobile number.';
        const emailMsg = !q.email ? 'Email Address is required.' : EMAIL_RE.test(q.email) ? '' : 'Enter a valid email address.';
        mark('mobileNo', mobileMsg);
        mark('emailId', emailMsg);
        if (mobileMsg) errors.push(mobileMsg);
        if (emailMsg) errors.push(emailMsg);

        if (errors.length) { P.toast(errors.join(' | '), 'error'); return false; }
        return true;
    }

    function showSavedButtons() {
        $('btnSave').hidden = !!state.quoteId;
        $('btnUpdate').hidden = !state.quoteId;
        ['btnGenerateSlip', 'btnPlacementSlip'].forEach(id => { $(id).disabled = !state.quoteId; $(id).title = state.quoteId ? '' : 'Save the quotation first'; });
    }

    // Files picked since the last save are stored first, so the row can point to them
    async function uploadFiles() {
        for (const item of state.sections.filter(filled).flatMap(s => s.items).filter(i => num(i.si) > 0)) {
            const file = state.files.get(item.uid);
            if (!file || item.filePath) continue;
            const form = new FormData();
            form.append('file', file);
            const stored = await P.api('/api/package/files', { method: 'POST', body: form });
            item.filePath = stored.filePath;
        }
    }

    async function save(message) {
        if (state.busy) return;
        await state.pending;
        if (!P.productId) return P.toast(`Set the ${product.short} Product ID in officepackage-config.js before saving.`, 'error');
        if (!validate(collect())) return;
        state.busy = true;
        try {
            await uploadFiles();
            const res = await P.api('/api/package/quotation', { method: state.quoteId ? 'PUT' : 'POST', json: collect() });
            state.quoteId = res.quoteId;
            state.quotationId = res.quotationId;
            showSavedButtons();
            history.replaceState(null, '', P.page('premium-calc', { quoteId: state.quoteId, quotationId: state.quotationId }));
            P.toast(`${message} | Quote No: ${res.quoteNumber}`, 'success');
        } catch (err) {
            P.toast(err.message, 'error');
        } finally {
            state.busy = false;
        }
    }


    // ══ EVENTS ════════════════════════════════════════════════════════════
    function bindEvents() {
        $('entity').addEventListener('change', () => { state.companyIds = []; renderCompanies(); loadCompanies().catch(err => P.toast(err.message, 'error')); });
        $('companyControl').addEventListener('click', e => {
            const chip = e.target.closest('.cpm-ms-chip-remove');
            if (chip) { e.stopPropagation(); toggleCompany(Number(chip.dataset.company)); return; }
            showCompanyOptions(true);
        });
        $('companyControl').addEventListener('keydown', e => {
            if (e.key === 'Escape') showCompanyOptions(false);
            if (e.key === 'ArrowDown') showCompanyOptions(true);
        });
        $('companySearch').addEventListener('input', () => showCompanyOptions(true));
        $('companyOptions').addEventListener('click', e => {
            e.stopPropagation();
            const opt = e.target.closest('[data-company]');
            if (opt) toggleCompany(Number(opt.dataset.company));
        });
        document.addEventListener('click', e => { if (!e.target.closest('.cpm-ms-wrapper')) showCompanyOptions(false); });

        $('addAdditionalInsured').addEventListener('click', () => addDynamicRow('additionalInsuredList', 'Additional insured name'));
        $('addHypothication').addEventListener('click', () => addDynamicRow('hypothicationList', 'Bank / financier name'));
        $('inceptionDate').addEventListener('change', () => {
            setExpiry();
            // The EQ rate depends on the inception date
            state.sections.filter(s => s.districtId).forEach(queueRates);
        });

        $('gridBody').addEventListener('input', onGridInput);
        $('gridBody').addEventListener('change', onGridChange);
        $('gridBody').addEventListener('click', onGridClick);
        $('gridBody').addEventListener('keydown', e => {
            if (e.key === 'Enter' && e.target.matches('input')) e.preventDefault();
        });

        document.querySelectorAll('.pkg-toggle').forEach(head => {
            const toggle = () => {
                const closed = head.parentElement.classList.toggle('pkg-collapsed');
                head.setAttribute('aria-expanded', !closed);
                head.querySelector('.pkg-arrow').innerHTML = closed ? '&#8964;' : '&#8963;';
            };
            head.addEventListener('click', toggle);
            head.addEventListener('keydown', e => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); toggle(); } });
        });
        $('addonTableBody').addEventListener('change', e => {
            if (!e.target.classList.contains('addon-chk')) return;
            e.target.closest('tr').querySelectorAll('textarea').forEach(t => { t.hidden = !e.target.checked; });
        });

        $('previewClose').addEventListener('click', closePreview);
        $('previewOverlay').addEventListener('click', e => { if (e.target.id === 'previewOverlay') closePreview(); });
        document.addEventListener('keydown', e => { if (e.key === 'Escape' && !$('previewOverlay').hidden) closePreview(); });

        $('premiumForm').addEventListener('submit', e => e.preventDefault());
        $('btnSave').addEventListener('click', () => save('Saved successfully'));
        $('btnUpdate').addEventListener('click', () => save('Updated successfully'));
        $('btnCancelQuotation').addEventListener('click', () => { window.location.href = '/Default.html'; });
        $('btnGenerateSlip').addEventListener('click', () => {
            location.href = P.page('generate-slip', { quoteId: state.quoteId, quotationId: state.quotationId });
        });
        $('btnPlacementSlip').addEventListener('click', async () => {
            try {
                await P.api(`/api/package/quotes/${state.quoteId}/${state.quotationId}/mark?kind=PLACEMENT`, { method: 'POST' });
                P.toast('Placement Slip recorded successfully.', 'success');
            } catch (err) {
                P.toast(err.message, 'error');
            }
        });

        $('btnList').addEventListener('click', () => { location.href = P.page('quotation'); });
    }

    // ══ INIT ══════════════════════════════════════════════════════════════
    async function init() {
        renderShell();
        const main = document.querySelector('main');
        main.inert = true;   // no typing until the masters are in
        const [entities] = await Promise.all([P.entities(), P.loadMasters(), P.loadStates(), P.loadInsurers()]);
        $('entity').innerHTML += entities.map(e => option(e.id, e.name)).join('');
        $('insuranceCompany').innerHTML += D.insurers.map(i => option(i.id, i.name)).join('');
        renderCompanies();
        renderAddons();
        renderClauses();
        bindEvents();

        if (state.quoteId) {
            const query = state.quotationId ? `?quotationId=${state.quotationId}` : '';
            const saved = await P.api(`/api/package/quotes/${state.quoteId}${query}`);
            state.quotationId = saved.quotationId;
            // An insurer that is no longer listed must still show on its own quotation
            if (!D.insurers.some(i => i.id === saved.insurerId)) {
                $('insuranceCompany').innerHTML += option(saved.insurerId, saved.insurerName);
            }
            await fill(saved);
        } else {
            state.quotationId = 0;
            state.sections = buildSections();
            renderGrid();
        }
        showSavedButtons();
        main.inert = false;
    }

    init().catch(err => P.toast(err.message, 'error'));
})();