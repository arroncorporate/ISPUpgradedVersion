(function () {
    'use strict';

    const $ = id => document.getElementById(id);
    const defaultOccupancy = 'Generation of electricity from Solar & Wind plants';
    const excludedInsurerWords = ['life', 'adani', 'health', 'uiic', 'hdfc general', 'testing company'];
    const draftLocationFields = new Set([
        'companySearch', 'locationNo', 'locationCompany', 'plantType', 'opsProject',
        'location', 'site', 'mwAc', 'limitInCr', 'turnoverInCr'
    ]);
    const state = {
        loginId: sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || '',
        entityId: 0,
        companies: [],
        companiesLoading: false,
        companiesLoadedForEntity: null,
        companyRequestId: 0,
        selectedCompanyIds: [],
        savedCompanyNames: [],
        locations: [],
        quoteId: null,
        quoteNumber: null,
        quotationId: null,
        slipGenerated: false,
        hasUnsavedChanges: false,
        isLoadingQuote: false
    };

    document.addEventListener('DOMContentLoaded', initialize);

    // CLONE MODE (?clone=1): the existing quotation is loaded into the form but kept as a NEW record
    // (no quoteId / quotationId / location ids), so "Save Quotation" inserts a new quotation.
    function isCloneMode() {
        const c = String(new URLSearchParams(window.location.search).get('clone') ?? '').toLowerCase();
        return c === '1' || c === 'true';
    }

    async function initialize() {
        if (!state.loginId) {
            window.location.replace('/AdminLogin.html');
            return;
        }

        $('welcomeUser').textContent =
            sessionStorage.getItem('loginName') ||
            sessionStorage.getItem('welcomeUser') ||
            sessionStorage.getItem('UserID') ||
            'Welcome';
        $('logoutBtn').addEventListener('click', () => {
            sessionStorage.clear();
            window.location.replace('/AdminLogin.html');
        });

        bindEvents();
        renderLocationNumbers();
        renderLocations();
        resetLocationForm();
        calculatePremium();

        try {
            await Promise.all([
                loadEntities(),
                loadInsuranceCompanies(),
                loadChecklist('Clause', 'clauses'),
                loadChecklist('SpecialRequirement', 'specialRequirements')
            ]);

            const params = new URLSearchParams(window.location.search);
            const quoteId = Number(params.get('quoteId') || 0);
            const quotationId = Number(params.get('quotationId') || 0);
            state.slipGenerated = params.get('slipGenerated') === 'true';
            if (quoteId > 0) {
                await loadQuote(quoteId, quotationId > 0 ? quotationId : null);
                if (isCloneMode()) {                      // CLONE = INSERT mode
                    state.quoteId = null;
                    state.quotationId = null;
                    state.quoteNumber = null;
                    state.slipGenerated = false;
                    $('saveQuote').textContent = 'Save Quotation';
                }
            }
        } catch (error) {
            showMessage(error.message, false);
        }
    }

    function bindEvents() {
        $('entity').addEventListener('change', onEntityChanged);
        $('companyControl').addEventListener('click', event => {
            if (event.target.closest('.cgl-chip button')) return;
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
            if (!event.target.closest('.cgl-company-picker')) {
                closeCompanyOptions();
            }
        });
        $('locationNo').addEventListener('change', loadLocationForm);
        $('locationCompany').addEventListener('focus', () => {
            void loadCompaniesForSelectedEntity().catch(error => showMessage(error.message, false));
        });
        $('saveLocation').addEventListener('click', saveLocation);
        $('cancelLocationEdit').addEventListener('click', resetLocationForm);
        $('locationRows').addEventListener('click', onLocationAction);
        $('netPremium').addEventListener('input', calculatePremium);
        $('applyGst').addEventListener('change', calculatePremium);
        $('notesToggle').addEventListener('click', toggleNotes);
        $('premiumForm').addEventListener('submit', saveQuote);
        $('premiumForm').addEventListener('input', onQuoteFieldChanged);
        $('premiumForm').addEventListener('change', onQuoteFieldChanged);
        $('generateSlip').addEventListener('click', event => {
            event.preventDefault();
            if (!window.confirm('Do you want to generate a slip for this quotation?')) return;
            void generateSlip();
        });
    }

    async function generateSlip() {
        try {
            if (state.quoteId && state.quotationId && !state.hasUnsavedChanges) {
                navigateToSlip();
                return;
            }
            await saveQuote(null, true);
        } catch (error) {
            showMessage(error.message, false);
        }
    }

    function onQuoteFieldChanged(event) {
        if (state.quoteId && !state.isLoadingQuote && !draftLocationFields.has(event.target.id)) {
            state.hasUnsavedChanges = true;
        }
    }

    function markQuoteChanged() {
        if (state.quoteId && !state.isLoadingQuote) {
            state.hasUnsavedChanges = true;
        }
    }

    function navigateToSlip() {
        window.location.assign(
            `/CGL/generate-slip.html?quoteId=${encodeURIComponent(state.quoteId)}&quotationId=${encodeURIComponent(state.quotationId)}&slipGenerated=${state.slipGenerated}`);
    }

    // async function api(url, options) {
    //     const headers = {
    //         'X-Login-Id': state.loginId,
    //         ...(options && options.headers ? options.headers : {})
    //     };
    //     const response = await fetch(url, { ...options, headers });
    //     const body = await response.json().catch(() => null);
    //     if (!response.ok) {
    //         throw new Error(body?.message || body?.title || `Request failed (${response.status}).`);
    //     }
    //     return body;
    // }HZ

    async function api(url, options = {}) {

        const token = sessionStorage.getItem('authToken') || '';

        const headers = {
            'X-Login-Id': state.loginId,

            ...(token
                ? { 'Authorization': `Bearer ${token}` }
                : {}),

            ...(options.headers || {})
        };

        const response = await fetch(url, {
            ...options,
            headers
        });

        const body = await response.json().catch(() => null);

        if (response.status === 401) {
            sessionStorage.clear();
            window.location.replace('/AdminLogin.html');
            return;
        }

        if (!response.ok) {
            throw new Error(
                body?.message ||
                body?.title ||
                `Request failed (${response.status}).`
            );
        }

        return body;
    }

    async function loadEntities() {
        const result = await api('/api/master/entity/listed-entities');
        const entities = Array.isArray(result) ? result : (result?.data || []);
        const select = $('entity');
        select.replaceChildren(new Option('-- Select Entity --', ''));
        entities.forEach(item => {
            select.add(new Option(item.listedEntity ?? item.ListedEntity ?? '', item.id ?? item.ID ?? item.Id));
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
                    unique.set(key, {
                        id: company.id ?? company.Id,
                        name
                    });
                }
            });

        const select = $('insuranceCompany');
        select.replaceChildren(new Option('Select', ''));
        [...unique.values()]
            .sort((left, right) => left.name.localeCompare(right.name))
            .forEach(company => select.add(new Option(company.name, company.id)));
    }

    async function loadChecklist(type, elementId) {
        const result = await api(`/api/cgl/lookups/clauses?type=${encodeURIComponent(type)}`);
        const items = Array.isArray(result) ? result : (result?.data || []);
        const container = $(elementId);
        container.replaceChildren();
        if (items.length === 0) {
            container.innerHTML = '<span class="cgl-empty">No items available.</span>';
            return;
        }

        items.forEach(item => {
            const label = document.createElement('label');
            label.className = 'cgl-check-item';
            const checkbox = document.createElement('input');
            checkbox.type = 'checkbox';
            checkbox.value = item.id ?? item.Id;
            const text = document.createElement('span');
            text.textContent = item.itemText ?? item.ItemText ?? '';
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
        state.locations = [];
        $('insuredName').value = '';
        renderCompanyChips();
        renderLocations();
        updateLocationCompanies();
        resetLocationForm();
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
            renderCompanyChips();
            updateLocationCompanies();
        } finally {
            if (requestId === state.companyRequestId) {
                state.companiesLoading = false;
                renderCompanyOptions();
            }
        }
    }

    function renderCompanyOptions() {
        const container = $('companyOptions');
        const filter = $('companySearch').value.trim().toLowerCase();
        const available = state.companies.filter(company => {
            const id = Number(company.id ?? company.Id);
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
            addOptionMessage(container, state.companiesLoadedForEntity === state.entityId
                ? 'No matching companies.'
                : 'Open the company list to load companies.');
        } else {
            available.forEach(company => {
                const id = Number(company.id ?? company.Id);
                const name = company.entityName ?? company.EntityName ?? '';
                const code = company.coCode ?? company.CoCode ?? '';
                const button = document.createElement('button');
                button.type = 'button';
                button.className = 'cgl-company-option';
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

    function openCompanyOptions() {
        renderCompanyOptions();
        $('companyOptions').hidden = false;
        $('companySearch').setAttribute('aria-expanded', 'true');
        return loadCompaniesForSelectedEntity().catch(error => {
            showMessage(error.message, false);
        });
    }

    function closeCompanyOptions() {
        $('companyOptions').hidden = true;
        $('companySearch').setAttribute('aria-expanded', 'false');
    }

    function addOptionMessage(container, text) {
        const message = document.createElement('div');
        message.className = 'cgl-company-option cgl-empty';
        message.textContent = text;
        container.appendChild(message);
    }

    function toggleCompany(id) {
        if (state.selectedCompanyIds.includes(id)) {
            state.selectedCompanyIds = state.selectedCompanyIds.filter(selectedId => selectedId !== id);
        } else {
            state.selectedCompanyIds.push(id);
        }
        state.savedCompanyNames = state.selectedCompanyIds.map(selectedId => {
            const company = state.companies.find(item => Number(item.id ?? item.Id) === selectedId);
            return company?.entityName ?? company?.EntityName ?? '';
        });
        markQuoteChanged();
        updateInsuredName();
        renderCompanyChips();
        updateLocationCompanies();
        renderCompanyOptions();
        $('companySearch').focus();
    }

    function renderCompanyChips() {
        const container = $('companyChips');
        const control = $('companyControl');
        container.replaceChildren();
        control.classList.toggle('has-companies', state.selectedCompanyIds.length > 0);
        $('companySearch').placeholder = state.selectedCompanyIds.length > 0
            ? 'Search companies...'
            : 'Select or search Company Code / Name';
        if (state.selectedCompanyIds.length === 0) {
            return;
        }

        state.selectedCompanyIds.forEach(id => {
            const index = state.selectedCompanyIds.indexOf(id);
            const company = state.companies.find(item => Number(item.id ?? item.Id) === id);
            const name = company?.entityName ?? company?.EntityName ?? state.savedCompanyNames[index] ?? '';
            const code = company?.coCode ?? company?.CoCode ?? '';
            const chip = document.createElement('span');
            chip.className = 'cgl-chip';
            const label = document.createElement('span');
            label.textContent = name ? (code ? `${name} (${code})` : name) : `Company ${id}`;
            const remove = document.createElement('button');
            remove.type = 'button';
            remove.textContent = 'x';
            remove.setAttribute('aria-label', `Remove ${name}`);
            remove.addEventListener('click', () => removeCompany(id));
            chip.append(remove, label);
            container.appendChild(chip);
        });
    }

    function removeCompany(id) {
        if (state.locations.some(location => location.entityMigrationMasterId === id)) {
            showMessage('Remove or reassign the locations for this company before removing it from the company list.', false);
            return;
        }
        state.selectedCompanyIds = state.selectedCompanyIds.filter(selectedId => selectedId !== id);
        state.savedCompanyNames = state.selectedCompanyIds.map(selectedId => {
            const company = state.companies.find(item => Number(item.id ?? item.Id) === selectedId);
            return company?.entityName ?? company?.EntityName ?? '';
        });
        markQuoteChanged();
        updateInsuredName();
        renderCompanyChips();
        updateLocationCompanies();
        renderCompanyOptions();
    }

    function updateInsuredName() {
        $('insuredName').value = state.selectedCompanyIds.map(id => {
            const company = state.companies.find(item => Number(item.id ?? item.Id) === id);
            return company?.entityName ?? company?.EntityName ?? '';
        }).filter(Boolean).join(', ');
    }

    function updateLocationCompanies(selectedId) {
        const select = $('locationCompany');
        const current = selectedId == null ? select.value : String(selectedId);
        select.replaceChildren(new Option('Select', ''));
        state.selectedCompanyIds.forEach(id => {
            const company = state.companies.find(item => Number(item.id ?? item.Id) === id);
            if (!company) return;
            const name = company.entityName ?? company.EntityName ?? '';
            const code = company.coCode ?? company.CoCode ?? '';
            select.add(new Option(`${name} (${code})`, id));
        });
        if ([...select.options].some(option => option.value === current)) {
            select.value = current;
        }
    }

    function renderLocationNumbers(selectedNumber) {
        const select = $('locationNo');
        const current = selectedNumber || Number(select.value || 1);
        select.replaceChildren();
        for (let number = 1; number <= 25; number += 1) {
            select.add(new Option(`Location ${number}`, String(number)));
        }
        select.value = String(current);
    }

    function getLocationCompanyName(id) {
        const company = state.companies.find(item => Number(item.id ?? item.Id) === Number(id));
        return company
            ? `${company.entityName ?? company.EntityName ?? ''} (${company.coCode ?? company.CoCode ?? ''})`
            : '';
    }

    function loadLocationForm() {
        const number = Number($('locationNo').value);
        const row = state.locations.find(location => location.locationNo === number);
        if (!row) {
            resetLocationForm(false);
            return;
        }
        updateLocationCompanies(row.entityMigrationMasterId);
        $('plantType').value = row.typeOfPlant || '';
        $('opsProject').value = row.opsProject || '';
        $('location').value = row.location || '';
        $('site').value = row.site || '';
        $('mwAc').value = row.mwAc ?? '';
        $('limitInCr').value = row.limitInCr ?? '';
        $('turnoverInCr').value = row.annualTurnoverInCr ?? '';
        $('saveLocation').textContent = 'Update Location';
    }

    function resetLocationForm(resetNumber = true) {
        if (resetNumber) {
            const next = Array.from({ length: 25 }, (_, index) => index + 1)
                .find(number => !state.locations.some(location => location.locationNo === number));
            renderLocationNumbers(next || 25);
        }
        updateLocationCompanies('');
        $('plantType').value = 'Solar';
        $('opsProject').value = 'Operational';
        $('location').value = '';
        $('site').value = '';
        $('mwAc').value = '';
        $('limitInCr').value = '';
        $('turnoverInCr').value = '';
        $('saveLocation').textContent = 'Add Location';
    }

    function saveLocation() {
        const entityMigrationMasterId = Number($('locationCompany').value || 0);
        if (!entityMigrationMasterId) {
            showMessage('Please select a Company Name for the location.', false);
            return;
        }
        const numericValues = ['mwAc', 'limitInCr', 'turnoverInCr'];
        for (const id of numericValues) {
            const value = $(id).value.trim();
            if (value !== '' && Number(value) === 0) {
                showMessage('MW-AC, Limit and Annual Turnover cannot be 0 - leave the field blank instead if it does not apply.', false);
                return;
            }
            if (value !== '' && !Number.isFinite(Number(value))) {
                showMessage('Enter a valid number for MW-AC, Limit and Annual Turnover.', false);
                return;
            }
        }

        const locationNo = Number($('locationNo').value);
        const existing = state.locations.find(location => location.locationNo === locationNo);
        const row = {
            id: existing?.id ?? null,
            locationNo,
            entityMigrationMasterId,
            entityName: getLocationCompanyName(entityMigrationMasterId).replace(/\s+\([^)]*\)$/, ''),
            typeOfPlant: $('plantType').value.trim(),
            opsProject: $('opsProject').value.trim(),
            location: $('location').value.trim(),
            site: $('site').value.trim(),
            mwAc: optionalNumber('mwAc'),
            limitInCr: optionalNumber('limitInCr'),
            annualTurnoverInCr: optionalNumber('turnoverInCr')
        };

        if (!existing && state.locations.length >= 25) {
            showMessage('Maximum 25 locations can be added.', false);
            return;
        }
        if (existing) {
            state.locations = state.locations.map(location => location.locationNo === locationNo ? row : location);
        } else {
            state.locations.push(row);
        }
        markQuoteChanged();
        renderLocations();
        recalculateSumInsured();
        resetLocationForm();
        clearMessage();
    }

    function optionalNumber(id) {
        const value = $(id).value.trim();
        return value === '' ? null : Number(value);
    }

    function onLocationAction(event) {
        const button = event.target.closest('button[data-action]');
        if (!button) return;
        const number = Number(button.dataset.locationNo);
        if (button.dataset.action === 'edit') {
            renderLocationNumbers(number);
            loadLocationForm();
        } else if (button.dataset.action === 'remove') {
            if (!window.confirm('Remove this location?')) return;
            state.locations = state.locations.filter(location => location.locationNo !== number);
            markQuoteChanged();
            renderLocations();
            recalculateSumInsured();
            resetLocationForm();
        }
    }

    function renderLocations() {
        const tbody = $('locationRows');
        tbody.replaceChildren();
        const rows = [...state.locations].sort((left, right) => left.locationNo - right.locationNo);
        $('locationCount').textContent = `${rows.length} ${rows.length === 1 ? 'Location' : 'Locations'}`;
        $('locationEmpty').hidden = rows.length > 0;
        $('locationRows').closest('.cgl-table-wrap').hidden = rows.length === 0;

        rows.forEach(row => {
            const tr = document.createElement('tr');
            const values = [
                row.locationNo, row.entityName, row.typeOfPlant, row.opsProject, row.location,
                row.site, row.mwAc ?? '', row.limitInCr ?? '', row.annualTurnoverInCr ?? ''
            ];
            values.forEach(value => {
                const td = document.createElement('td');
                td.textContent = value ?? '';
                tr.appendChild(td);
            });
            const actions = document.createElement('td');
            actions.append(
                createLocationAction('edit', row.locationNo, 'Edit', 'edit'),
                createLocationAction('remove', row.locationNo, 'Remove', 'delete')
            );
            tr.appendChild(actions);
            tbody.appendChild(tr);
        });
    }

    function createLocationAction(action, number, text, cssClass) {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = `cgl-grid-action ${cssClass}`;
        button.dataset.action = action;
        button.dataset.locationNo = String(number);
        button.textContent = text;
        return button;
    }

    function recalculateSumInsured() {
        const sum = state.locations.reduce((total, location) => total + (location.limitInCr || 0), 0);
        $('sumInsured').value = sum.toFixed(2).replace(/\.?0+$/, '') || '0';
    }

    function calculatePremium() {
        const net = Number($('netPremium').value) || 0;
        const gst = $('applyGst').checked ? calculateGst(net) : 0;
        $('gstAmount').textContent = formatAmount(gst);
        $('grossPremium').textContent = formatAmount(net + gst);
    }

    function calculateGst(netPremium) {
        const premiumInCents = Math.round(netPremium * 100);
        const gstCentsNumerator = premiumInCents * 18;
        const wholeCents = Math.floor(gstCentsNumerator / 100);
        const remainder = gstCentsNumerator % 100;
        const roundedCents = wholeCents +
            (remainder > 50 || (remainder === 50 && wholeCents % 2 === 1) ? 1 : 0);
        return roundedCents / 100;
    }

    function formatAmount(value) {
        return Number(value || 0).toFixed(2).replace(/\.?0+$/, '') || '0';
    }

    function toggleNotes() {
        const body = $('notesBody');
        const open = body.hidden;
        body.hidden = !open;
        $('notesToggle').setAttribute('aria-expanded', String(open));
        $('notesToggleIcon').textContent = open ? '-' : '+';
    }

    async function loadQuote(quoteId, quotationId) {
        state.isLoadingQuote = true;
        try {
            const query = quotationId ? `?quotationId=${encodeURIComponent(quotationId)}` : '';
            const quote = await api(
                `/api/cgl/view-cgl-quotation/${encodeURIComponent(quoteId)}${query}`);
            state.quoteId = quote.quoteId ?? quote.QuoteId;
            state.quoteNumber = quote.quoteNumber ?? quote.QuoteNumber ?? null;
            state.quotationId = quote.quotationId ?? quote.QuotationId ?? null;
            $('entity').value = quote.groupId ?? quote.GroupId ?? '';
            onEntityChanged();

            const quoteCompanies = quote.selectedEntityIds ?? quote.SelectedEntityIds ?? [];
            state.selectedCompanyIds = quoteCompanies.map(Number);
            const savedInsuredName = quote.insuredName ?? quote.InsuredName ?? '';
            const savedCompanyNames = savedInsuredName.split(',').map(name => name.trim());
            state.savedCompanyNames = state.selectedCompanyIds.length === 1
                ? [savedInsuredName]
                : savedCompanyNames.length === state.selectedCompanyIds.length ? savedCompanyNames : [];
            renderCompanyChips();
            updateLocationCompanies();

            $('insuredName').value = savedInsuredName;
            $('address').value = quote.address ?? quote.Address ?? '';
            $('email').value = quote.emailAddress ?? quote.EmailAddress ?? '';
            $('mobile').value = quote.mobileNo ?? quote.MobileNo ?? '';
            $('insuranceCompany').value = quote.insuranceCompanyId ?? quote.InsuranceCompanyId ?? '';
            $('occupancy').value = quote.occupancy ?? quote.Occupancy ?? defaultOccupancy;
            $('inceptionDate').value = dateInputValue(quote.inceptionDate ?? quote.InceptionDate);
            $('expiryDate').value = dateInputValue(quote.expiryDate ?? quote.ExpiryDate);
            $('sumInsured').value = quote.sumInsured ?? quote.SumInsured ?? 0;
            $('netPremium').value = quote.netPremium ?? quote.NetPremium ?? 0;
            $('applyGst').checked = quote.isGSTApplicable ?? quote.IsGSTApplicable ?? false;
            $('notes').value = quote.notes ?? quote.Notes ?? '';
            if ($('notes').value) toggleNotes();
            checkItems('clauses', quote.clauseIds ?? quote.ClauseIds ?? []);
            checkItems('specialRequirements', quote.specialRequirementIds ?? quote.SpecialRequirementIds ?? []);

            state.locations = (quote.locations ?? quote.Locations ?? []).map(location => ({
                id: isCloneMode() ? null : (location.id ?? location.Id),
                locationNo: Number(location.locationNo ?? location.LocationNo),
                entityMigrationMasterId: Number(location.entityMigrationMasterId ?? location.EntityMigrationMasterId),
                entityName: location.entityName ?? location.EntityName ?? '',
                typeOfPlant: location.typeOfPlant ?? location.TypeOfPlant ?? '',
                opsProject: location.opsProject ?? location.OpsProject ?? '',
                location: location.location ?? location.Location ?? '',
                site: location.site ?? location.Site ?? '',
                mwAc: location.mwAc ?? location.MwAc ?? null,
                limitInCr: location.limitInCr ?? location.LimitInCr ?? null,
                annualTurnoverInCr: location.annualTurnoverInCr ?? location.AnnualTurnoverInCr ?? null
            }));
            renderLocations();
            renderLocationNumbers();
            resetLocationForm();
            calculatePremium();
            if (isCloneMode()) {
                // CLONE: keep every value, but detach from the source record so Save inserts a NEW quotation
                state.quoteId = null;
                state.quotationId = null;
                state.quoteNumber = null;
                state.slipGenerated = false;
                $('saveQuote').textContent = 'Save Quotation';
                state.hasUnsavedChanges = false;
                showMessage('Clone mode: values are copied from the existing quotation. Click Save Quotation to create a NEW quotation; the original will not be changed.', true, true);   // green line only, no popup
                return;
            }
            $('saveQuote').textContent = 'Update Quotation';
            state.hasUnsavedChanges = false;
        } finally {
            state.isLoadingQuote = false;
        }
    }

    function dateInputValue(value) {
        if (!value) return '';
        return String(value).slice(0, 10);
    }

    function checkItems(containerId, ids) {
        const selected = new Set(ids.map(Number));
        $(containerId).querySelectorAll('input[type="checkbox"]').forEach(input => {
            input.checked = selected.has(Number(input.value));
        });
    }

    async function saveQuote(event, generateSlip = false) {
        if (event) event.preventDefault();
        clearMessage();
        if (state.isLoadingQuote) return;

        const form = $('premiumForm');
        if (!form.reportValidity()) return;
        if (!state.entityId || state.selectedCompanyIds.length === 0 || !$('insuredName').value.trim()) {
            showMessage('Please select an Entity and at least one Company code to set the Insured Name.', false);
            return;
        }
        if (!/^\d{10}$/.test($('mobile').value.trim())) {
            showMessage('Enter a valid 10-digit Mobile Number.', false);
            return;
        }
        if ($('expiryDate').value <= $('inceptionDate').value) {
            showMessage('Expiry Date must be after Inception Date.', false);
            return;
        }

        const netPremium = Number($('netPremium').value);
        const sumInsured = Number($('sumInsured').value);
        if (!(netPremium > 0) || !(sumInsured > 0)) {
            showMessage('Sum Insured and Net Premium must be greater than zero.', false);
            return;
        }
        const gstApplicable = $('applyGst').checked;
        const gstAmount = gstApplicable ? calculateGst(netPremium) : 0;
        const payload = {
            quoteId: state.quoteId,
            quotationId: state.quotationId,
            groupId: state.entityId,
            insuredName: $('insuredName').value.trim(),
            address: $('address').value.trim(),
            emailAddress: $('email').value.trim(),
            mobileNo: $('mobile').value.trim(),
            insuranceCompanyId: Number($('insuranceCompany').value),
            occupancy: $('occupancy').value.trim() || defaultOccupancy,
            inceptionDate: $('inceptionDate').value,
            expiryDate: $('expiryDate').value,
            sumInsured,
            netPremium,
            isGSTApplicable: gstApplicable,
            gstPercent: gstApplicable ? 18 : null,
            gstAmount,
            grossPremiumPayable: netPremium + gstAmount,
            notes: $('notes').value.trim(),
            clauseIds: checkedIds('clauses'),
            specialRequirementIds: checkedIds('specialRequirements'),
            selectedEntityIds: state.selectedCompanyIds,
            locations: state.locations.map(location => ({
                id: location.id,
                locationNo: location.locationNo,
                entityMigrationMasterId: location.entityMigrationMasterId,
                typeOfPlant: location.typeOfPlant,
                opsProject: location.opsProject,
                location: location.location,
                site: location.site,
                mwAc: location.mwAc,
                limitInCr: location.limitInCr,
                annualTurnoverInCr: location.annualTurnoverInCr
            }))
        };

        setSaving(true);
        const isUpdate = state.quoteId !== null;
        const savedFromClone = isCloneMode();            // clone save: show only the green line, no popup box
        const quoteWasModified = state.hasUnsavedChanges;
        const previousQuotationId = state.quotationId;
        const endpoint = isUpdate
            ? '/api/cgl/update-quotation'
            : '/api/cgl/save-quotation';
        try {
            const result = await api(endpoint, {
                method: isUpdate ? 'PUT' : 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify(payload)
            });
            state.quoteId = result.quoteId ?? result.QuoteId;
            state.quoteNumber = result.quoteNumber ?? result.QuoteNumber;
            state.quotationId = result.quotationId ?? result.QuotationId;
            state.slipGenerated = isUpdate &&
                !quoteWasModified &&
                Number(previousQuotationId) === Number(state.quotationId) &&
                state.slipGenerated;
            if (!state.slipGenerated && previousQuotationId) {
                try {
                    localStorage.removeItem(
                        `cgl-slip-generated:${state.quoteId}:${previousQuotationId}`);
                } catch (error) {
                    console.warn('Unable to clear cached CGL slip status.', error);
                }
            }
            state.hasUnsavedChanges = false;
            $('saveQuote').textContent = 'Update Quotation';
            const url = new URL(window.location.href);
            url.searchParams.set('quoteId', state.quoteId);
            url.searchParams.set('quotationId', state.quotationId);
            url.searchParams.set('slipGenerated', String(state.slipGenerated));
            url.searchParams.delete('clone');                 // saved clone is now a normal quotation
            window.history.replaceState(null, '', url);

            const quoteNumberMessage = state.quoteNumber
                ? ` Quote Number: ${state.quoteNumber}.`
                : '';
            if (generateSlip) {
                navigateToSlip();
            } else {
                showMessage(
                    `${isUpdate ? 'Quotation updated' : 'Quotation saved'} successfully...!!${quoteNumberMessage}`,
                    true,
                    savedFromClone);
            }
        } catch (error) {
            showMessage(error.message, false);
        } finally {
            setSaving(false);
        }
    }

    function checkedIds(containerId) {
        return [...$(containerId).querySelectorAll('input[type="checkbox"]:checked')]
            .map(input => Number(input.value));
    }

    function setSaving(isSaving) {
        $('saveQuote').disabled = isSaving;
        $('generateSlip').disabled = isSaving;
        $('saveQuote').textContent = isSaving
            ? 'Saving...'
            : state.quoteId ? 'Update Quotation' : 'Save Quotation';
    }

    function showMessage(text, success, inlineOnly = false) {
        const message = $('message');
        message.textContent = text;
        message.className = `cgl-message ${success ? 'success' : 'error'}`;
        message.hidden = false;
        message.scrollIntoView({ behavior: 'smooth', block: 'nearest' });

        if (inlineOnly) return;                           // green/red line only, no popup box

        const title = success ? 'Success' : 'Cannot Save';
        if (window.Swal) {
            window.Swal.fire({
                icon: success ? 'success' : 'error',
                title,
                text
            });
        } else {
            window.alert(`${title}: ${text}`);
        }
    }

    function clearMessage() {
        const message = $('message');
        message.textContent = '';
        message.hidden = true;
        message.className = 'cgl-message';
    }
})();