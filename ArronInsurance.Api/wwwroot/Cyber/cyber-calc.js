(function () {
    'use strict';

    const state = {
        options: [],
        quoteId: null,
        quotationId: null,
        quoteNumber: null,
        status: 'Draft',
        rowVersion: null,
        revenueFile: null,
        pendingRevenueFile: null,
        limitOfLiabilityNeedsReview: false,
        ready: false,
        saving: false,
        hasUnsavedChanges: false
    };

    document.addEventListener('DOMContentLoaded', initialize);

    async function initialize() {
        const form = $('cyberCalculationForm');
        if (!form) return;
        const loadingStartedAt = performance.now();

        const loginName = sessionStorage.getItem('loginName') ||
            sessionStorage.getItem('welcomeUser') ||
            sessionStorage.getItem('UserID');
        if (loginName) $('welcomeUser').textContent = `Welcome ${loginName}`;

        $('logoutBtn').addEventListener('click', function () {
            sessionStorage.clear();
            localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
        });

        form.addEventListener('input', function (event) {
            if (event.target === formControl('limitOfLiability'))
                state.limitOfLiabilityNeedsReview = false;
            if (event.target === formControl('netPremium'))
                updatePremiumSummary();
            markChanged();
        });
        form.addEventListener('change', function (event) {
            if (event.target === $('revenueFile')) {
                state.pendingRevenueFile = event.target.files[0] || null;
                state.hasUnsavedChanges = Boolean(state.pendingRevenueFile) || state.hasUnsavedChanges;
                updateRevenueFileControls();
                return;
            }
            if (event.target === formControl('gstIncluded'))
                updatePremiumSummary();
            markChanged();
        });
        form.addEventListener('submit', function (event) {
            event.preventDefault();
        });
        $('saveQuotation').addEventListener('click', function () {
            void saveQuotation();
        });
        $('generateSlip').addEventListener('click', function () {
            void generateSlip();
        });
        $('cancelQuotation').addEventListener('click', function () {
            void cancelQuotation();
        });
        $('downloadRevenueFile').addEventListener('click', function () {
            void downloadRevenueFile();
        });
        $('deleteRevenueFile').addEventListener('click', function () {
            void deleteRevenueFile();
        });
        window.addEventListener('beforeunload', function (event) {
            if (!state.hasUnsavedChanges) return;
            event.preventDefault();
            event.returnValue = '';
        });

        initializeMainSectionDetails(form);
        renderOptions();
        updateActionButtons();
        setLoading(true);
        try {
            await Promise.all([loadInsuranceCompanies(), loadOptions()]);
            const params = new URLSearchParams(window.location.search);
            const quoteId = Number(params.get('quoteId') || 0);
            const quotationId = Number(params.get('quotationId') || 0);
            if (quoteId || quotationId) {
                if (!Number.isSafeInteger(quoteId) || quoteId <= 0 ||
                    !Number.isSafeInteger(quotationId) || quotationId <= 0) {
                    throw new Error('Valid quoteId and quotationId values are required.');
                }
                await loadQuotation(quoteId, quotationId);
            }
            updatePremiumSummary();
            state.ready = true;
            updateActionButtons();
        } catch (error) {
            showMessage(error.message);
        } finally {
            const remainingLoaderTime = 400 - (performance.now() - loadingStartedAt);
            if (remainingLoaderTime > 0) {
                await new Promise(function (resolve) {
                    window.setTimeout(resolve, remainingLoaderTime);
                });
            }
            setLoading(false);
        }
    }

    function $(id) {
        return document.getElementById(id);
    }

    function setLoading(visible) {
        const loader = $('cyberPageLoader');
        if (loader) loader.hidden = !visible;
        const form = $('cyberCalculationForm');
        if (form) form.setAttribute('aria-busy', String(visible));
    }

    function markChanged() {
        state.hasUnsavedChanges = true;
    }

    function authHeaders() {
        const token = sessionStorage.getItem('authToken') ||
            localStorage.getItem('authToken') || '';
        const headers = token ? { Authorization: 'Bearer ' + token } : {};
        const locationId = getSelectedLocationId();
        if (locationId) headers['X-Location-Id'] = locationId;
        return headers;
    }

    function getSelectedLocationId() {
        const loginType = sessionStorage.getItem('loginType') ||
            sessionStorage.getItem('TempLoginType') || '';
        const assignedLocationId = sessionStorage.getItem('LocationID') ||
            sessionStorage.getItem('TempLocation') || '';
        if (loginType === '1' && assignedLocationId === '1') {
            const pageLocationId = new URLSearchParams(window.location.search).get('locationId');
            if (pageLocationId) return pageLocationId;
        }
        return assignedLocationId;
    }

    async function api(url, options = {}) {
        const headers = new Headers(options.headers || {});
        Object.entries(authHeaders()).forEach(function (entry) {
            headers.set(entry[0], entry[1]);
        });
        if (options.body && !(options.body instanceof FormData) && !headers.has('Content-Type'))
            headers.set('Content-Type', 'application/json');

        const response = await fetch(url, { ...options, headers });
        if (response.status === 401) {
            sessionStorage.clear();
            localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
            throw new Error('Your session has expired. Sign in again.');
        }
        if (!response.ok) {
            throw new Error(await readError(response));
        }
        if (response.status === 204) return null;
        if (response.status === 201 || response.status === 200)
            return response.json();
        return null;
    }

    async function readError(response) {
        let message = `Request failed (${response.status}).`;
        try {
            const problem = await response.json();
            const validationErrors = problem.errors
                ? Object.values(problem.errors).flat().join(' ')
                : '';
            message = problem.message || validationErrors || problem.title || message;
        } catch (error) {
            console.warn('Unable to parse the Cyber API error response.', error);
        }
        return message;
    }

    async function loadInsuranceCompanies() {
        const result = await api('/api/common/insurance-companies');
        const companies = Array.isArray(result) ? result : result && result.data;
        if (!Array.isArray(companies))
            throw new Error('The insurance company lookup returned an unexpected response.');

        const uniqueCompanies = new Map();
        companies.forEach(function (company) {
            const name = String(company.companyName ?? company.CompanyName ?? '').trim();
            const id = company.id ?? company.Id;
            if (name && id != null && !uniqueCompanies.has(name.toLowerCase()))
                uniqueCompanies.set(name.toLowerCase(), { id: id, name: name });
        });

        const select = $('insuranceCompany');
        select.replaceChildren(new Option('Select Insurance Company', ''));
        Array.from(uniqueCompanies.values())
            .sort(function (left, right) { return left.name.localeCompare(right.name); })
            .forEach(function (company) {
                select.add(new Option(company.name, String(company.id)));
            });
        if (uniqueCompanies.size === 0)
            throw new Error('No insurance companies are available.');
    }

    async function loadOptions() {
        const result = await api('/api/cyber/lookups/options');
        const options = Array.isArray(result) ? result : result && result.data;
        if (!Array.isArray(options))
            throw new Error('The Cyber option catalog returned an unexpected response.');
        if (options.length === 0)
            throw new Error('No active Cyber options are configured.');
        state.options = options;
        renderOptions();
    }

    function renderOptions(selectedOptions = []) {
        const savedById = new Map(selectedOptions.map(function (selection) {
            return [Number(selection.optionId), selection];
        }));
        const bodies = {
            Deductible: document.querySelector('.deductible-table tbody'),
            MainSection: document.querySelector('.main-section-table tbody'),
            Coverage: document.querySelector('.coverage-table tbody')
        };
        Object.values(bodies).forEach(function (body) {
            if (body) body.replaceChildren();
        });
        const requirements = document.querySelector('.cyber-checkbox-list');
        if (requirements) requirements.replaceChildren();

        state.options.forEach(function (option) {
            const saved = savedById.get(Number(option.optionId));
            const response = saved ? saved.response : option.defaultResponse;
            if (option.category === 'CyberRequirement') {
                if (requirements)
                    requirements.appendChild(createRequirement(option, saved));
                return;
            }
            const body = bodies[option.category];
            if (!body) return;
            body.appendChild(createOptionRow(option, saved, response));
        });
        initializeMainSectionDetails(document);
    }

    function createOptionRow(option, saved, response) {
        const row = document.createElement('tr');
        const selectionCell = document.createElement('td');
        const checkbox = document.createElement('input');
        checkbox.type = 'checkbox';
        checkbox.checked = Boolean(saved && saved.selected);
        checkbox.setAttribute('aria-label', 'Select ' + option.name);
        checkbox.dataset.optionId = String(option.optionId);
        selectionCell.appendChild(checkbox);

        const name = document.createElement('th');
        name.scope = 'row';
        name.textContent = option.name;

        const responseCell = document.createElement('td');
        if (option.hasResponse) {
            const input = option.category === 'MainSection'
                ? document.createElement('textarea')
                : document.createElement('input');
            if (input instanceof HTMLInputElement) input.type = 'text';
            if (input instanceof HTMLTextAreaElement) {
                input.rows = 1;
                input.dataset.mainSectionDetail = 'true';
            }
            input.value = response || '';
            input.maxLength = 4000;
            input.setAttribute(
                'aria-label',
                (option.category === 'MainSection' ? 'RFQ detail for ' : 'Response for ') + option.name);
            input.dataset.optionResponse = String(option.optionId);
            responseCell.appendChild(input);
        }

        row.append(selectionCell, name, responseCell);
        return row;
    }

    function createRequirement(option, saved) {
        const label = document.createElement('label');
        label.className = 'cyber-checkbox-item';
        const checkbox = document.createElement('input');
        checkbox.type = 'checkbox';
        checkbox.checked = Boolean(saved && saved.selected);
        checkbox.setAttribute('aria-label', 'Select ' + option.name);
        checkbox.dataset.optionId = String(option.optionId);
        const text = document.createElement('span');
        text.textContent = option.name;
        label.append(checkbox, text);
        return label;
    }

    async function loadQuotation(quoteId, quotationId) {
        const quote = await api(
            `/api/cyber/quotations/${encodeURIComponent(quoteId)}/${encodeURIComponent(quotationId)}`);
        const fields = {
            insuredName: 'insuredName',
            insuredAddress: 'insuredAddress',
            emailAddress: 'email',
            mobileNumber: 'mobile',
            businessActivity: 'businessActivity',
            territory: 'territory',
            jurisdiction: 'jurisdiction',
            turnover: 'turnover',
            trigger: 'trigger',
            defence: 'defence',
            limitOfLiability: 'limitOfLiability',
            claims: 'claims',
            notes: 'notes'
        };
        Object.entries(fields).forEach(function (entry) {
            const value = quote[entry[0]];
            if (value == null) return;
            if (entry[0] === 'limitOfLiability' &&
                !/^\d{1,15}(?:\.\d{1,4})?$/.test(String(value))) {
                state.limitOfLiabilityNeedsReview = true;
                return;
            }
            formControl(entry[1]).value = value;
        });
        formControl('netPremium').value = quote.netPremium ?? '';
        formControl('gstIncluded').checked = quote.gstIncluded !== false;
        updatePremiumSummary();
        $('insuranceCompany').value = String(quote.insuranceCompanyId);
        formControl('inceptionDate').value = dateInputValue(quote.inceptionDate);
        formControl('expiryDate').value = dateInputValue(quote.expiryDate);
        formControl('retroactiveDate').value = dateInputValue(quote.retroactiveDate);
        renderOptions(quote.options || []);
        state.quoteId = quote.quoteId;
        state.quotationId = quote.quotationId;
        state.quoteNumber = quote.quoteNumber;
        state.status = quote.status;
        state.rowVersion = quote.rowVersion;
        state.revenueFile = quote.revenueFileName
            ? {
                originalFileName: quote.revenueFileName,
                contentType: quote.revenueFileContentType,
                fileSize: quote.revenueFileSize
            }
            : null;
        updateRevenueFileControls();
        state.hasUnsavedChanges = false;
        updateActionButtons();
    }

    function formControl(name) {
        return $('cyberCalculationForm').elements.namedItem(name);
    }

    function dateInputValue(value) {
        return value ? String(value).slice(0, 10) : '';
    }

    function initializeMainSectionDetails(root) {
        root.querySelectorAll('[data-main-section-detail]').forEach(function (textarea) {
            resizeMainSectionDetail(textarea);
            textarea.addEventListener('input', function () {
                resizeMainSectionDetail(textarea);
            });
        });
    }

    function resizeMainSectionDetail(textarea) {
        textarea.style.height = 'auto';
        textarea.style.height = textarea.scrollHeight + 'px';
    }

    function buildPayload() {
        const value = function (name) {
            const control = formControl(name);
            return control ? control.value.trim() : '';
        };
        const selections = state.options.map(function (option) {
            const checkbox = document.querySelector(`[data-option-id="${option.optionId}"]`);
            const response = document.querySelector(`[data-option-response="${option.optionId}"]`);
            return {
                optionId: Number(option.optionId),
                selected: Boolean(checkbox && checkbox.checked),
                response: response ? response.value.trim() : null
            };
        });
        return {
            insuredName: value('insuredName'),
            insuredAddress: value('insuredAddress'),
            emailAddress: value('email'),
            mobileNumber: value('mobile'),
            insuranceCompanyId: Number(value('insuranceCompany')),
            businessActivity: value('businessActivity') || null,
            territory: value('territory') || null,
            jurisdiction: value('jurisdiction') || null,
            turnover: value('turnover') || null,
            trigger: value('trigger') || null,
            defence: value('defence') || null,
            retroactiveDate: value('retroactiveDate') || null,
            inceptionDate: value('inceptionDate'),
            expiryDate: value('expiryDate'),
            limitOfLiability: value('limitOfLiability') || null,
            claims: value('claims') || null,
            notes: value('notes') || null,
            netPremium: value('netPremium') === '' ? null : Number(value('netPremium')),
            gstIncluded: formControl('gstIncluded').checked,
            options: selections,
            rowVersion: state.rowVersion
        };
    }

    function updatePremiumSummary() {
        const netInput = formControl('netPremium');
        const gstAmountOutput = $('gstAmount');
        const grossPremiumOutput = $('grossPremiumPayable');
        if (!netInput || !gstAmountOutput || !grossPremiumOutput) return;

        const netPremium = Number(netInput.value);
        if (netInput.value.trim() === '' || !Number.isFinite(netPremium)) {
            gstAmountOutput.textContent = '';
            grossPremiumOutput.textContent = '';
            return;
        }

        const roundedNet = Math.round((netPremium + Number.EPSILON) * 100) / 100;
        const gstAmount = formControl('gstIncluded').checked
            ? Math.round((roundedNet * 0.18 + Number.EPSILON) * 100) / 100
            : 0;
        gstAmountOutput.textContent = gstAmount.toFixed(2);
        grossPremiumOutput.textContent = (roundedNet + gstAmount).toFixed(2);
    }

    async function saveQuotation(showSuccess = true) {
        if (state.saving) return false;
        if (!state.ready) {
            showMessage('Wait for Cyber lookup data to finish loading before saving.');
            return false;
        }
        if (!validateRequiredFields()) return false;

        state.saving = true;
        updateActionButtons();
        try {
            const isUpdate = Boolean(state.quoteId);
            const result = await api(
                isUpdate
                    ? `/api/cyber/quotations/${state.quoteId}/${state.quotationId}`
                    : '/api/cyber/quotations',
                {
                    method: isUpdate ? 'PUT' : 'POST',
                    body: JSON.stringify(buildPayload())
                });
            state.quoteId = result.quoteId;
            state.quotationId = result.quotationId;
            state.quoteNumber = result.quoteNumber;
            state.status = result.status;
            state.rowVersion = result.rowVersion;
            if (result.netPremium != null)
                formControl('netPremium').value = String(result.netPremium);
            if (typeof result.gstIncluded === 'boolean')
                formControl('gstIncluded').checked = result.gstIncluded;
            updatePremiumSummary();
            updateQuoteHeading();
            updateQuotationUrl();
            updateActionButtons();
            if (state.pendingRevenueFile) {
                try {
                    await uploadPendingRevenueFile();
                } catch (error) {
                    state.hasUnsavedChanges = true;
                    showMessage(
                        `Quotation ${isUpdate ? 'updated' : 'saved'}, but the revenue schedule upload failed: ${error.message} Select Save/Update to retry.`);
                    return false;
                }
                state.hasUnsavedChanges = false;
                if (!await refreshQuotationState()) return false;
            }
            state.hasUnsavedChanges = false;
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
            'Save this Cyber quotation and mark it as generated?',
            'Generate Slip'))
            return;
        if (!await saveQuotation(false)) return;
        try {
            await api(
                `/api/cyber/quotations/${state.quoteId}/${state.quotationId}/generate-slip`,
                { method: 'POST' });
            state.status = 'Generated';
            state.hasUnsavedChanges = false;
            const slipUrl = new URL('cyber-generate-slip.html', window.location.href);
            slipUrl.searchParams.set('quoteId', String(state.quoteId));
            slipUrl.searchParams.set('quotationId', String(state.quotationId));
            const locationId = getSelectedLocationId();
            if (locationId) slipUrl.searchParams.set('locationId', locationId);
            window.location.assign(slipUrl.href);
        } catch (error) {
            showMessage(error.message);
        }
    }

    async function uploadPendingRevenueFile() {
        const file = state.pendingRevenueFile;
        if (!file || !state.quoteId || !state.quotationId) return;
        const data = new FormData();
        data.append('file', file);
        const uploadedFile = await api(
            `/api/cyber/quotations/${state.quoteId}/${state.quotationId}/revenue-schedule`,
            { method: 'POST', body: data });
        state.revenueFile = uploadedFile;
        state.pendingRevenueFile = null;
        $('revenueFile').value = '';
        updateRevenueFileControls();
    }

    async function downloadRevenueFile() {
        if (!state.quoteId || !state.quotationId || !state.revenueFile) return;
        try {
            const response = await fetch(
                `/api/cyber/quotations/${state.quoteId}/${state.quotationId}/revenue-schedule`,
                { headers: authHeaders() });
            if (response.status === 401) {
                sessionStorage.clear();
                localStorage.removeItem('authToken');
                window.location.replace('/AdminLogin.html');
                throw new Error('Your session has expired. Sign in again.');
            }
            if (!response.ok) throw new Error(await readError(response));
            const blob = await response.blob();
            const url = URL.createObjectURL(blob);
            const link = document.createElement('a');
            link.href = url;
            link.download = state.revenueFile.originalFileName;
            link.click();
            URL.revokeObjectURL(url);
        } catch (error) {
            showMessage(error.message);
        }
    }

    async function deleteRevenueFile() {
        if (!state.quoteId || !state.quotationId || !state.revenueFile) return;
        if (!await confirmAction(
            'Remove Revenue Schedule',
            'Remove the uploaded revenue schedule?',
            'Yes, Remove'))
            return;
        try {
            await api(
                `/api/cyber/quotations/${state.quoteId}/${state.quotationId}/revenue-schedule`,
                { method: 'DELETE' });
            state.revenueFile = null;
            updateRevenueFileControls();
            if (!await refreshQuotationState()) return;
            showMessage('Revenue schedule removed successfully.', 'success');
        } catch (error) {
            showMessage(error.message);
        }
    }

    async function cancelQuotation() {
        if (state.saving) return;
        const message = state.hasUnsavedChanges
            ? 'You have unsaved changes. Discard them and return to Home?'
            : 'Are you sure you want to cancel and return to Home?';
        if (!await confirmAction('Cancel Quotation', message, 'Yes, Cancel')) return;
        state.hasUnsavedChanges = false;
        window.location.href = '../Default.html';
    }

    function updateRevenueFileControls() {
        const hasFile = Boolean(state.revenueFile);
        $('revenueFileName').textContent = hasFile
            ? state.pendingRevenueFile
                ? `Selected: ${state.pendingRevenueFile.name} (uploads on Save/Update)`
                : state.revenueFile.originalFileName
            : state.pendingRevenueFile
                ? `Selected: ${state.pendingRevenueFile.name} (uploads on Save/Update)`
            : 'No file selected';
        $('downloadRevenueFile').hidden = !hasFile;
        $('deleteRevenueFile').hidden = !hasFile;
    }

    async function refreshQuotationState() {
        try {
            const quote = await api(
                `/api/cyber/quotations/${state.quoteId}/${state.quotationId}`);
            state.rowVersion = quote.rowVersion;
            state.revenueFile = quote.revenueFileName
                ? {
                    originalFileName: quote.revenueFileName,
                    contentType: quote.revenueFileContentType,
                    fileSize: quote.revenueFileSize
                }
                : null;
            updateRevenueFileControls();
        } catch (error) {
            console.error('Unable to refresh the Cyber quotation after its revenue schedule changed.', error);
            state.rowVersion = null;
            updateRevenueFileControls();
            showMessage(
                'The revenue schedule change was saved, but the quotation could not be refreshed. Reload the quotation before making further changes.');
            return false;
        }
        return true;
    }

    function updateQuotationUrl() {
        if (!state.quoteId || !state.quotationId) return;
        const url = new URL(window.location.href);
        url.searchParams.set('quoteId', String(state.quoteId));
        url.searchParams.set('quotationId', String(state.quotationId));
        const locationId = getSelectedLocationId();
        if (locationId) url.searchParams.set('locationId', locationId);
        window.history.replaceState(null, '', url);
    }

    function updateActionButtons() {
        $('saveQuotation').disabled = state.saving || !state.ready;
        $('saveQuotation').textContent = state.saving
            ? 'Saving...'
            : state.quoteId ? 'Update Quotation' : 'Save Quotation';
        $('generateSlip').disabled = state.saving || !state.ready;
        $('cancelQuotation').disabled = state.saving;
        $('revenueFile').disabled = state.saving || !state.ready;
    }

    function validateRequiredFields() {
        const required = [
            ['insuredName', 'Insured Name'],
            ['insuredAddress', 'Insured Address'],
            ['email', 'Email Address'],
            ['mobile', 'Mobile Number'],
            ['insuranceCompany', 'Insurance Company'],
            ['inceptionDate', 'Inception Date'],
            ['expiryDate', 'Expiry Date']
        ];
        const missing = required.find(function (field) {
            return !$(field[0]).value.trim();
        });
        if (missing) {
            $(missing[0]).focus();
            showMessage(`${missing[1]} is required before this Cyber quotation can continue.`);
            return false;
        }
        if (!$('email').validity.valid) {
            $('email').focus();
            showMessage('Enter a valid Email Address.');
            return false;
        }
        if (!/^\d{10}$/.test($('mobile').value.trim())) {
            $('mobile').focus();
            showMessage('Mobile Number must contain exactly 10 digits.');
            return false;
        }
        if ($('expiryDate').value < $('inceptionDate').value) {
            $('expiryDate').focus();
            showMessage('Expiry Date cannot be earlier than Inception Date.');
            return false;
        }
        const sumInsured = $('cyberCalculationForm').elements.namedItem('limitOfLiability');
        if (state.limitOfLiabilityNeedsReview) {
            sumInsured.focus();
            showMessage('The saved Upper Limit (Sum Insured) contains text. Replace it with a numeric value or clear the field before saving.');
            return false;
        }
        if (!sumInsured.validity.valid ||
            (sumInsured.value && !/^\d{1,15}(?:\.\d{1,4})?$/.test(sumInsured.value))) {
            sumInsured.focus();
            showMessage('Upper Limit (Sum Insured) must be a non-negative number with up to 4 decimal places.');
            return false;
        }
        if (!Number.isSafeInteger(Number($('insuranceCompany').value)) ||
            Number($('insuranceCompany').value) <= 0) {
            $('insuranceCompany').focus();
            showMessage('Select a valid Insurance Company.');
            return false;
        }
        return true;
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
        if (window.Swal) {
            window.Swal.fire({
                icon: isSuccess ? 'success' : kind === 'warning' ? 'warning' : 'error',
                title: title || (isSuccess ? 'Success' : 'Cannot Continue'),
                text: message
            });
        } else {
            window.alert(`${title || (isSuccess ? 'Success' : 'Cannot Continue')}: ${message}`);
        }
    }

    async function confirmAction(title, message, confirmButtonText = 'Continue') {
        if (!window.Swal) return window.confirm(message);
        const result = await window.Swal.fire({
            icon: 'question',
            title: title,
            text: message,
            showCancelButton: true,
            confirmButtonText: confirmButtonText,
            cancelButtonText: 'Cancel',
            confirmButtonColor: '#0739b8'
        });
        return result.isConfirmed;
    }

    function updateQuoteHeading() {
        if (state.quoteNumber)
            $('pageSubtitle').textContent = `Quotation ${state.quoteNumber}`;
    }
}());
