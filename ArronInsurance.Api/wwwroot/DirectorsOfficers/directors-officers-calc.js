(function () {
    'use strict';

    const currency = new Intl.NumberFormat('en-IN', {
        minimumFractionDigits: 2,
        maximumFractionDigits: 2
    });
    const gstRate = 18;
    const state = {
        options: [],
        quoteId: null,
        quotationId: null,
        quoteNumber: null,
        rowVersion: null,
        legacyPendingPriorDate: null,
        pendingPriorDateChanged: false,
        ready: false,
        saving: false,
        hasUnsavedChanges: false
    };

    document.addEventListener('DOMContentLoaded', () => {
        setLoading(true, 'Loading quotation...');
        void initialize();
    });

    async function initialize() {
        const loginName = sessionStorage.getItem('loginName') ||
            sessionStorage.getItem('welcomeUser') ||
            sessionStorage.getItem('UserID');
        if (loginName) $('welcomeUser').textContent = `Welcome ${loginName}`;

        $('logoutBtn').addEventListener('click', () => {
            sessionStorage.clear();
            localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
        });

        $('calculationForm').addEventListener('input', event => {
            if (event.target.id === 'premium') updatePremium();
            if (event.target.id === 'pendingPriorDate')
                state.pendingPriorDateChanged = true;
            state.hasUnsavedChanges = true;
        });
        $('calculationForm').addEventListener('change', () => {
            state.hasUnsavedChanges = true;
        });
        window.addEventListener('beforeunload', event => {
            if (!state.hasUnsavedChanges) return;
            event.preventDefault();
            event.returnValue = '';
        });
        $('gstIncluded').addEventListener('change', updatePremium);
        $('toggleNotes').addEventListener('click', toggleNotes);
        $('saveQuotation').addEventListener('click', () => void saveQuotation());
        $('generateSlip').addEventListener('click', () => void generateSlip());
        $('cancelQuotation').addEventListener('click', () => void cancelQuotation());

        updatePremium();
        try {
            await Promise.all([loadInsuranceCompanies(), loadOptions()]);
            const params = new URLSearchParams(window.location.search);
            const quoteId = Number(params.get('quoteId') || 0);
            const quotationId = Number(params.get('quotationId') || 0);
            if (quoteId || quotationId) {
                if (!Number.isSafeInteger(quoteId) || quoteId <= 0 ||
                    !Number.isSafeInteger(quotationId) || quotationId <= 0) {
                    throw new Error('A valid quoteId and quotationId are required to edit a D&O quotation.');
                }
                await loadQuotation(quoteId, quotationId);
            }
            state.ready = true;
            updateActionButtons();
        } catch (error) {
            showMessage(error.message);
        } finally {
            setLoading(false);
        }
    }

    async function cancelQuotation() {
        if (state.saving) return;
        const message = state.hasUnsavedChanges
            ? 'You have unsaved changes. Discard them and return to Home?'
            : 'Are you sure you want to cancel and return to Home?';
        if (!await confirmAction('Cancel Quotation', message, 'Yes, Cancel'))
            return;

        state.hasUnsavedChanges = false;
        window.location.href = '../Default.html';
    }

    function $(id) {
        return document.getElementById(id);
    }

    function setLoading(visible, message = 'Loading quotation...') {
        const progress = $('pageProgress');
        progress.hidden = !visible;
        progress.setAttribute('aria-busy', String(visible));
        if (visible)
            $('pageProgressText').textContent = message;
        $('calculationForm').setAttribute('aria-busy', String(visible));
    }

    function authHeaders() {
        const token = sessionStorage.getItem('authToken') ||
            localStorage.getItem('authToken') || '';
        const headers = token ? { Authorization: 'Bearer ' + token } : {};
        const pageLocationId = new URLSearchParams(window.location.search).get('locationId');
        const locationId = pageLocationId || sessionStorage.getItem('LocationID') ||
            sessionStorage.getItem('TempLocation') || '';
        if (locationId) headers['X-Location-Id'] = locationId;
        return headers;
    }

    async function api(url, options = {}) {
        const headers = new Headers(options.headers || {});
        Object.entries(authHeaders()).forEach(([name, value]) => headers.set(name, value));
        if (options.body && !headers.has('Content-Type'))
            headers.set('Content-Type', 'application/json');

        const response = await fetch(url, { ...options, headers });
        if (response.status === 401) {
            sessionStorage.clear();
            localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
            throw new Error('Your session has expired. Sign in again.');
        }
        if (!response.ok) {
            let message = `Request failed (${response.status}).`;
            try {
                const problem = await response.json();
                message = problem.message || problem.title || message;
            } catch (error) {
                console.warn('Unable to parse the D&O API error response.', error);
            }
            throw new Error(message);
        }
        if (response.status === 204) return null;
        return response.json();
    }

    async function loadInsuranceCompanies() {
        const result = await api('/api/common/insurance-companies');
        const companies = Array.isArray(result) ? result : result?.data;
        if (!Array.isArray(companies))
            throw new Error('The insurance company lookup returned an unexpected response.');

        const uniqueCompanies = new Map();
        companies.forEach(company => {
            const name = String(company.companyName ?? company.CompanyName ?? '').trim();
            const id = company.id ?? company.Id;
            if (name && id != null && !uniqueCompanies.has(name.toLowerCase()))
                uniqueCompanies.set(name.toLowerCase(), { id, name });
        });

        const select = $('insuranceCompany');
        select.replaceChildren(new Option('Select Insurance Company', ''));
        [...uniqueCompanies.values()]
            .sort((left, right) => left.name.localeCompare(right.name))
            .forEach(company => select.add(new Option(company.name, String(company.id))));
        if (uniqueCompanies.size === 0)
            throw new Error('No insurance companies are available.');
    }

    async function loadOptions() {
        const result = await api('/api/directors-officers/coverage-options');
        const options = Array.isArray(result) ? result : result?.data;
        if (!Array.isArray(options))
            throw new Error('The D&O add-on and coverage lookup returned an unexpected response.');
        state.options = options;
        renderOptions();
        if (state.options.length === 0)
            throw new Error('No active D&O add-on or coverage options are configured.');
    }

    function renderOptions(selectedOptions = []) {
        const selectedById = new Map(selectedOptions.map(option =>
            [Number(option.optionId), option]));
        $('addonRows').replaceChildren();
        $('coverageRows').replaceChildren();
        state.options.forEach(option => {
            const isAddon = option.category === 'AddOn';
            const row = $('optionRowTemplate').content.firstElementChild.cloneNode(true);
            const checkbox = row.querySelector('[data-option-selected]');
            const valueInput = row.querySelector('[data-option-value]');
            const nameLabel = row.querySelector('[data-option-name]');
            const saved = selectedById.get(Number(option.optionId));
            checkbox.dataset.optionId = String(option.optionId);
            valueInput.dataset.optionId = String(option.optionId);
            checkbox.checked = Boolean(saved?.selected);
            valueInput.value = saved?.value || '';
            nameLabel.textContent = option.optionName;
            checkbox.setAttribute('aria-label', option.optionName);
            valueInput.setAttribute('aria-label', `${option.optionName} value`);
            (isAddon ? $('addonRows') : $('coverageRows')).append(row);
        });
    }

    async function loadQuotation(quoteId, quotationId) {
        const quote = await api(
            `/api/directors-officers/quotations/${encodeURIComponent(quoteId)}?quotationId=${encodeURIComponent(quotationId)}`);
        const textFields = [
            'insuredName', 'insuredAddress', 'email', 'mobile', 'policyType',
            'pendingPriorDate', 'additionalInsured', 'occupation', 'territory',
            'jurisdiction', 'deductibles', 'quoteCapacity', 'placementType',
            'treatyLeadReinsurer', 'facultativeLeadReinsurer', 'riSlip',
            'intermediaryDetails', 'excessLimit', 'sideALimit', 'sideBLimit',
            'sideCLimit', 'sideDLimit', 'notes'
        ];
        const propertyById = {
            insuredAddress: 'address',
            email: 'emailAddress',
            mobile: 'mobileNumber',
            premium: 'netPremium',
            gstIncluded: 'gstIncluded'
        };
        textFields.forEach(id => {
            const property = propertyById[id] || id;
            if (quote[property] != null) $(id).value = quote[property];
        });
        const pendingPriorDate = dateInputValue(quote.pendingPriorDate);
        $('pendingPriorDate').value = pendingPriorDate;
        state.legacyPendingPriorDate = quote.pendingPriorDate && !pendingPriorDate
            ? quote.pendingPriorDate
            : null;
        state.pendingPriorDateChanged = false;
        $('insuranceCompany').value = String(quote.insuranceCompanyId);
        $('inceptionDate').value = dateInputValue(quote.inceptionDate);
        $('expiryDate').value = dateInputValue(quote.expiryDate);
        $('primaryLimit').value = quote.primaryLimit;
        $('premium').value = quote.netPremium;
        $('gstIncluded').checked = Boolean(quote.gstIncluded);
        renderOptions(quote.options || []);
        updatePremium();
        state.quoteId = quote.quoteId;
        state.quotationId = quote.quotationId;
        state.quoteNumber = quote.quoteNumber;
        state.rowVersion = quote.rowVersion;
        state.hasUnsavedChanges = false;
        updateQuoteHeading();
        updateQuotationUrl();
        updateActionButtons();
    }

    function dateInputValue(value) {
        if (!value) return '';
        return String(value).slice(0, 10);
    }

    function updatePremium() {
        const premium = readAmount($('premium').value);
        const gst = $('gstIncluded').checked ? Math.round((premium * gstRate / 100 + Number.EPSILON) * 100) / 100 : 0;
        $('totalPremium').textContent = currency.format(premium);
        $('gstAmount').textContent = currency.format(gst);
        $('premiumPayable').textContent = currency.format(premium + gst);
    }

    function readAmount(value) {
        const amount = Number(value);
        return Number.isFinite(amount) && amount >= 0 ? amount : 0;
    }

    function buildPayload() {
        const value = id => $(id).value.trim();
        const amount = id => value(id) === '' ? 0 : Number(value(id));
        const options = [...document.querySelectorAll('[data-option-selected]')].map(checkbox => ({
            optionId: Number(checkbox.dataset.optionId),
            selected: checkbox.checked,
            value: checkbox.closest('tr').querySelector('[data-option-value]').value.trim()
        }));
        const premium = amount('premium');
        const gstAmount = $('gstIncluded').checked
            ? Math.round((premium * gstRate / 100 + Number.EPSILON) * 100) / 100
            : 0;
        return {
            insuredName: value('insuredName'),
            address: value('insuredAddress'),
            emailAddress: value('email') || null,
            mobileNumber: value('mobile') || null,
            insuranceCompanyId: Number(value('insuranceCompany')),
            policyType: value('policyType'),
            pendingPriorDate: value('pendingPriorDate') || (
                state.pendingPriorDateChanged ? null : state.legacyPendingPriorDate),
            inceptionDate: value('inceptionDate'),
            expiryDate: value('expiryDate'),
            additionalInsured: value('additionalInsured') || null,
            occupation: value('occupation') || null,
            territory: value('territory') || null,
            jurisdiction: value('jurisdiction') || null,
            deductibles: value('deductibles') || null,
            quoteCapacity: value('quoteCapacity') || null,
            placementType: value('placementType') || null,
            treatyLeadReinsurer: value('treatyLeadReinsurer') || null,
            facultativeLeadReinsurer: value('facultativeLeadReinsurer') || null,
            riSlip: value('riSlip') || null,
            intermediaryDetails: value('intermediaryDetails') || null,
            primaryLimit: amount('primaryLimit'),
            excessLimit: value('excessLimit') || null,
            sideALimit: value('sideALimit') || null,
            sideBLimit: value('sideBLimit') || null,
            sideCLimit: value('sideCLimit') || null,
            sideDLimit: value('sideDLimit') || null,
            netPremium: premium,
            gstIncluded: $('gstIncluded').checked,
            gstAmount,
            grossPremiumPayable: premium + gstAmount,
            notes: value('notes') || null,
            options,
            rowVersion: state.rowVersion
        };
    }

    async function saveQuotation(showSuccess = true) {
        if (state.saving) return false;
        if (!validateRequiredFields()) return false;
        if (!state.ready) {
            showMessage('Wait for D&O lookup data to finish loading before saving.');
            return false;
        }

        state.saving = true;
        updateActionButtons();
        try {
            const payload = buildPayload();
            const isUpdate = Boolean(state.quoteId);
            const result = state.quoteId
                ? await api(`/api/directors-officers/quotations/${state.quoteId}/${state.quotationId}`, {
                    method: 'PUT',
                    body: JSON.stringify(payload)
                })
                : await api('/api/directors-officers/quotations', {
                    method: 'POST',
                    body: JSON.stringify(payload)
                });
            state.quoteId = result.quoteId;
            state.quotationId = result.quotationId;
            state.quoteNumber = result.quoteNumber;
            state.rowVersion = result.rowVersion;
            state.hasUnsavedChanges = false;
            updateQuoteHeading();
            updateQuotationUrl();
            showMessage(
                `${result.quoteNumber} ${isUpdate ? 'updated' : 'saved'} successfully.`,
                'success',
                isUpdate ? 'Quotation Updated' : 'Quotation Saved',
                showSuccess);
            return true;
        } catch (error) {
            showMessage(error.message);
            return false;
        } finally {
            state.saving = false;
            updateActionButtons();
        }
    }

    async function generateSlip() {
        if (!await confirmAction(
            'Generate Slip',
            'Save this D&O quotation and mark it as generated?',
            'Generate Slip')) return;
        if (!await saveQuotation(false)) return;
        try {
            await api(`/api/directors-officers/quotations/${state.quoteId}/${state.quotationId}/generate`, {
                method: 'POST'
            });
            state.hasUnsavedChanges = false;
            const generateUrl = new URL('directors-officers-generate-slip.html', window.location.href);
            generateUrl.searchParams.set('quoteId', String(state.quoteId));
            generateUrl.searchParams.set('quotationId', String(state.quotationId));
            const locationId = new URLSearchParams(window.location.search).get('locationId');
            if (locationId) generateUrl.searchParams.set('locationId', locationId);
            window.location.assign(generateUrl.href);
        } catch (error) {
            showMessage(error.message);
        }
    }

    function updateQuotationUrl() {
        if (!state.quoteId || !state.quotationId) return;
        const url = new URL(window.location.href);
        url.searchParams.set('quoteId', String(state.quoteId));
        url.searchParams.set('quotationId', String(state.quotationId));
        window.history.replaceState(null, '', url);
    }

    function showMessage(message, kind = 'error', title, showPopup = true) {
        const element = $('pageMessage');
        const isSuccess = kind === 'success';
        if (isSuccess) {
            element.textContent = '';
            element.hidden = true;
        } else {
            element.textContent = message;
            element.hidden = false;
            element.scrollIntoView({ behavior: 'smooth', block: 'center' });
        }

        if (!showPopup) return;
        const popupTitle = title || (isSuccess ? 'Success' : 'Cannot Continue');
        if (window.Swal) {
            window.Swal.fire({
                icon: isSuccess ? 'success' : kind === 'warning' ? 'warning' : 'error',
                title: popupTitle,
                text: message
            });
        } else {
            window.alert(`${popupTitle}: ${message}`);
        }
    }

    async function confirmAction(title, message, confirmButtonText = 'Continue') {
        if (!window.Swal) return window.confirm(message);
        const result = await window.Swal.fire({
            icon: 'question',
            title,
            text: message,
            showCancelButton: true,
            confirmButtonText,
            cancelButtonText: 'Cancel',
            confirmButtonColor: '#0739b8'
        });
        return result.isConfirmed;
    }

    function updateQuoteHeading() {
        if (state.quoteNumber)
            $('pageSubtitle').textContent = `Quotation ${state.quoteNumber}`;
    }

    function updateActionButtons() {
        $('saveQuotation').disabled = state.saving || !state.ready;
        $('saveQuotation').textContent = state.saving
            ? 'Saving...'
            : state.quoteId ? 'Update Quotation' : 'Save Quotation';
        $('generateSlip').disabled = state.saving || !state.ready;
        $('cancelQuotation').disabled = state.saving;
    }

    function validateRequiredFields() {
        const required = [
            ['insuredName', 'Name of Insured'],
            ['insuredAddress', 'Address'],
            ['insuranceCompany', 'Insurance Company'],
            ['inceptionDate', 'Inception Date'],
            ['expiryDate', 'Expiry Date'],
            ['primaryLimit', 'Primary Limit']
        ];
        const missing = required.find(([id]) => !$(id).value.trim());
        if (missing) {
            $(missing[0]).focus();
            showMessage(`${missing[1]} is required before this D&O quotation can continue.`);
            return false;
        }
        if ($('expiryDate').value < $('inceptionDate').value) {
            $('expiryDate').focus();
            showMessage('Expiry Date cannot be earlier than Inception Date.');
            return false;
        }
        if (!Number.isFinite(Number($('primaryLimit').value)) || Number($('primaryLimit').value) <= 0) {
            $('primaryLimit').focus();
            showMessage('Primary Limit must be greater than zero.');
            return false;
        }
        if ($('premium').value !== '' && (!Number.isFinite(Number($('premium').value)) || Number($('premium').value) < 0)) {
            $('premium').focus();
            showMessage('Net Premium must be zero or greater.');
            return false;
        }
        if ($('email').value.trim() && !$('email').validity.valid) {
            $('email').focus();
            showMessage('Enter a valid Email Address.');
            return false;
        }
        if ($('mobile').value.trim() && !/^\d{10}$/.test($('mobile').value.trim())) {
            $('mobile').focus();
            showMessage('Mobile Number must contain exactly 10 digits.');
            return false;
        }
        return true;
    }

    function toggleNotes() {
        const content = $('notesContent');
        const isExpanded = !content.hidden;
        content.hidden = isExpanded;
        $('toggleNotes').textContent = isExpanded ? '+' : '-';
        $('toggleNotes').setAttribute('aria-expanded', String(!isExpanded));
    }
}());
