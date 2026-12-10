/**
 * wwwroot/SAT/sat-premium-calc.js
 */
(function () {
    'use strict';

    const $ = id => document.getElementById(id);
    const defaultOccupancy = 'e.g. Power Generation - Wind and Solar Plants';
    const excludedInsurerWords = ['life', 'adani', 'health', 'uiic', 'hdfc general', 'testing company'];

    const state = {
        loginId: sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || '',
        loginName: sessionStorage.getItem('loginName') || sessionStorage.getItem('welcomeUser') || '',
        entityId: 0,
        companies: [],
        companiesLoading: false,
        companiesLoadedForEntity: null,
        companyRequestId: 0,
        selectedCompanyIds: [],
        savedCompanyNames: [],
        annexureRows: [],
        editAnnexureId: 0,
        nextTempId: -1,
        quoteId: null,
        quotationId: null,
        productId: 0,
        slipGenerated: false,
        placementGenerated: false,
        hasUnsavedChanges: false,
        isLoadingQuote: false
    };

    document.addEventListener('DOMContentLoaded', initialize);

    async function initialize() {
        if (!state.loginId) {
            // window.location.replace('/AdminLogin.html');
            // return;
        }

        const welcome = $('welcomeUser');
        if (welcome) {
            welcome.textContent = state.loginName || 'Welcome';
        }

        const logoutBtn = $('logoutBtn');
        if (logoutBtn) {
            logoutBtn.addEventListener('click', () => {
                sessionStorage.clear();
                localStorage.removeItem('authToken');
                window.location.replace('/AdminLogin.html');
            });
        }

        bindEvents();

        const params = new URLSearchParams(window.location.search);
        state.productId = Number(params.get('info') || params.get('Info') || 10072);
        const qid = Number(
            params.get('quotationId') ||
            params.get('QuotationId') ||
            params.get('quoteId') ||
            0
        );

        try {
            await Promise.all([
                loadEntities(),
                loadInsuranceCompanies(),
                loadClauses()
            ]);

            if (qid > 0) {
                await loadQuote(qid);
            }
        } catch (error) {
            showMessage(error.message, false);
        }

        recalculatePremiumPreview();
    }

    function bindEvents() {
        $('entity').addEventListener('change', onEntityChanged);
        $('companyControl').addEventListener('click', event => {
            if (event.target.closest('.sat-chip button')) return;
            void openCompanyOptions();
            $('companySearch').focus();
        });
        $('companySearch').addEventListener('input', renderCompanyOptions);
        $('companySearch').addEventListener('focus', () => void openCompanyOptions());
        $('companySearch').addEventListener('keydown', event => {
            if (event.key === 'Escape') {
                closeCompanyOptions();
                $('companySearch').blur();
            }
        });
        document.addEventListener('click', event => {
            if (!event.target.closest('.sat-company-picker')) {
                closeCompanyOptions();
            }
        });

        $('saveAnnexureRow').addEventListener('click', saveAnnexureRow);
        $('cancelAnnexureRow').addEventListener('click', cancelAnnexureRow);
        $('annexureRows').addEventListener('click', onAnnexureAction);
        $('annexMaterialDamage').addEventListener('input', recalcAnnexTotal);
        $('annexBusinessInterruption').addEventListener('input', recalcAnnexTotal);

        $('gstPercent').addEventListener('input', recalculatePremiumPreview);
        $('gstPercent').addEventListener('change', recalculatePremiumPreview);

        $('premiumForm').addEventListener('submit', saveQuote);
        $('premiumForm').addEventListener('input', onQuoteFieldChanged);
        $('premiumForm').addEventListener('change', onQuoteFieldChanged);

        $('generateSlip').addEventListener('click', event => {
            event.preventDefault();
            if (!confirm('Do you want to generate a slip for this quotation?')) return;
            void generateSlip();
        });
        $('addCompare').addEventListener('click', () => void addToCompare());
        $('placementSlip').addEventListener('click', () => void placementSlip());
        $('cancelSAT').addEventListener('click', () => {
            window.location.assign(`/SAT/view-sat-quotation.html?Info=${state.productId}`);
        });
    }

    function onQuoteFieldChanged() {
        if (state.quoteId && !state.isLoadingQuote) {
            state.hasUnsavedChanges = true;
        }
    }

    function getJwtToken() {
        return sessionStorage.getItem('authToken') ||
            localStorage.getItem('authToken') ||
            '';
    }

    async function api(url, options) {
        const token = getJwtToken();
        const headers = {
            'X-Login-Id': state.loginId,
            'X-Login-Name': state.loginName,
            ...(token ? { 'Authorization': `Bearer ${token}` } : {}),
            ...(options && options.headers ? options.headers : {})
        };

        if (!token) {
            throw new Error('Your login token is missing or expired. Please log in again.');
        }

        const response = await fetch(url, { ...options, headers });
        const body = await response.json().catch(() => null);

        if (!response.ok) {
            let errorMessage = body?.message || body?.title || `Request failed (${response.status}).`;
            if (body?.errors) {
                const validationErrors = Object.entries(body.errors)
                    .map(([field, msgs]) => `${field}: ${msgs.join(', ')}`)
                    .join(' | ');
                errorMessage = validationErrors || errorMessage;
            }
            throw new Error(errorMessage);
        }
        return body;
    }

    async function loadEntities() {
        const result = await api('/api/master/entity/listed-entities');
        const entities = Array.isArray(result) ? result : (result?.data || []);
        const select = $('entity');
        select.replaceChildren(new Option('-- Select Entity --', ''));
        entities.forEach(item => {
            select.add(new Option(item.listedEntity ?? item.ListedEntity ?? '',
                item.id ?? item.ID ?? item.Id));
        });
    }

    async function loadCompanies(listedEntityId) {
        const items = await api(`/api/common/entities/${encodeURIComponent(listedEntityId)}/companies`);
        return Array.isArray(items) ? items : (items?.data || []);
    }

    async function loadInsuranceCompanies() {
        const result = await api('/api/common/insurance-companies');
        const companies = Array.isArray(result) ? result : (result?.data || []);
        const unique = new Map();
        companies
            .filter(company => {
                const name = String(company.companyName ?? company.CompanyName ?? '').trim();
                return name && !excludedInsurerWords.some(word => name.toLowerCase().includes(word));
            })
            .forEach(company => {
                const name = String(company.companyName ?? company.CompanyName ?? '').trim();
                const key = name.toLowerCase();
                if (!unique.has(key)) {
                    unique.set(key, { id: company.pkCompanyId ?? company.PkCompanyId ?? company.id, name });
                }
            });

        const select = $('insuranceCompany');
        select.replaceChildren(new Option('Select', ''));
        [...unique.values()]
            .sort((a, b) => a.name.localeCompare(b.name))
            .forEach(c => select.add(new Option(c.name, c.id)));
    }

    async function loadClauses() {
        const result = await api('/api/sat/lookups/clauses');
        const items = Array.isArray(result) ? result : (result?.data || []);
        const container = $('clauses');
        container.replaceChildren();
        if (items.length === 0) {
            container.innerHTML = '<span class="sat-empty">No clauses available.</span>';
            return;
        }
        items.forEach(item => {
            const label = document.createElement('label');
            label.className = 'sat-check-item';
            const checkbox = document.createElement('input');
            checkbox.type = 'checkbox';
            checkbox.value = item.clauseId ?? item.ClauseId ?? item.id ?? item.Id;
            const text = document.createElement('span');
            text.textContent = item.clauseName ?? item.ClauseName ?? item.itemText ?? '';
            label.append(checkbox, text);
            container.appendChild(label);
        });
    }

    function onEntityChanged() {
        const selected = Number($('entity').value || 0);
        ++state.companyRequestId;
        closeCompanyOptions();
        state.entityId = selected;
        state.companies = [];
        state.companiesLoading = false;
        state.companiesLoadedForEntity = null;
        state.selectedCompanyIds = [];
        state.savedCompanyNames = [];
        $('insuredName').value = '';
        renderCompanyChips();
        renderCompanyOptions();
        rebuildInsuredDropdown([]);
        markQuoteChanged();
    }

    async function loadCompaniesForSelectedEntity() {
        const entityId = state.entityId;
        if (!entityId || state.companiesLoadedForEntity === entityId || state.companiesLoading) return;

        const requestId = ++state.companyRequestId;
        state.companiesLoading = true;
        renderCompanyOptions();
        try {
            const companies = await loadCompanies(entityId);
            if (requestId !== state.companyRequestId || entityId !== state.entityId) return;
            state.companies = companies;
            state.companiesLoadedForEntity = entityId;

            // ✅ Resolve any pending selected IDs now that companies are loaded
            if (state.selectedCompanyIds.length > 0) {
                state.savedCompanyNames = state.selectedCompanyIds.map(selectedId => {
                    const company = state.companies.find(item => Number(item.id ?? item.Id) === selectedId);
                    return company?.entityName ?? company?.EntityName ?? '';
                }).filter(Boolean);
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
        $('companySearch').setAttribute('aria-expanded', 'true');
        return loadCompaniesForSelectedEntity().catch(error => showMessage(error.message, false));
    }

    function closeCompanyOptions() {
        $('companyOptions').hidden = true;
        $('companySearch').setAttribute('aria-expanded', 'false');
    }

    function addOptionMessage(container, text) {
        const message = document.createElement('div');
        message.className = 'sat-company-option sat-empty';
        message.textContent = text;
        container.appendChild(message);
    }

    function renderCompanyOptions() {
        const container = $('companyOptions');
        const filter = $('companySearch').value.trim().toLowerCase();
        const available = state.companies.filter(company => {
            const name = company.entityName ?? company.EntityName ?? '';
            const code = company.coCode ?? company.CoCode ?? '';
            return `${name} ${code}`.toLowerCase().includes(filter);
        });

        container.replaceChildren();

        if (state.companiesLoading) {
            addOptionMessage(container, 'Loading companies...');
        } else if (!state.entityId) {
            addOptionMessage(container, 'Select an entity first.');
        } else if (available.length === 0) {
            addOptionMessage(container,
                state.companiesLoadedForEntity === state.entityId
                    ? 'No matching companies.'
                    : 'Open the company list to load companies.');
        } else {
            available.forEach(company => {
                const id = Number(company.id ?? company.Id);
                const name = company.entityName ?? company.EntityName ?? '';
                const code = company.coCode ?? company.CoCode ?? '';
                const button = document.createElement('button');
                button.type = 'button';
                button.className = 'sat-company-option';
                button.setAttribute('role', 'option');
                button.setAttribute('aria-selected', String(state.selectedCompanyIds.includes(id)));
                button.textContent = `${name} (${code})`;
                button.addEventListener('click', event => {
                    event.stopPropagation();
                    toggleCompany(id);
                });
                container.appendChild(button);
            });
        }
    }

    function toggleCompany(id) {
        if (state.selectedCompanyIds.includes(id)) {
            state.selectedCompanyIds = state.selectedCompanyIds.filter(x => x !== id);
        } else {
            state.selectedCompanyIds.push(id);
        }
        refreshSavedCompanyNames();
        markQuoteChanged();
        updateInsuredName();
        renderCompanyChips();
        rebuildInsuredDropdown(state.savedCompanyNames);
        renderCompanyOptions();
        $('companySearch').focus();
    }

    function refreshSavedCompanyNames() {
        state.savedCompanyNames = state.selectedCompanyIds.map(selectedId => {
            const company = state.companies.find(item => Number(item.id ?? item.Id) === selectedId);
            return company?.entityName ?? company?.EntityName ?? '';
        }).filter(Boolean);
    }

    function renderCompanyChips() {
        const container = $('companyChips');
        const control = $('companyControl');
        container.replaceChildren();
        control.classList.toggle('has-companies', state.selectedCompanyIds.length > 0);
        $('companySearch').placeholder = state.selectedCompanyIds.length > 0
            ? 'Search companies...'
            : 'Select or search Company Code / Name';

        if (state.selectedCompanyIds.length === 0) return;

        state.selectedCompanyIds.forEach((id, index) => {
            const company = state.companies.find(item => Number(item.id ?? item.Id) === id);
            const name = company?.entityName ?? company?.EntityName
                ?? state.savedCompanyNames[index] ?? '';
            const code = company?.coCode ?? company?.CoCode ?? '';
            const chip = document.createElement('span');
            chip.className = 'sat-chip';
            const label = document.createElement('span');
            label.textContent = name
                ? (code ? `${name} (${code})` : name)
                : `Company ${id}`;
            const remove = document.createElement('button');
            remove.type = 'button';
            remove.textContent = 'x';
            remove.setAttribute('aria-label', `Remove ${name || id}`);
            remove.addEventListener('click', () => removeCompany(id));
            chip.append(remove, label);
            container.appendChild(chip);
        });
    }

    function removeCompany(id) {
        state.selectedCompanyIds = state.selectedCompanyIds.filter(x => x !== id);
        refreshSavedCompanyNames();
        markQuoteChanged();
        updateInsuredName();
        renderCompanyChips();
        rebuildInsuredDropdown(state.savedCompanyNames);
        renderCompanyOptions();
    }

    function updateInsuredName() {
        $('insuredName').value = state.savedCompanyNames.filter(Boolean).join(', ');
    }

    function rebuildInsuredDropdown(names) {
        const sel = $('annexInsuredName');
        sel.replaceChildren(new Option('-- Select Insured --', ''));
        (names || []).filter(Boolean).forEach(n => sel.add(new Option(n, n)));
    }

    function markQuoteChanged() {
        if (state.quoteId && !state.isLoadingQuote) {
            state.hasUnsavedChanges = true;
        }
    }

    function saveAnnexureRow() {
        const insured = $('annexInsuredName').value;
        const loc = $('annexLocation').value.trim();
        const village = $('annexVillageCity').value.trim();
        const stateVal = $('annexState').value.trim();
        const md = Number($('annexMaterialDamage').value) || 0;
        const bi = Number($('annexBusinessInterruption').value) || 0;

        const msgEl = $('annexMessage');
        if (!insured) {
            msgEl.textContent = 'Please select an Insured for this row.';
            msgEl.hidden = false;
            return;
        }
        msgEl.hidden = true;
        msgEl.textContent = '';

        if (state.editAnnexureId !== 0) {
            const row = state.annexureRows.find(r => r.id === state.editAnnexureId);
            if (row) {
                Object.assign(row, {
                    insuredName: insured,
                    locationAddress: loc,
                    villageCity: village,
                    state: stateVal,
                    materialDamage: md,
                    businessInterruption: bi
                });
            }
            state.editAnnexureId = 0;
        } else {
            const nextSerial = state.annexureRows.length > 0
                ? Math.max(...state.annexureRows.map(r => r.serialNo)) + 1
                : 1;
            state.annexureRows.push({
                id: state.nextTempId--,
                serialNo: nextSerial,
                insuredName: insured,
                locationAddress: loc,
                villageCity: village,
                state: stateVal,
                materialDamage: md,
                businessInterruption: bi
            });
        }

        clearAnnexureForm();
        renderAnnexureGrid();
        recalculatePremiumPreview();
        markQuoteChanged();
    }

    function cancelAnnexureRow() {
        state.editAnnexureId = 0;
        clearAnnexureForm();
        $('annexMessage').hidden = true;
    }

    function clearAnnexureForm() {
        $('annexInsuredName').value = '';
        $('annexLocation').value = '';
        $('annexVillageCity').value = '';
        $('annexState').value = '';
        $('annexMaterialDamage').value = '';
        $('annexBusinessInterruption').value = '';
        $('annexTotalSI').value = '0';
    }

    function recalcAnnexTotal() {
        const md = Number($('annexMaterialDamage').value) || 0;
        const bi = Number($('annexBusinessInterruption').value) || 0;
        $('annexTotalSI').value = formatAmount(md + bi);
    }

    function onAnnexureAction(event) {
        const button = event.target.closest('button[data-action]');
        if (!button) return;
        const id = Number(button.dataset.id);
        if (button.dataset.action === 'edit') {
            editAnnexureRow(id);
        } else if (button.dataset.action === 'remove') {
            if (!confirm('Remove this annexure row?')) return;
            state.annexureRows = state.annexureRows.filter(r => r.id !== id);
            renderAnnexureGrid();
            recalculatePremiumPreview();
            markQuoteChanged();
        }
    }

    function editAnnexureRow(id) {
        const row = state.annexureRows.find(r => r.id === id);
        if (!row) return;
        state.editAnnexureId = id;
        $('annexInsuredName').value = row.insuredName;
        $('annexLocation').value = row.locationAddress;
        $('annexVillageCity').value = row.villageCity;
        $('annexState').value = row.state;
        $('annexMaterialDamage').value = row.materialDamage;
        $('annexBusinessInterruption').value = row.businessInterruption;
        recalcAnnexTotal();
        $('annexureFormCard').scrollIntoView({ behavior: 'smooth', block: 'center' });
    }

    function renderAnnexureGrid() {
        const tbody = $('annexureRows');
        const tfoot = $('annexureFoot');
        const count = $('annexureCount');

        const rows = [...state.annexureRows].sort((a, b) => a.serialNo - b.serialNo);
        count.textContent = `${rows.length} Location${rows.length === 1 ? '' : 's'}`;

        tbody.replaceChildren();

        if (rows.length === 0) {
            const tr = document.createElement('tr');
            const td = document.createElement('td');
            td.colSpan = 9;
            td.style.textAlign = 'center';
            td.style.color = '#9ca3af';
            td.style.padding = '20px';
            td.textContent = 'No annexure rows added yet.';
            tr.appendChild(td);
            tbody.appendChild(tr);
            tfoot.replaceChildren();
            return;
        }

        rows.forEach(row => {
            const tr = document.createElement('tr');
            const values = [
                row.serialNo,
                row.insuredName,
                row.locationAddress,
                row.villageCity,
                row.state,
                formatAmount(row.materialDamage),
                formatAmount(row.businessInterruption),
                formatAmount(row.materialDamage + row.businessInterruption)
            ];
            values.forEach(v => {
                const td = document.createElement('td');
                td.textContent = v ?? '';
                tr.appendChild(td);
            });

            const actions = document.createElement('td');
            actions.append(
                createAnnexAction('edit', row.id, 'Edit', 'edit'),
                createAnnexAction('remove', row.id, 'Remove', 'delete')
            );
            tr.appendChild(actions);
            tbody.appendChild(tr);
        });

        const totMD = rows.reduce((s, r) => s + r.materialDamage, 0);
        const totBI = rows.reduce((s, r) => s + r.businessInterruption, 0);
        const totSI = totMD + totBI;

        tfoot.replaceChildren();
        const footRow = document.createElement('tr');
        const cellTotal = document.createElement('td');
        cellTotal.colSpan = 5;
        cellTotal.textContent = 'TOTAL';
        footRow.appendChild(cellTotal);
        [totMD, totBI, totSI].forEach(v => {
            const td = document.createElement('td');
            td.textContent = formatAmount(v);
            footRow.appendChild(td);
        });
        const empty = document.createElement('td');
        footRow.appendChild(empty);
        tfoot.appendChild(footRow);
    }

    function createAnnexAction(action, id, text, cssClass) {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = `sat-grid-action ${cssClass}`;
        button.dataset.action = action;
        button.dataset.id = String(id);
        button.textContent = text;
        return button;
    }

    function recalculatePremiumPreview() {
        const totalSI = state.annexureRows.reduce(
            (s, r) => s + (r.materialDamage || 0) + (r.businessInterruption || 0), 0);
        const gstPct = Number($('gstPercent').value) || 0;
        const gstAmt = (totalSI * gstPct) / 100;

        $('sumInsured').value = formatAmount(totalSI);
        $('gstAmount').value = gstPct === 0 ? '0' : formatAmount(gstAmt);
        $('premiumWithGst').value = formatAmount(totalSI + gstAmt);
    }

    function formatAmount(v) {
        return Number(v || 0).toLocaleString('en-IN', {
            minimumFractionDigits: 2,
            maximumFractionDigits: 2
        });
    }

    async function saveQuote(event) {
        if (event) event.preventDefault();
        clearMessage();
        if (state.isLoadingQuote) return;

        const form = $('premiumForm');
        if (!form.reportValidity()) return;
        if (!state.entityId || state.selectedCompanyIds.length === 0 || !$('insuredName').value.trim()) {
            showMessage('Please select an Entity and at least one Company code.', false);
            return;
        }
        if (!/^[6-9]\d{9}$/.test($('mobile').value.trim())) {
            showMessage('Enter a valid 10-digit Mobile Number (starting with 6-9).', false);
            return;
        }

        const totalSI = parseFloat($('sumInsured').value.replace(/,/g, '')) || 0;
        const gstPct = Number($('gstPercent').value) || 0;
        const gstAmt = (totalSI * gstPct) / 100;
        const premiumWithGst = totalSI + gstAmt;

        const selectedCompanyCodesCsv = state.selectedCompanyIds.join(',');

        const payload = {
            QuotationId: state.quoteId || 0,
            ProductId: state.productId || null,
            EntityId: state.entityId,
            EntityName: $('entity').options[$('entity').selectedIndex]?.text || null,
            SelectedCompanyCodes: selectedCompanyCodesCsv,
            InsuredName: $('insuredName').value.trim(),
            InsuredAddress: $('address').value.trim(),
            EmailAddress: $('email').value.trim(),
            MobileNumber: $('mobile').value.trim(),
            InsuranceCompanyId: Number($('insuranceCompany').value) || null,
            InsuranceCompanyName: $('insuranceCompany').options[$('insuranceCompany').selectedIndex]?.text || null,
            PeriodFrom: $('periodFrom').value ? new Date($('periodFrom').value).toISOString() : null,
            PeriodTo: $('periodTo').value ? new Date($('periodTo').value).toISOString() : null,
            RiskLocation: $('riskLocation').value.trim(),
            Occupancy: $('occupancy').value.trim(),
            LossLimit: $('lossLimit').value.trim(),
            Interest: $('interest').value.trim(),
            Deductibles: $('deductibles').value.trim(),
            ClaimHistory: $('claimHistory').value.trim(),
            Notes: $('notes').value.trim(),
            SumInsured: totalSI,
            PremiumBeforeGst: totalSI,
            GstPercent: gstPct,
            GstAmount: gstAmt,
            PremiumWithGst: premiumWithGst,
            ClausesRequired: checkedClauseIds().join(','),
            AnnexureRows: state.annexureRows.map((r, i) => ({
                AnnexureId: r.id > 0 ? r.id : 0,
                SerialNo: i + 1,
                InsuredName: r.insuredName,
                LocationAddress: r.locationAddress,
                VillageCity: r.villageCity,
                State: r.state,
                MaterialDamage: r.materialDamage,
                BusinessInterruption: r.businessInterruption
            }))
        };

        setSaving(true);
        const isUpdate = state.quoteId !== null && state.quoteId > 0;
        const endpoint = isUpdate ? '/api/sat/update-quotation' : '/api/sat/save-quotation';

        try {
            const result = await api(endpoint, {
                method: isUpdate ? 'PUT' : 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify(payload)
            });

            state.quoteId = result.quotationId ?? result.QuotationId;
            state.quotationId = result.quotationId ?? result.QuotationId;
            state.hasUnsavedChanges = false;
            $('saveQuote').textContent = 'Update Quotation';

            const url = new URL(window.location.href);
            url.searchParams.delete('clone');                 // the saved clone is now a normal quotation
            if (state.productId) url.searchParams.set('info', state.productId);
            url.searchParams.set('quoteId', state.quoteId);
            url.searchParams.set('quotationId', state.quotationId);
            window.history.replaceState(null, '', url);

            showMessage(`${isUpdate ? 'Quotation updated' : 'Quotation saved'} successfully.`, true);
        } catch (error) {
            showMessage(error.message, false);
        } finally {
            setSaving(false);
        }
    }

    function checkedClauseIds() {
        return [...document.querySelectorAll('#clauses input[type="checkbox"]:checked')]
            .map(input => Number(input.value));
    }

    function setSaving(isSaving) {
        $('saveQuote').disabled = isSaving;
        $('generateSlip').disabled = isSaving;
        $('saveQuote').textContent = isSaving
            ? 'Saving...'
            : state.quoteId ? 'Update Quotation' : 'Save Quotation';
    }

    // CLONE MODE (?clone=1): the existing quotation is loaded into the form but kept as a NEW record
    // (quotation id and annexure row ids cleared), so "Save Quotation" inserts a new quotation.
    function isCloneMode() {
        const c = String(new URLSearchParams(window.location.search).get('clone') ?? '').toLowerCase();
        return c === '1' || c === 'true';
    }

    async function loadQuote(quotationId) {
        state.isLoadingQuote = true;
        const cloning = isCloneMode();
        try {
            const quote = await api(`/api/sat/quotes/${encodeURIComponent(quotationId)}`);

            state.quoteId = quote.quotationId ?? quote.QuotationId;
            state.quotationId = quote.quotationId ?? quote.QuotationId;
            state.productId = quote.productId ?? quote.ProductId ?? state.productId;

            // ✅ Set entity WITHOUT calling onEntityChanged() — that wipes companies
            const entityId = Number(quote.entityId ?? quote.EntityId ?? 0);
            state.entityId = entityId;
            state.companies = [];
            state.companiesLoadedForEntity = null;
            state.selectedCompanyIds = [];
            state.savedCompanyNames = [];
            $('entity').value = entityId || '';

            // ✅ Eagerly load companies for this entity BEFORE resolving chips
            if (entityId > 0) {
                try {
                    const companies = await loadCompanies(entityId);
                    state.companies = companies;
                    state.companiesLoadedForEntity = entityId;
                } catch (err) {
                    console.warn('Failed to load companies for quote', err);
                }
            }

            // ✅ Prefer SelectedCompanyCodes (IDs or CoCodes); fall back to InsuredName matching
            const codesCsv = String(
                quote.selectedCompanyCodes ?? quote.SelectedCompanyCodes ?? ''
            ).trim();

            if (codesCsv) {
                const parts = codesCsv.split(',').map(s => s.trim()).filter(Boolean);
                // Try to interpret as IDs first
                const asIds = parts.map(p => Number(p));
                const allNumericIds = asIds.every(n => !isNaN(n) && n > 0);

                if (allNumericIds && state.companies.length > 0) {
                    // Verify the IDs exist in loaded companies
                    const validIds = asIds.filter(id =>
                        state.companies.some(c => Number(c.id ?? c.Id) === id));
                    if (validIds.length > 0) {
                        state.selectedCompanyIds = validIds;
                    }
                }

                // If IDs didn't resolve, try matching by CoCode
                if (state.selectedCompanyIds.length === 0 && state.companies.length > 0) {
                    state.selectedCompanyIds = parts
                        .map(code => state.companies.find(c =>
                            String(c.coCode ?? c.CoCode ?? '').toLowerCase() === code.toLowerCase()))
                        .filter(Boolean)
                        .map(c => Number(c.id ?? c.Id));
                }
            }

            // Fallback: resolve by InsuredName if we still have nothing
            const insured = quote.insuredName ?? quote.InsuredName ?? '';
            state.savedCompanyNames = insured.split(',').map(n => n.trim()).filter(Boolean);

            if (state.selectedCompanyIds.length === 0 && state.savedCompanyNames.length > 0 && state.companies.length > 0) {
                state.selectedCompanyIds = state.savedCompanyNames.map(name => {
                    const match = state.companies.find(c =>
                        (c.entityName ?? c.EntityName ?? '').toLowerCase() === name.toLowerCase());
                    return match ? Number(match.id ?? match.Id) : null;
                }).filter(id => id !== null);
            }

            // Refresh names from IDs (canonical)
            if (state.selectedCompanyIds.length > 0) {
                refreshSavedCompanyNames();
            }

            renderCompanyChips();
            rebuildInsuredDropdown(state.savedCompanyNames);
            $('insuredName').value = insured;

            $('address').value = quote.insuredAddress ?? quote.InsuredAddress ?? '';
            $('email').value = quote.emailAddress ?? quote.EmailAddress ?? '';
            $('mobile').value = quote.mobileNumber ?? quote.MobileNumber ?? '';
            $('insuranceCompany').value = quote.insuranceCompanyId ?? quote.InsuranceCompanyId ?? '';
            $('periodFrom').value = dateValue(quote.periodFrom ?? quote.PeriodFrom);
            $('periodTo').value = dateValue(quote.periodTo ?? quote.PeriodTo);
            $('riskLocation').value = quote.riskLocation ?? quote.RiskLocation ?? '';
            $('occupancy').value = quote.occupancy ?? quote.Occupancy ?? defaultOccupancy;
            $('lossLimit').value = quote.lossLimit ?? quote.LossLimit ?? '';
            $('interest').value = quote.interest ?? quote.Interest ?? '';
            $('deductibles').value = quote.deductibles ?? quote.Deductibles ?? '';
            $('claimHistory').value = quote.claimHistory ?? quote.ClaimHistory ?? '';
            $('notes').value = quote.notes ?? quote.Notes ?? '';
            $('gstPercent').value = quote.gstPercent ?? quote.GstPercent ?? 18;

            const clauseCsv = quote.clausesRequired ?? quote.ClausesRequired ?? '';
            checkClauses(clauseCsv);

            state.annexureRows = (quote.annexureRows ?? quote.AnnexureRows ?? []).map(r => ({
                id: cloning ? state.nextTempId-- : (r.annexureId ?? r.AnnexureId ?? state.nextTempId--),   // clone: new rows (temp ids)
                serialNo: r.serialNo ?? r.SerialNo ?? 0,
                insuredName: r.insuredName ?? r.InsuredName ?? '',
                locationAddress: r.locationAddress ?? r.LocationAddress ?? '',
                villageCity: r.villageCity ?? r.VillageCity ?? '',
                state: r.state ?? r.State ?? '',
                materialDamage: r.materialDamage ?? r.MaterialDamage ?? 0,
                businessInterruption: r.businessInterruption ?? r.BusinessInterruption ?? 0
            }));
            renderAnnexureGrid();
            recalculatePremiumPreview();
            state.hasUnsavedChanges = false;

            if (cloning) {
                // CLONE = INSERT mode: keep every value, but detach from the source record
                state.quoteId = null;
                state.quotationId = null;
                state.slipGenerated = false;
                state.placementGenerated = false;
                $('saveQuote').textContent = 'Save Quotation';
                showMessage('Clone mode: values are copied from the existing quotation. Click Save Quotation to create a NEW quotation; the original will not be changed.', true);
            } else {
                $('saveQuote').textContent = 'Update Quotation';

                const url = new URL(window.location.href);
                if (state.productId) url.searchParams.set('info', state.productId);
                url.searchParams.set('quoteId', state.quoteId);
                url.searchParams.set('quotationId', state.quotationId);
                window.history.replaceState(null, '', url);
            }

        } finally {
            state.isLoadingQuote = false;
        }
    }

    function checkClauses(csv) {
        const set = new Set(String(csv || '').split(',').map(s => s.trim()).filter(Boolean));
        document.querySelectorAll('#clauses input[type="checkbox"]').forEach(cb => {
            cb.checked = set.has(cb.value);
        });
    }

    function dateValue(v) {
        if (!v) return '';
        return String(v).slice(0, 10);
    }

    async function generateSlip() {
        try {
            if (!state.quoteId || !state.quotationId || state.hasUnsavedChanges) {
                await saveQuote(null);
                if (!state.quoteId) return;
            }
            await api(`/api/sat/slips/${state.quoteId}/mark-generated?quotationId=${state.quotationId}`,
                { method: 'POST' });
            window.location.assign(
                `/SAT/generate-slip.html?quoteId=${state.quoteId}&quotationId=${state.quotationId}&info=${state.productId}`);
        } catch (error) {
            showMessage(error.message, false);
        }
    }

    async function addToCompare() {
        if (!state.quoteId) {
            showMessage('Please save the quotation first before adding to compare.', false);
            return;
        }
        // Opens the comparison page: what each insurance company answered for the RFQ sent from Generate Slip.
        const compareId = state.quotationId || state.quoteId;
        window.location.assign(
            `/SAT/AddToCompare.html?quoteId=${encodeURIComponent(compareId)}` +
            `&quotationId=${encodeURIComponent(compareId)}&info=${encodeURIComponent(state.productId ?? '')}`);
    }

    async function placementSlip() {
        if (!state.quoteId) {
            showMessage('Please save the quotation first before generating placement slip.', false);
            return;
        }
        try {
            if (!state.quotationId || state.hasUnsavedChanges) {
                await saveQuote(null);
                if (!state.quoteId) return;
            }
            const res = await api(
                `/api/sat/slips/${state.quoteId}/mark-placement?quotationId=${state.quotationId}`,
                { method: 'POST' });
            showMessage(res?.message || 'Placement generation recorded.', true);
        } catch (error) {
            showMessage(error.message, false);
        }
    }

    function showMessage(text, isSuccess) {
        const el = $('message');
        if (!el) return;
        el.textContent = text || '';
        el.classList.toggle('success', !!isSuccess);
        el.classList.toggle('error', !isSuccess);
        el.hidden = !text;
        if (text) {
            el.scrollIntoView({ behavior: 'smooth', block: 'nearest' });
        }
    }

    function clearMessage() {
        const el = $('message');
        if (!el) return;
        el.textContent = '';
        el.hidden = true;
        el.classList.remove('success', 'error');
    }
})();