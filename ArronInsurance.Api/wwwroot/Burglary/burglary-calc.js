(function () {
    'use strict';

    const $ = id => document.getElementById(id);
    const state = {
        locations: [],
        editingLocation: null,
        loginId: sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || '',
        entityId: 0,
        companies: [],
        selectedCompanyIds: [],
        companyRequestId: 0,
        companiesLoadedForEntity: null,
        companiesLoading: false,
        componentDefaults: [],
        quoteId: null,
        quotationId: null,
        quoteNumber: '',
        hasUnsavedChanges: false,
        isLoadingQuote: false,
        isSaving: false,
        savedLocationFileName: null
    };
    const currency = new Intl.NumberFormat('en-IN', {
        minimumFractionDigits: 2,
        maximumFractionDigits: 2
    });

    document.addEventListener('DOMContentLoaded', initialize);

    function initialize() {
        const loginId = sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || '';
        if (!loginId) {
            window.location.replace('/AdminLogin.html');
            return;
        }

        const loginName = sessionStorage.getItem('loginName') ||
            sessionStorage.getItem('welcomeUser') ||
            sessionStorage.getItem('UserID');
        if (loginName) $('welcomeUser').textContent = `Welcome ${loginName}`;

        $('logoutBtn').addEventListener('click', () => {
            sessionStorage.clear();
            localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
        });

        $('pageTitle').textContent = 'Burglary Insurance Policy';
        document.title = 'Burglary Insurance Policy - Calculation';

        state.componentDefaults = readLocationComponents();
        document.querySelectorAll('.component-enabled').forEach(input => {
            input.addEventListener('change', updatePremium);
        });
        document.querySelectorAll('.component-name, .component-description, .component-amount')
            .forEach(input => input.addEventListener('input', updatePremium));
        document.querySelectorAll('#premiumRate')
            .forEach(input => input.addEventListener('input', updatePremium));
        $('floaterEnabled').addEventListener('change', () => {
            if (!$('floaterEnabled').checked && $('locationFile').files.length) clearLocationFile();
            syncLocationFileVisibility();
            updatePremium();
        });
        $('locationNumber').addEventListener('change', () => {
            syncLocationNumberOptions();
            updatePremium();
        });
        $('locationCompany').addEventListener('change', () => {
            $('locationCompany').setCustomValidity('');
        });
        $('addLocation').addEventListener('click', addOrUpdateLocation);
        $('cancelLocationEdit').addEventListener('click', resetLocationEditor);
        $('locationRows').addEventListener('click', handleLocationAction);
        $('addCondition').addEventListener('click', () => addRepeatRow('condition'));
        $('addHypothecation').addEventListener('click', () => addRepeatRow('hypothecation'));
        $('toggleNotes').addEventListener('click', () => {
            const content = $('notesContent');
            content.hidden = !content.hidden;
            $('toggleNotes').textContent = content.hidden ? '+' : '-';
            $('toggleNotes').setAttribute('aria-expanded', String(!content.hidden));
        });
        $('normalExcessEnabled').addEventListener('change', () => {
            $('normalExcessField').hidden = !$('normalExcessEnabled').checked;
        });
        $('theftExcessEnabled').addEventListener('change', () => {
            $('theftExcessField').hidden = !$('theftExcessEnabled').checked;
        });
        $('locationFile').addEventListener('change', () => {
            const file = $('locationFile').files[0];
            if (!file) {
                clearLocationFile();
                return;
            }
            const extension = file.name.split('.').pop().toLowerCase();
            if (!['pdf', 'xls', 'xlsx'].includes(extension)) {
                clearLocationFile();
                showMessage('Only PDF and Excel (.xls, .xlsx) files are allowed.', false);
                return;
            }
            $('fileName').textContent = file.name;
            $('removeLocationFile').hidden = false;
        });
        $('downloadLocationFile').addEventListener('click', () => void downloadLocationFile());
        $('removeLocationFile').addEventListener('click', () => void removeLocationFile());
        $('saveQuotation').addEventListener('click', () => void saveQuotation());
        $('generateSlip').addEventListener('click', () => void generateSlip());
        $('cancelQuotation').addEventListener('click', () => void cancelQuotation());
        $('entity').addEventListener('change', onEntityChanged);
        $('companyControl').addEventListener('click', event => {
            if (event.target.closest('.company-chip button')) return;
            void openCompanyOptions();
            $('companySearch').focus();
        });
        $('companySearch').addEventListener('input', renderCompanyOptions);
        $('companySearch').addEventListener('focus', () => { void openCompanyOptions(); });
        $('companySearch').addEventListener('keydown', event => {
            if (event.key === 'Escape') {
                closeCompanyOptions();
                $('companySearch').blur();
            }
        });
        document.addEventListener('click', event => {
            if (!event.target.closest('.company-picker')) closeCompanyOptions();
        });
        $('calculationForm').addEventListener('reset', () => {
            window.setTimeout(resetFormState, 0);
        });
        $('calculationForm').addEventListener('input', markQuotationChanged);
        $('calculationForm').addEventListener('change', markQuotationChanged);

        initializeLocationNumbers();
        addRepeatRow('condition', false);
        syncLocationFileVisibility();
        updatePremium();
        syncCompanyValidity();
        void initializeQuotation().catch(error => showMessage(error.message, false));
    }

    async function initializeQuotation() {
        await Promise.all([loadEntities(), loadInsuranceCompanies()]);
        const params = new URLSearchParams(window.location.search);
        const quoteId = Number(params.get('quoteId') || params.get('QuoteId') || params.get('quoteid') || 0);
        const quotationId = Number(params.get('quotationId') || params.get('QuotationId') || 0);
        if (quoteId || quotationId) {
            if (!Number.isSafeInteger(quoteId) || quoteId <= 0 ||
                !Number.isSafeInteger(quotationId) || quotationId <= 0) {
                throw new Error('A valid quoteId and quotationId are required to edit a Burglary quotation.');
            }
            await loadQuotation(quoteId, quotationId);
        }
    }

    async function api(url, options = {}) {
        const token = sessionStorage.getItem('authToken') ||
            localStorage.getItem('authToken') ||
            '';
        const selectedLocationId = new URLSearchParams(window.location.search).get('locationId');
        const headers = {
            'X-Login-Id': state.loginId,
            ...(selectedLocationId ? { 'X-Location-Id': selectedLocationId } : {}),
            ...(token ? { Authorization: `Bearer ${token}` } : {})
        };
        let response;
        try {
            response = await fetch(url, {
                ...options,
                headers: { ...headers, ...(options.headers || {}) },
                credentials: 'same-origin',
                cache: 'no-store'
            });
        } catch {
            throw new Error('Unable to reach the server. Check your connection and try again.');
        }

        if (response.status === 401) {
            sessionStorage.clear();
            window.location.replace('/AdminLogin.html');
            throw new Error('Your session has expired. Please sign in again.');
        }

        if (response.status === 204) return null;

        let body;
        try {
            body = await response.json();
        } catch {
            if (response.ok) {
                throw new Error('The server returned an invalid response. Please try again or contact support.');
            }
        }
        if (!response.ok) {
            throw new Error(body?.message || body?.title || `Request failed (${response.status}).`);
        }
        return body;
    }

    async function loadEntities() {
        const result = await api('/api/master/entity/listed-entities');
        const entities = Array.isArray(result) ? result : result?.data;
        if (!Array.isArray(entities)) {
            throw new Error('The entity lookup returned an unexpected response.');
        }

        const select = $('entity');
        select.replaceChildren(new Option('-- Select Entity --', ''));
        entities.forEach(item => {
            const name = item.listedEntity ?? item.ListedEntity ?? '';
            const id = item.id ?? item.ID ?? item.Id;
            if (name && id != null) select.add(new Option(name, String(id)));
        });
        if (!entities.length) showMessage('No entities are available for this account.', false);
    }

    async function loadInsuranceCompanies() {
        const result = await api('/api/common/insurance-companies');
        const companies = Array.isArray(result) ? result : result?.data;
        if (!Array.isArray(companies)) {
            throw new Error('The insurance company lookup returned an unexpected response.');
        }

        const uniqueCompanies = new Map();
        companies.forEach(company => {
            const name = String(company.companyName ?? company.CompanyName ?? '').trim();
            const id = company.id ?? company.Id;
            if (name && id != null && !uniqueCompanies.has(name.toLowerCase())) {
                uniqueCompanies.set(name.toLowerCase(), { id, name });
            }
        });

        const select = $('insuranceCompany');
        select.replaceChildren(new Option('Select Insurance Company', ''));
        [...uniqueCompanies.values()]
            .sort((left, right) => left.name.localeCompare(right.name))
            .forEach(company => select.add(new Option(company.name, String(company.id))));
        if (uniqueCompanies.size === 0) {
            showMessage('No insurance companies are available.', false);
        }
    }

    async function loadCompanies(entityId) {
        const result = await api(`/api/common/entities/${encodeURIComponent(entityId)}/companies`);
        const companies = Array.isArray(result) ? result : result?.data;
        if (!Array.isArray(companies)) {
            throw new Error('The company lookup returned an unexpected response.');
        }
        return companies;
    }

    async function loadQuotation(quoteId, quotationId) {
        state.isLoadingQuote = true;
        updateSaveButton();
        try {
            const quote = await api(
                `/api/burglary/quotations/${encodeURIComponent(quoteId)}/${encodeURIComponent(quotationId)}`);
            state.quoteId = Number(readProp(quote, 'quoteId'));
            state.quotationId = Number(readProp(quote, 'quotationId'));
            state.quoteNumber = readProp(quote, 'quoteNumber') || '';
            state.entityId = Number(readProp(quote, 'listedEntityId') || 0);
            $('entity').value = String(state.entityId);
            if (!state.entityId || !$('entity').value) {
                throw new Error('The saved quotation refers to an entity that is no longer available.');
            }

            state.companies = await loadCompanies(state.entityId);
            state.companiesLoadedForEntity = state.entityId;
            const savedCompanies = readProp(quote, 'selectedCompanies') || [];
            state.selectedCompanyIds = savedCompanies.map(company => Number(readProp(company, 'id')));
            if (state.selectedCompanyIds.some(id =>
                !state.companies.some(company => Number(company.id ?? company.Id) === id))) {
                throw new Error('One or more saved companies are no longer available for this entity.');
            }
            renderCompanyChips();
            renderCompanyOptions();
            syncLocationCompanies();
            syncCompanyValidity();

            $('insuredName').value = readProp(quote, 'insuredName') || '';
            $('email').value = readProp(quote, 'email') || '';
            $('mobile').value = readProp(quote, 'mobile') || '';
            $('otherDetail').value = readProp(quote, 'otherDetail') || '';
            $('insuranceCompany').value = String(readProp(quote, 'insuranceCompanyId') || '');
            $('policyNumber').value = readProp(quote, 'policyNumber') || '';
            $('inceptionDate').value = dateInputValue(readProp(quote, 'inceptionDate'));
            $('expiryDate').value = dateInputValue(readProp(quote, 'expiryDate'));
            $('shortPeriod').value = readProp(quote, 'shortPeriodInsurance') == null
                ? ''
                : String(readProp(quote, 'shortPeriodInsurance'));
            $('occupancy').value = readProp(quote, 'occupancy') || '';
            $('premiumRate').value = String(readProp(quote, 'premiumRate') ?? 0);
            $('floaterEnabled').checked = Boolean(readProp(quote, 'floaterEnabled'));
            $('normalExcessEnabled').checked = Boolean(readProp(quote, 'normalExcessEnabled'));
            $('normalExcess').value = readProp(quote, 'normalExcess') || '';
            $('normalExcessField').hidden = !$('normalExcessEnabled').checked;
            $('theftExcessEnabled').checked = Boolean(readProp(quote, 'theftExcessEnabled'));
            $('theftExcess').value = readProp(quote, 'theftExcess') || '';
            $('theftExcessField').hidden = !$('theftExcessEnabled').checked;
            $('notes').value = readProp(quote, 'notes') || '';

            state.locations = (readProp(quote, 'locations') || []).map(location => ({
                id: `${readProp(quote, 'quotationId')}-${readProp(location, 'locationNumber')}`,
                number: String(readProp(location, 'locationNumber')),
                companyId: Number(readProp(location, 'companyId')),
                companyName: readProp(location, 'companyName') || '',
                premisesName: readProp(location, 'premisesName') || '',
                address: readProp(location, 'address') || '',
                components: (readProp(location, 'components') || []).map(component => ({
                    key: readProp(component, 'key'),
                    enabled: Boolean(readProp(component, 'enabled')),
                    name: readProp(component, 'name') || '',
                    description: readProp(component, 'description') || '',
                    amount: Number(readProp(component, 'amount') || 0)
                }))
            })).sort((left, right) => Number(left.number) - Number(right.number));
            renderLocations();
            resetLocationEditor();

            const clauses = new Map((readProp(quote, 'clauses') || [])
                .map(clause => [readProp(clause, 'code'), clause]));
            document.querySelectorAll('#clauseRows .clause-row').forEach((row, index) => {
                const clause = clauses.get(row.dataset.clauseCode);
                const checkbox = row.querySelector('input[type="checkbox"]');
                const value = row.querySelector('input[type="text"]');
                checkbox.checked = Boolean(clause);
                value.value = clause ? readProp(clause, 'value') || '' : '';
                row.dataset.sortOrder = clause ? String(readProp(clause, 'sortOrder')) : String(index);
            });
            setTextRows('condition', readProp(quote, 'conditions') || []);
            setTextRows('hypothecation', readProp(quote, 'hypothecations') || []);

            state.savedLocationFileName = readProp(quote, 'locationFileName') || null;
            renderLocationFile();
            syncLocationFileVisibility();
            updatePremium();
            applyPremiumTotals(quote);
            updateQuotationUrl();
            state.hasUnsavedChanges = false;
            updateSaveButton();
        } finally {
            state.isLoadingQuote = false;
            updateSaveButton();
        }
    }

    function setTextRows(type, values) {
        const listId = type === 'condition' ? 'conditionRows' : 'hypothecationRows';
        const list = $(listId);
        list.replaceChildren();
        values.forEach(item => {
            addRepeatRow(type, false);
            list.lastElementChild.querySelector('.repeat-text').value = readProp(item, 'text') || '';
        });
        if (type === 'condition' && list.children.length === 0)
            addRepeatRow('condition', false);
        if (type === 'hypothecation')
            $('hypothecationEmpty').hidden = list.children.length > 0;
    }

    function readProp(object, property) {
        if (object == null) return undefined;
        return object[property] ?? object[property[0].toUpperCase() + property.slice(1)];
    }

    function dateInputValue(value) {
        return value ? String(value).slice(0, 10) : '';
    }

    function buildQuotationRequest() {
        const selectedCompanies = state.selectedCompanyIds.map(id => {
            const company = state.companies.find(item => Number(item.id ?? item.Id) === id);
            return {
                id,
                entityName: company?.entityName ?? company?.EntityName ?? '',
                coCode: company?.coCode ?? company?.CoCode ?? ''
            };
        });
        const locations = state.locations.map(location => ({
            locationNumber: Number(location.number),
            companyId: location.companyId,
            premisesName: location.premisesName,
            address: location.address,
            components: location.components.map(component => ({
                key: component.key,
                name: component.name,
                description: component.description,
                enabled: component.enabled,
                amount: Number(component.amount) || 0
            }))
        }));
        const clauses = [...document.querySelectorAll('#clauseRows .clause-row')]
            .flatMap((row, index) => row.querySelector('input[type="checkbox"]').checked
                ? [{
                    code: row.dataset.clauseCode,
                    name: row.querySelector('span').textContent.trim(),
                    value: row.querySelector('input[type="text"]').value.trim(),
                    sortOrder: Number(row.dataset.sortOrder ?? index)
                }]
                : []);
        const textRows = selector => [...document.querySelectorAll(selector)]
            .map((row, sortOrder) => ({
                text: row.querySelector('.repeat-text').value.trim(),
                sortOrder
            }))
            .filter(row => row.text);
        const dateAtMidnightUtc = value => value ? `${value}T00:00:00Z` : null;

        return {
            listedEntityId: Number($('entity').value),
            entityName: $('entity').selectedOptions[0]?.textContent.trim() || '',
            selectedCompanies,
            insuredName: $('insuredName').value.trim(),
            email: $('email').value.trim(),
            mobile: $('mobile').value.trim(),
            otherDetail: $('otherDetail').value.trim(),
            insuranceCompanyId: Number($('insuranceCompany').value),
            policyNumber: $('policyNumber').value.trim(),
            inceptionDate: dateAtMidnightUtc($('inceptionDate').value),
            expiryDate: dateAtMidnightUtc($('expiryDate').value),
            shortPeriodInsurance: $('shortPeriod').value ? Number($('shortPeriod').value) : null,
            occupancy: $('occupancy').value.trim(),
            premiumRate: Number($('premiumRate').value),
            floaterEnabled: $('floaterEnabled').checked,
            normalExcessEnabled: $('normalExcessEnabled').checked,
            normalExcess: $('normalExcess').value.trim(),
            theftExcessEnabled: $('theftExcessEnabled').checked,
            theftExcess: $('theftExcess').value.trim(),
            locations,
            clauses,
            conditions: textRows('#conditionRows .condition-row'),
            hypothecations: textRows('#hypothecationRows .hypothecation-row'),
            notes: $('notes').value.trim()
        };
    }

    async function saveQuotation(showSuccess = true) {
        if (state.isSaving || state.isLoadingQuote) return false;
        syncCompanyValidity();
        for (const id of [
            'entity', 'companySearch', 'insuredName', 'email', 'mobile',
            'insuranceCompany', 'inceptionDate', 'expiryDate', 'premiumRate'
        ]) {
            if (!$(id).reportValidity()) return false;
        }
        if (!state.locations.length) {
            showMessage('Add at least one insured location before saving.', false);
            return false;
        }
        if (state.editingLocation || hasPendingLocation()) {
            showMessage('Add or update the current location details before saving the quotation.', false);
            return false;
        }

        const request = buildQuotationRequest();
        const isUpdate = state.quoteId !== null;
        const endpoint = isUpdate
            ? `/api/burglary/quotations/${encodeURIComponent(state.quoteId)}/${encodeURIComponent(state.quotationId)}`
            : '/api/burglary/quotations';
        state.isSaving = true;
        updateSaveButton();
        try {
            const result = await api(endpoint, {
                method: isUpdate ? 'PUT' : 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify(request)
            });
            state.quoteId = Number(readProp(result, 'quoteId'));
            state.quotationId = Number(readProp(result, 'quotationId'));
            state.quoteNumber = readProp(result, 'quoteNumber') || '';
            if (!Number.isSafeInteger(state.quoteId) || state.quoteId <= 0 ||
                !Number.isSafeInteger(state.quotationId) || state.quotationId <= 0) {
                throw new Error('The API did not return valid quotation identifiers.');
            }
            state.hasUnsavedChanges = false;
            updateQuotationUrl();
            applyPremiumTotals(result);
            state.savedLocationFileName = state.savedLocationFileName || null;

            let fileFailure = null;
            const selectedFile = $('locationFile').files[0];
            if (selectedFile) {
                try {
                    const formData = new FormData();
                    formData.append('file', selectedFile);
                    const fileResult = await api(
                        `/api/burglary/quotations/${encodeURIComponent(state.quoteId)}/${encodeURIComponent(state.quotationId)}/location-file`,
                        { method: 'POST', body: formData });
                    state.savedLocationFileName = readProp(fileResult, 'fileName') || selectedFile.name;
                    clearLocationFile();
                } catch (error) {
                    fileFailure = error.message;
                }
            }
            renderLocationFile();
            syncLocationFileVisibility();
            if (fileFailure) {
                showMessage(
                    `Quotation ${isUpdate ? 'updated' : 'saved'} (Quote Number: ${state.quoteNumber}), but the location file was not uploaded: ${fileFailure}`,
                    false,
                    'Quotation Saved, File Upload Failed');
            } else {
                const action = isUpdate ? 'Quotation updated' : 'Quotation saved';
                if (showSuccess) {
                    showMessage(
                        `${action} successfully...!!${state.quoteNumber ? ` Quote Number: ${state.quoteNumber}.` : ''}`,
                        true,
                        isUpdate ? 'Quotation Updated' : 'Quotation Saved');
                }
            }
            return true;
        } catch (error) {
            showMessage(error.message, false);
            return false;
        } finally {
            state.isSaving = false;
            updateSaveButton();
        }
    }

    function hasPendingLocation() {
        if ($('locationCompany').value || $('locationName').value.trim() || $('locationAddress').value.trim())
            return true;
        return readLocationComponents().some((component, index) => {
            const initial = state.componentDefaults[index];
            return component.enabled ||
                component.amount > 0 ||
                component.name !== initial.name ||
                component.description !== initial.description;
        });
    }

    function applyPremiumTotals(quote) {
        const outputs = [
            ['sumInsured', 'sumInsured'],
            ['basePremium', 'basePremium'],
            ['floaterPremium', 'floaterPremium'],
            ['grossPremium', 'grossPremium'],
            ['taxAmount', 'taxAmount'],
            ['premiumPayable', 'premiumPayable']
        ];
        outputs.forEach(([elementId, property]) => {
            const amount = readProp(quote, property);
            if (amount != null)
                $(elementId).textContent = formatMoney(Number(amount));
        });
    }

    function updateQuotationUrl() {
        if (!state.quoteId || !state.quotationId) return;
        const url = new URL(window.location.href);
        const parameters = new URLSearchParams({
            quoteId: String(state.quoteId),
            quotationId: String(state.quotationId)
        });
        const locationId = new URLSearchParams(window.location.search).get('locationId');
        if (locationId)
            parameters.set('locationId', locationId);
        url.search = parameters.toString();
        window.history.replaceState(null, '', url);
    }

    function updateSaveButton() {
        const button = $('saveQuotation');
        if (!button) return;
        button.disabled = state.isSaving || state.isLoadingQuote;
        button.textContent = state.isSaving
            ? (state.quoteId ? 'Updating...' : 'Saving...')
            : state.quoteId ? 'Update Quotation' : 'Save Quotation';
        $('generateSlip').disabled = state.isSaving || state.isLoadingQuote;
        $('cancelQuotation').disabled = state.isSaving || state.isLoadingQuote;
    }

    async function generateSlip() {
        if (state.isSaving || state.isLoadingQuote) return;
        if (!(await confirmAction(
            'Generate Slip',
            'Do you want to generate a slip for this quotation?'))) return;

        if (!state.quoteId || !state.quotationId || state.hasUnsavedChanges ||
            state.editingLocation || hasPendingLocation()) {
            const saved = await saveQuotation(false);
            if (!saved) return;
        }
        if (!state.quoteId || !state.quotationId) {
            showMessage('Save the quotation before generating its slip.', false);
            return;
        }
        window.location.assign(
            `/Burglary/generate-slip.html?quoteId=${encodeURIComponent(state.quoteId)}` +
            `&quotationId=${encodeURIComponent(state.quotationId)}`);
    }

    function markQuotationChanged() {
        if (state.quoteId && !state.isLoadingQuote && !state.isSaving)
            state.hasUnsavedChanges = true;
    }

    async function cancelQuotation() {
        if (state.isSaving || state.isLoadingQuote) return;
        const confirmed = await confirmAction(
            'Cancel Changes',
            state.quoteId
                ? 'Discard your changes and reload the saved quotation?'
                : 'Clear the quotation details entered on this page?');
        if (!confirmed) return;

        if (state.quoteId && state.quotationId) {
            try {
                await loadQuotation(state.quoteId, state.quotationId);
            } catch (error) {
                showMessage(error.message, false);
            }
            return;
        }

        $('calculationForm').reset();
    }

    async function confirmAction(title, message) {
        if (!window.Swal) return window.confirm(message);
        const result = await window.Swal.fire({
            icon: 'question',
            title,
            text: message,
            showCancelButton: true,
            confirmButtonText: 'Continue',
            cancelButtonText: 'Cancel',
            confirmButtonColor: '#0739b8'
        });
        return result.isConfirmed;
    }

    function onEntityChanged() {
        state.entityId = Number($('entity').value || 0);
        state.companies = [];
        state.selectedCompanyIds = [];
        state.companiesLoadedForEntity = null;
        state.companiesLoading = false;
        ++state.companyRequestId;
        $('companySearch').value = '';
        renderCompanyChips();
        syncLocationCompanies();
        renderCompanyOptions();
        closeCompanyOptions();
    }

    async function openCompanyOptions() {
        renderCompanyOptions();
        $('companyOptions').hidden = false;
        $('companySearch').setAttribute('aria-expanded', 'true');
        if (!state.entityId || state.companiesLoadedForEntity === state.entityId || state.companiesLoading) return;

        const entityId = state.entityId;
        const requestId = ++state.companyRequestId;
        state.companiesLoading = true;
        renderCompanyOptions();
        try {
            const companies = await loadCompanies(entityId);
            if (requestId !== state.companyRequestId || entityId !== state.entityId) return;
            state.companies = companies;
            state.companiesLoadedForEntity = entityId;
            renderCompanyChips();
        } catch (error) {
            if (requestId === state.companyRequestId) showMessage(error.message, false);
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
        const companies = state.companies.filter(company => {
            const name = company.entityName ?? company.EntityName ?? '';
            const code = company.coCode ?? company.CoCode ?? '';
            return `${name} ${code}`.toLowerCase().includes(filter);
        });
        container.replaceChildren();

        if (state.companiesLoading) {
            appendCompanyOptionMessage(container, 'Loading companies...');
        } else if (!state.entityId) {
            appendCompanyOptionMessage(container, 'Select an entity first.');
        } else if (!companies.length) {
            appendCompanyOptionMessage(container, state.companiesLoadedForEntity === state.entityId
                ? 'No matching companies.'
                : 'No companies available.');
        } else {
            companies.forEach(company => {
                const id = Number(company.id ?? company.Id);
                const name = company.entityName ?? company.EntityName ?? '';
                const code = company.coCode ?? company.CoCode ?? '';
                const option = document.createElement('button');
                option.type = 'button';
                option.className = 'company-option';
                option.setAttribute('role', 'option');
                option.setAttribute('aria-selected', String(state.selectedCompanyIds.includes(id)));
                option.textContent = code ? `${name} (${code})` : name;
                option.addEventListener('click', event => {
                    event.stopPropagation();
                    toggleCompany(id);
                });
                container.appendChild(option);
            });
        }
    }

    function appendCompanyOptionMessage(container, text) {
        const message = document.createElement('div');
        message.className = 'company-option company-option-message';
        message.textContent = text;
        container.appendChild(message);
    }

    function toggleCompany(id) {
        state.selectedCompanyIds = state.selectedCompanyIds.includes(id)
            ? state.selectedCompanyIds.filter(selectedId => selectedId !== id)
            : [...state.selectedCompanyIds, id];
        markQuotationChanged();
        renderCompanyChips();
        renderCompanyOptions();
        $('companySearch').focus();
    }

    function renderCompanyChips() {
        const container = $('companyChips');
        container.replaceChildren();
        $('companyControl').classList.toggle('has-companies', state.selectedCompanyIds.length > 0);

        state.selectedCompanyIds.forEach(id => {
            const company = state.companies.find(item => Number(item.id ?? item.Id) === id);
            if (!company) return;
            const name = company.entityName ?? company.EntityName ?? '';
            const code = company.coCode ?? company.CoCode ?? '';
            const chip = document.createElement('span');
            chip.className = 'company-chip';
            const remove = document.createElement('button');
            remove.type = 'button';
            remove.textContent = 'x';
            remove.setAttribute('aria-label', `Remove ${name}`);
            remove.addEventListener('click', event => {
                event.stopPropagation();
                toggleCompany(id);
            });
            const label = document.createElement('span');
            label.textContent = code ? `${name} (${code})` : name;
            chip.append(remove, label);
            container.appendChild(chip);
        });
        $('companySearch').placeholder = state.selectedCompanyIds.length > 0
            ? 'Search companies...'
            : 'Select or search Company Code / Name';
        $('insuredName').value = state.selectedCompanyIds
            .map(id => {
                const company = state.companies.find(item => Number(item.id ?? item.Id) === id);
                return company?.entityName ?? company?.EntityName ?? '';
            })
            .filter(Boolean)
            .join(', ');
        syncLocationCompanies();
        syncCompanyValidity();
    }

    function syncLocationCompanies(selectedId) {
        const select = $('locationCompany');
        if (!select) return;
        const currentId = selectedId == null ? select.value : String(selectedId);
        select.replaceChildren(new Option('Select Company', ''));
        state.selectedCompanyIds.forEach(id => {
            const company = state.companies.find(item => Number(item.id ?? item.Id) === id);
            if (!company) return;
            const name = company.entityName ?? company.EntityName ?? '';
            const code = company.coCode ?? company.CoCode ?? '';
            select.add(new Option(code ? `${name} (${code})` : name, String(id)));
        });
        if ([...select.options].some(option => option.value === currentId)) {
            select.value = currentId;
        }
        select.setCustomValidity(select.value ? '' : 'Select a company for this location.');
    }

    function syncCompanyValidity() {
        $('companySearch').setCustomValidity(state.selectedCompanyIds.length
            ? ''
            : 'Select at least one company code.');
    }

    function closeCompanyOptions() {
        $('companyOptions').hidden = true;
        $('companySearch').setAttribute('aria-expanded', 'false');
    }

    function initializeLocationNumbers() {
        const select = $('locationNumber');
        select.replaceChildren();
        syncLocationNumberOptions();
    }

    function syncLocationNumberOptions() {
        const select = $('locationNumber');
        const editingNumber = state.editingLocation?.number;
        const nextAvailable = Array.from({ length: 25 }, (_, index) => String(index + 1))
            .find(number => !state.locations.some(location => location.number === number));
        const selectedNumber = editingNumber || nextAvailable || '';
        const numbers = new Set();
        if (nextAvailable) numbers.add(nextAvailable);
        if (editingNumber) numbers.add(editingNumber);

        select.replaceChildren(new Option('Select Location', ''));
        numbers.forEach(number => select.add(new Option(`Location ${number}`, number)));
        select.value = selectedNumber;
    }

    function addOrUpdateLocation() {
        const number = $('locationNumber').value;
        const companyId = Number($('locationCompany').value || 0);
        const company = state.companies.find(item => Number(item.id ?? item.Id) === companyId);
        const companyName = company?.entityName ?? company?.EntityName ?? '';
        const premisesName = $('locationName').value.trim();
        const address = $('locationAddress').value.trim();
        if (!number || !companyId || !companyName || !premisesName || !address) {
            if (!companyId) $('locationCompany').setCustomValidity('Select a company for this location.');
            showMessage('Select a company and enter the premises name and insured location address.', false);
            return;
        }

        const duplicate = state.locations.some(location =>
            location.number === number && location.id !== state.editingLocation?.id);
        if (duplicate) {
            showMessage(`Location ${number} is already in the list.`, false);
            return;
        }

        const row = {
            id: state.editingLocation?.id ?? `${Date.now()}-${Math.random()}`,
            number,
            companyId,
            companyName,
            premisesName,
            address,
            components: readLocationComponents()
        };
        if (state.editingLocation) {
            state.locations = state.locations.map(location => location.id === row.id ? row : location);
        } else {
            if (state.locations.length >= 25) {
                showMessage('A maximum of 25 locations can be added.', false);
                return;
            }
            state.locations.push(row);
        }

        state.locations.sort((left, right) => Number(left.number) - Number(right.number));
        markQuotationChanged();
        renderLocations();
        resetLocationEditor();
        updatePremium();
        showMessage('Location updated in this page preview.', true);
    }

    function renderLocations() {
        const tbody = $('locationRows');
        tbody.replaceChildren();
        const hasOtherComponent = state.locations.some(location =>
            location.components.some(component => component.key === 'other' && component.enabled));
        $('otherLocationHeader').hidden = !hasOtherComponent;
        $('locationEmpty').hidden = state.locations.length > 0;
        $('locationTableWrap').hidden = state.locations.length === 0;
        $('locationCount').textContent = `${state.locations.length} ${state.locations.length === 1 ? 'Location' : 'Locations'}`;

        state.locations.forEach(location => {
            const row = document.createElement('tr');
            appendCell(row, location.number);
            appendCell(row, location.companyName);
            appendCell(row, location.premisesName);
            appendCell(row, location.address);
            for (const key of ['pm', 'stock', 'contents']) {
                appendCell(row, formatLocationComponent(location.components, key));
            }
            if (hasOtherComponent) {
                appendCell(row, formatLocationComponent(location.components, 'other'));
            }
            appendCell(row, formatMoney(sumLocationInsured(location.components)));
            const actions = document.createElement('td');
            const edit = document.createElement('button');
            edit.type = 'button';
            edit.className = 'location-grid-action edit';
            edit.dataset.action = 'edit';
            edit.dataset.id = location.id;
            edit.textContent = 'Edit';
            const remove = document.createElement('button');
            remove.type = 'button';
            remove.className = 'location-grid-action delete';
            remove.dataset.action = 'delete';
            remove.dataset.id = location.id;
            remove.textContent = 'Remove';
            actions.append(edit, document.createTextNode(' '), remove);
            row.append(actions);
            tbody.append(row);
        });
        syncLocationNumberOptions();
    }

    function formatLocationComponent(components, key) {
        const component = components.find(item => item.key === key);
        return component?.enabled ? formatMoney(component.amount) : '—';
    }

    function appendCell(row, value) {
        const cell = document.createElement('td');
        cell.textContent = value;
        row.append(cell);
    }

    function handleLocationAction(event) {
        const button = event.target.closest('button[data-action]');
        if (!button) return;
        const location = state.locations.find(item => item.id === button.dataset.id);
        if (!location) return;

        if (button.dataset.action === 'edit') {
            state.editingLocation = location;
            $('locationNumber').value = location.number;
            syncLocationCompanies(location.companyId);
            $('locationName').value = location.premisesName;
            $('locationAddress').value = location.address;
            writeLocationComponents(location.components);
            $('addLocation').textContent = 'Update Location';
            $('cancelLocationEdit').hidden = false;
            syncLocationNumberOptions();
            updatePremium();
            $('locationCompany').focus();
            return;
        }

        state.locations = state.locations.filter(item => item.id !== location.id);
        markQuotationChanged();
        if (state.editingLocation?.id === location.id) resetLocationEditor();
        renderLocations();
        updatePremium();
    }

    function resetLocationEditor() {
        state.editingLocation = null;
        $('locationCompany').value = '';
        $('locationCompany').setCustomValidity('');
        $('locationName').value = '';
        $('locationAddress').value = '';
        writeLocationComponents(state.componentDefaults);
        $('addLocation').textContent = 'Add Location';
        $('cancelLocationEdit').hidden = true;
        syncLocationNumberOptions();
        updatePremium();
    }

    function readLocationComponents() {
        return [...document.querySelectorAll('#componentRows tr')].map(row => ({
            key: row.dataset.component,
            enabled: row.querySelector('.component-enabled').checked,
            name: row.querySelector('.component-name')?.value ??
                row.querySelector('.component-label span')?.textContent.trim() ??
                '',
            description: row.querySelector('.component-description').value,
            amount: Number(row.querySelector('.component-amount').value) || 0
        }));
    }

    function writeLocationComponents(components) {
        const byKey = new Map((components || []).map(component => [component.key, component]));
        document.querySelectorAll('#componentRows tr').forEach(row => {
            const component = byKey.get(row.dataset.component) ||
                state.componentDefaults.find(item => item.key === row.dataset.component);
            if (!component) return;

            const enabled = row.querySelector('.component-enabled');
            enabled.checked = component.enabled;
            const name = row.querySelector('.component-name');
            if (name) name.value = component.name;
            row.querySelector('.component-description').value = component.description;
            row.querySelector('.component-amount').value = String(component.amount);
        });
        updateLocationSumInsured();
    }

    function sumLocationInsured(components) {
        return (components || []).reduce((total, component) => {
            const amount = Number(component.amount);
            return component.enabled && Number.isFinite(amount) && amount > 0
                ? total + amount
                : total;
        }, 0);
    }

    function aggregateLocationComponents() {
        const aggregate = new Map(state.componentDefaults.map(component => [
            component.key,
            { amount: 0, name: component.name, selected: false }
        ]));
        const componentsByLocation = state.locations
            .filter(location => location.id !== state.editingLocation?.id)
            .map(location => location.components);

        if ($('locationNumber').value) {
            componentsByLocation.push(readLocationComponents());
        }

        componentsByLocation.forEach(components => {
            (components || []).forEach(component => {
                if (!component.enabled) return;
                const total = aggregate.get(component.key);
                if (!total) return;
                total.selected = true;
                const amount = Number(component.amount);
                if (Number.isFinite(amount) && amount > 0) total.amount += amount;
                if (component.name.trim()) total.name = component.name.trim();
            });
        });
        return aggregate;
    }

    function updateLocationSumInsured() {
        $('locationSumInsured').textContent = formatMoney(sumLocationInsured(readLocationComponents()));
    }

    function addRepeatRow(type, shouldFocus = true) {
        const settings = {
            condition: {
                list: 'conditionRows',
                textPlaceholder: 'Enter Condition...',
            },
            hypothecation: {
                list: 'hypothecationRows',
                empty: 'hypothecationEmpty',
                textPlaceholder: 'Enter hypothecation details'
            }
        }[type];
        const list = $(settings.list);
        const row = document.createElement('div');
        row.className = type === 'condition'
            ? 'condition-row'
            : type === 'hypothecation' ? 'repeat-row hypothecation-row' : 'repeat-row';
        const text = document.createElement(type === 'hypothecation' ? 'input' : 'textarea');
        text.className = 'repeat-text';
        text.placeholder = settings.textPlaceholder;
        if (type === 'hypothecation') text.setAttribute('aria-label', 'Hypothecation details');
        if (text.tagName === 'TEXTAREA') text.rows = 2;
        row.append(text);
        const remove = document.createElement('button');
        remove.type = 'button';
        remove.className = type === 'condition' ? 'condition-remove' : 'btn repeat-remove';
        remove.textContent = type === 'condition' ? '' : 'Remove';
        if (type === 'condition') {
            remove.setAttribute('aria-label', 'Remove condition');
            remove.title = 'Remove condition';
        }
        remove.addEventListener('click', () => {
            row.remove();
            if (shouldFocus) markQuotationChanged();
            if (settings.empty) $(settings.empty).hidden = list.children.length > 0;
        });
        row.append(remove);
        list.append(row);
        if (settings.empty) $(settings.empty).hidden = true;
        if (shouldFocus) {
            markQuotationChanged();
            text.focus();
        }
    }

    function updatePremium() {
        const componentTotals = aggregateLocationComponents();
        const sumInsured = [...componentTotals.values()]
            .reduce((total, component) => total + component.amount, 0);
        componentTotals.forEach((component, key) => {
            const label = document.querySelector(`[data-component-total-label="${key}"]`);
            if (label) label.textContent = component.name;
            const amount = document.querySelector(`[data-component-total="${key}"]`);
            if (amount) amount.textContent = formatMoney(component.amount);
            const row = document.querySelector(`[data-component-total-row="${key}"]`);
            if (row && key === 'other') row.hidden = !component.selected;
        });
        const currentLocationTotal = sumLocationInsured(readLocationComponents());
        $('locationSumInsured').textContent = formatMoney(currentLocationTotal);

        const rate = Math.max(0, Number($('premiumRate').value) || 0);
        const basePremium = Math.round((sumInsured * rate / 100) * 100) / 100;
        const floaterPremium = $('floaterEnabled').checked
            ? Math.round((basePremium * 0.1) * 100) / 100
            : 0;
        const grossPremium = basePremium + floaterPremium;
        const taxAmount = Math.round((grossPremium * 0.18) * 100) / 100;

        $('sumInsured').textContent = formatMoney(sumInsured);
        $('basePremium').textContent = formatMoney(basePremium);
        $('floaterPremium').textContent = formatMoney(floaterPremium);
        $('grossPremium').textContent = formatMoney(grossPremium);
        $('taxAmount').textContent = formatMoney(taxAmount);
        $('premiumPayable').textContent = formatMoney(grossPremium + taxAmount);
    }

    function formatMoney(value) {
        return currency.format(value);
    }

    function syncLocationFileVisibility() {
        $('locationFileRow').hidden = !$('floaterEnabled').checked && !state.savedLocationFileName;
        renderLocationFile();
    }

    function clearLocationFile() {
        $('locationFile').value = '';
        renderLocationFile();
    }

    function renderLocationFile() {
        const selectedFile = $('locationFile').files[0];
        $('fileName').textContent = selectedFile?.name || state.savedLocationFileName || 'No file selected.';
        $('downloadLocationFile').hidden = !state.savedLocationFileName;
        $('removeLocationFile').hidden = !selectedFile && !state.savedLocationFileName;
    }

    async function downloadLocationFile() {
        if (!state.savedLocationFileName || !state.quoteId || !state.quotationId) return;

        const token = sessionStorage.getItem('authToken') ||
            localStorage.getItem('authToken') ||
            '';
        try {
            const response = await fetch(
                `/api/burglary/quotations/${encodeURIComponent(state.quoteId)}/${encodeURIComponent(state.quotationId)}/location-file`,
                {
                    headers: {
                        'X-Login-Id': state.loginId,
                        ...(token ? { Authorization: `Bearer ${token}` } : {})
                    },
                    credentials: 'same-origin',
                    cache: 'no-store'
                });
            if (response.status === 401) {
                sessionStorage.clear();
                window.location.replace('/AdminLogin.html');
                throw new Error('Your session has expired. Please sign in again.');
            }
            if (!response.ok) {
                let message = `Request failed (${response.status}).`;
                try {
                    const body = await response.json();
                    message = body?.message || body?.title || message;
                } catch {
                    // Keep the HTTP error when the server does not return JSON.
                }
                throw new Error(message);
            }

            const objectUrl = URL.createObjectURL(await response.blob());
            const link = document.createElement('a');
            link.href = objectUrl;
            link.download = state.savedLocationFileName;
            document.body.append(link);
            link.click();
            link.remove();
            window.setTimeout(() => URL.revokeObjectURL(objectUrl), 1000);
        } catch (error) {
            showMessage(error.message || 'Unable to download the location file.', false);
        }
    }

    async function removeLocationFile() {
        if ($('locationFile').files.length) {
            clearLocationFile();
            return;
        }
        if (!state.savedLocationFileName || !state.quoteId || !state.quotationId) return;

        try {
            await api(
                `/api/burglary/quotations/${encodeURIComponent(state.quoteId)}/${encodeURIComponent(state.quotationId)}/location-file`,
                { method: 'DELETE' });
            state.savedLocationFileName = null;
            syncLocationFileVisibility();
            showMessage('Location file removed.', true);
        } catch (error) {
            showMessage(error.message, false);
        }
    }

    function showMessage(
        message,
        success = false,
        title = success ? 'Success' : 'Cannot Save',
        showPopup = true) {
        const node = $('pageMessage');
        node.textContent = message;
        node.classList.toggle('success', success);
        node.classList.toggle('error', !success);
        node.hidden = false;
        window.clearTimeout(showMessage.timeout);
        showMessage.timeout = window.setTimeout(() => { node.hidden = true; }, 3500);
        if (!showPopup) return;

        if (window.Swal) {
            window.Swal.fire({
                icon: success ? 'success' : 'error',
                title,
                text: message
            });
        } else {
            window.alert(`${title}: ${message}`);
        }
    }

    function resetFormState() {
        state.locations = [];
        state.editingLocation = null;
        state.entityId = 0;
        state.quoteId = null;
        state.quotationId = null;
        state.quoteNumber = '';
        state.hasUnsavedChanges = false;
        state.savedLocationFileName = null;
        state.companies = [];
        state.selectedCompanyIds = [];
        state.companiesLoadedForEntity = null;
        state.companiesLoading = false;
        ++state.companyRequestId;
        $('companySearch').value = '';
        renderCompanyChips();
        renderCompanyOptions();
        closeCompanyOptions();
        renderLocations();
        resetLocationEditor();
        ['conditionRows', 'hypothecationRows'].forEach(id => $(id).replaceChildren());
        document.querySelectorAll('#clauseRows input[type="checkbox"]').forEach(input => { input.checked = false; });
        document.querySelectorAll('#clauseRows input[type="text"]').forEach(input => { input.value = ''; });
        $('notesContent').hidden = false;
        $('toggleNotes').textContent = '-';
        $('toggleNotes').setAttribute('aria-expanded', 'true');
        ['hypothecationEmpty'].forEach(id => { $(id).hidden = false; });
        addRepeatRow('condition', false);
        $('normalExcessField').hidden = !$('normalExcessEnabled').checked;
        $('theftExcessField').hidden = !$('theftExcessEnabled').checked;
        clearLocationFile();
        syncLocationFileVisibility();
        $('pageMessage').hidden = true;
        window.history.replaceState(null, '', window.location.pathname);
        updateSaveButton();
        updatePremium();
    }
}());
