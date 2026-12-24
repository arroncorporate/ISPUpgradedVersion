(function () {
    'use strict';

    const form = document.getElementById('fidelityCalculationForm');
    if (!form) return;

    const state = {
        quoteId: null,
        quotationId: null,
        rowVersion: null,
        status: 'Draft',
        ready: false,
        saving: false,
        hasUnsavedChanges: false
    };

    const inputIds = [
        'employeeCount',
        'perPersonSumInsured',
        'basicPremiumRate',
        'discountRate'
    ];
    const gstRate = 18;

    const currencyFormatter = new Intl.NumberFormat('en-IN', {
        style: 'currency',
        currency: 'INR',
        minimumFractionDigits: 2,
        maximumFractionDigits: 2
    });

    inputIds.forEach(function (id) {
        const input = document.getElementById(id);
        input.addEventListener('input', updatePremiumCalculation);
        input.addEventListener('change', updatePremiumCalculation);
    });

    form.addEventListener('input', function () {
        state.hasUnsavedChanges = true;
    });
    form.addEventListener('change', function () {
        state.hasUnsavedChanges = true;
    });

    const notesToggle = document.getElementById('toggleNotes');
    const notesContent = document.getElementById('notesContent');
    notesToggle.addEventListener('click', function () {
        const isExpanded = notesToggle.getAttribute('aria-expanded') === 'true';
        notesToggle.setAttribute('aria-expanded', String(!isExpanded));
        notesToggle.textContent = isExpanded ? '+' : '-';
        notesContent.hidden = isExpanded;
    });

    document.getElementById('saveQuotation').addEventListener('click', function () {
        void saveQuotation();
    });
    document.getElementById('generateSlip').addEventListener('click', function () {
        void generateSlip();
    });
    document.getElementById('cancelQuotation').addEventListener('click', function () {
        void cancelQuotation();
    });

    initializeQuotation();

    async function initializeQuotation() {
        setActionButtons(false);
        const params = new URLSearchParams(window.location.search);
        const loadingExistingQuotation = params.has('quoteId') || params.has('quotationId');
        if (loadingExistingQuotation) {
            setLoading(true, 'Loading quotation...');
        }
        try {
            await loadInsuranceCompanies();
            const quoteId = Number(params.get('quoteId') || 0);
            const quotationId = Number(params.get('quotationId') || 0);
            if (quoteId || quotationId) {
                if (!Number.isSafeInteger(quoteId) || quoteId <= 0 ||
                    !Number.isSafeInteger(quotationId) || quotationId <= 0) {
                    throw new Error('Valid quoteId and quotationId values are required to edit this quotation.');
                }
                await loadQuotation(quoteId, quotationId);
            }
            state.ready = true;
        } catch (error) {
            showMessage(error.message);
        } finally {
            if (loadingExistingQuotation) {
                setLoading(false);
            }
            setActionButtons(state.ready);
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

    function authHeaders() {
        const token = sessionStorage.getItem('authToken') ||
            localStorage.getItem('authToken') || '';
        const headers = {};
        if (token) {
            headers.Authorization = /^\s*Bearer\s/i.test(token) ? token.trim() : 'Bearer ' + token.trim();
        }
        const locationId = getLocationId();
        if (locationId) headers['X-Location-Id'] = locationId;
        return headers;
    }

    function getLocationId() {
        const loginType = sessionStorage.getItem('loginType') ||
            sessionStorage.getItem('TempLoginType') || '';
        const assignedLocationId = sessionStorage.getItem('LocationID') ||
            sessionStorage.getItem('TempLocation') || '';
        const pageLocationId = new URLSearchParams(window.location.search).get('locationId');
        if (loginType === '1' && assignedLocationId === '1' &&
            /^\d+$/.test(pageLocationId || '') &&
            Number.isSafeInteger(Number(pageLocationId))) {
            return pageLocationId;
        }
        return /^\d+$/.test(assignedLocationId || '') &&
            Number.isSafeInteger(Number(assignedLocationId))
            ? assignedLocationId
            : '';
    }

    async function api(url, options) {
        const headers = new Headers(options && options.headers ? options.headers : {});
        Object.entries(authHeaders()).forEach(function (entry) {
            headers.set(entry[0], entry[1]);
        });
        if (options && options.body) headers.set('Content-Type', 'application/json');

        const response = await fetch(url, Object.assign({}, options || {}, { headers: headers }));
        if (response.status === 401) {
            sessionStorage.clear();
            localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
            throw new Error('Your session has expired. Sign in again.');
        }
        if (!response.ok) {
            const route = new URL(url, window.location.href).pathname;
            let message = 'Request failed (' + response.status + ') for ' + route + '.';
            if (response.status === 404) {
                message += ' Confirm the API is deployed and its process has been restarted.';
            }
            try {
                const error = await response.json();
                message = error.message || error.title || firstValidationMessage(error) || message;
            } catch (parseError) {
                console.warn('Unable to parse the Fidelity API error response.', parseError);
            }
            throw new Error(message);
        }
        return response.status === 204 ? null : response.json();
    }

    function firstValidationMessage(problem) {
        if (!problem.errors) return '';
        const errors = Object.values(problem.errors).flat();
        return errors.length ? errors[0] : '';
    }

    async function loadInsuranceCompanies() {
        const result = await api('/api/common/insurance-companies');
        const companies = Array.isArray(result) ? result : result && result.data;
        if (!Array.isArray(companies)) {
            throw new Error('The insurance company lookup returned an unexpected response.');
        }
        const select = document.getElementById('insuranceCompany');
        select.replaceChildren(new Option('Select Insurance Company', ''));
        companies
            .map(function (company) {
                return {
                    id: company.id === undefined ? company.Id : company.id,
                    name: company.companyName === undefined ? company.CompanyName : company.companyName
                };
            })
            .filter(function (company) {
                return company.id !== undefined && String(company.name || '').trim() !== '';
            })
            .sort(function (left, right) {
                return String(left.name).localeCompare(String(right.name));
            })
            .forEach(function (company) {
                select.add(new Option(String(company.name).trim(), String(company.id)));
            });
        if (select.options.length === 1) {
            throw new Error('No insurance companies are available.');
        }
    }

    async function loadQuotation(quoteId, quotationId) {
        const quote = await api(
            '/api/fidelity/quotations/get/' + quoteId + '/' + quotationId);
        const values = {
            insuredName: quote.insuredName,
            insuredAddress: quote.insuredAddress,
            coveredLocation: quote.coveredLocation,
            emailAddress: quote.emailAddress,
            mobileNumber: quote.mobileNumber,
            insuranceCompany: quote.insuranceCompanyId,
            previousPolicyNumber: quote.previousPolicyNumber,
            inceptionDate: quote.inceptionDate,
            expiryDate: quote.expiryDate,
            policyType: quote.policyType,
            employeeCategory: quote.employeeCategory,
            employeeCount: quote.employeeCount,
            perPersonSumInsured: quote.perPersonSumInsured,
            excess: quote.excess,
            basicPremiumRate: quote.basicPremiumRate,
            discountRate: quote.discountRate,
            notes: quote.notes
        };
        Object.keys(values).forEach(function (id) {
            const element = document.getElementById(id);
            if (element && values[id] !== null && values[id] !== undefined) {
                element.value = values[id];
            }
        });
        state.quoteId = quote.quoteId;
        state.quotationId = quote.quotationId;
        state.rowVersion = quote.rowVersion;
        state.status = normalizeStatus(quote.status);
        state.hasUnsavedChanges = false;
        updatePremiumCalculation();
    }

    function buildRequest() {
        return {
            insuredName: document.getElementById('insuredName').value.trim(),
            insuredAddress: document.getElementById('insuredAddress').value.trim(),
            coveredLocation: document.getElementById('coveredLocation').value.trim(),
            emailAddress: document.getElementById('emailAddress').value.trim() || null,
            mobileNumber: document.getElementById('mobileNumber').value.trim() || null,
            insuranceCompanyId: Number(document.getElementById('insuranceCompany').value),
            previousPolicyNumber: document.getElementById('previousPolicyNumber').value.trim() || null,
            inceptionDate: document.getElementById('inceptionDate').value,
            expiryDate: document.getElementById('expiryDate').value,
            policyType: document.getElementById('policyType').value.trim(),
            employeeCategory: document.getElementById('employeeCategory').value.trim(),
            employeeCount: Number(document.getElementById('employeeCount').value),
            perPersonSumInsured: Number(document.getElementById('perPersonSumInsured').value),
            excess: document.getElementById('excess').value.trim() || null,
            basicPremiumRate: Number(document.getElementById('basicPremiumRate').value),
            discountRate: Number(document.getElementById('discountRate').value),
            notes: document.getElementById('notes').value.trim() || null,
            rowVersion: state.rowVersion
        };
    }

    async function saveQuotation() {
        if (state.saving) return false;
        if (!validateForm()) return false;
        const isUpdate = Boolean(state.quoteId && state.quotationId);

        state.saving = true;
        setActionButtons(false);
        setLoading(true, isUpdate ? 'Updating quotation...' : 'Saving quotation...');
        try {
            const url = isUpdate
                ? '/api/fidelity/quotations/update/' + state.quoteId + '/' + state.quotationId
                : '/api/fidelity/quotations/save';
            const saved = await api(url, {
                method: isUpdate ? 'PUT' : 'POST',
                body: JSON.stringify(buildRequest())
            });
            state.quoteId = saved.quoteId;
            state.quotationId = saved.quotationId;
            state.rowVersion = saved.rowVersion;
            state.status = normalizeStatus(saved.status);
            state.hasUnsavedChanges = false;
            const query = new URLSearchParams({
                quoteId: String(state.quoteId),
                quotationId: String(state.quotationId)
            });
            window.history.replaceState(
                null,
                '',
                '?' + query.toString());
            showMessage(
                (isUpdate ? 'Quotation updated' : 'Quotation saved') +
                ' successfully. Quote number: ' + saved.quoteNumber + '.',
                'success',
                isUpdate ? 'Quotation Updated' : 'Quotation Saved');
            return true;
        } catch (error) {
            showMessage(error.message);
            return false;
        } finally {
            state.saving = false;
            setLoading(false);
            setActionButtons(true);
        }
    }

    async function generateSlip() {
        if (state.saving) return;
        if (!await confirmAction(
            'Generate Slip',
            'Save this Fidelity quotation and mark it as generated?',
            'Generate Slip')) return;
        if (!state.quoteId || !state.quotationId || state.hasUnsavedChanges) {
            if (!await saveQuotation()) return;
        }
        if (!state.quoteId || !state.quotationId) return;
        state.saving = true;
        setActionButtons(false);
        setLoading(true, 'Generating slip...');
        try {
            await api(
                '/api/fidelity/quotations/generate/' + state.quoteId + '/' + state.quotationId,
                { method: 'POST' });
            state.status = 'Generated';
            state.hasUnsavedChanges = false;
            window.location.href = 'fidelity-generate-slip.html?quoteId=' +
                state.quoteId + '&quotationId=' + state.quotationId;
        } catch (error) {
            showMessage(error.message);
        } finally {
            state.saving = false;
            setLoading(false);
            setActionButtons(true);
        }
    }

    function setActionButtons(ready) {
        document.getElementById('saveQuotation').disabled = !ready || state.saving;
        document.getElementById('saveQuotation').textContent =
            state.saving
                ? (state.quoteId ? 'Updating Quotation...' : 'Saving Quotation...')
                : state.quoteId ? 'Update Quotation' : 'Save Quotation';
        document.getElementById('generateSlip').disabled =
            !ready || state.saving;
    }

    function normalizeStatus(status) {
        return String(status || '').trim().toLowerCase() === 'draft'
            ? 'Draft'
            : String(status || '').trim().toLowerCase() === 'generated'
                ? 'Generated'
                : String(status || '').trim();
    }

    function validateForm() {
        const invalidField = form.querySelector(':invalid');
        if (!invalidField) return true;
        invalidField.focus();
        showMessage(invalidField.validationMessage);
        return false;
    }

    function showMessage(message, kind, title, showPopup) {
        const container = document.getElementById('pageMessage');
        const messageKind = kind || 'error';
        const isSuccess = messageKind === 'success';
        container.textContent = isSuccess ? '' : message;
        container.hidden = isSuccess;
        container.classList.toggle('error', messageKind === 'error');
        container.classList.toggle('warning', messageKind === 'warning');
        if (showPopup === false) return;

        const popupTitle = title || (isSuccess ? 'Success' : 'Cannot Continue');
        if (window.Swal) {
            window.Swal.fire({
                icon: isSuccess ? 'success' : messageKind === 'warning' ? 'warning' : 'error',
                title: popupTitle,
                text: message,
                confirmButtonColor: '#0739b8'
            });
        } else {
            window.alert(popupTitle + ': ' + message);
        }
    }

    async function confirmAction(title, message, confirmButtonText) {
        if (!window.Swal) return window.confirm(message);
        const result = await window.Swal.fire({
            icon: 'question',
            title: title,
            text: message,
            showCancelButton: true,
            confirmButtonText: confirmButtonText || 'Continue',
            cancelButtonText: 'Cancel',
            confirmButtonColor: '#0739b8'
        });
        return result.isConfirmed;
    }

    function setLoading(visible, message) {
        const progress = document.getElementById('pageProgress');
        progress.hidden = !visible;
        progress.setAttribute('aria-busy', String(visible));
        if (visible) {
            document.getElementById('pageProgressText').textContent =
                message || 'Loading quotation...';
        }
        form.setAttribute('aria-busy', String(visible));
    }

    function readNumber(id) {
        const input = document.getElementById(id);
        if (!input || input.value.trim() === '') return 0;
        const value = Number(input.value);
        return Number.isFinite(value) && value >= 0 ? value : 0;
    }

    function displayAmount(id, amount, hideZero) {
        document.getElementById(id).textContent = hideZero && amount === 0
            ? ''
            : currencyFormatter.format(amount);
    }

    function updatePremiumCalculation() {
        const employeeCountInput = document.getElementById('employeeCount');
        const perPersonSumInsuredInput = document.getElementById('perPersonSumInsured');
        const amountIds = [
            'totalSumInsured',
            'basicPremium',
            'discountAmount',
            'grossPremium',
            'gstAmount',
            'netPayablePremium'
        ];
        if (employeeCountInput.value.trim() === '' || perPersonSumInsuredInput.value.trim() === '') {
            amountIds.forEach(function (id) {
                document.getElementById(id).textContent = '';
            });
            return;
        }

        const employeeCount = readNumber('employeeCount');
        const perPersonSumInsured = readNumber('perPersonSumInsured');
        const sumInsured = roundCurrency(employeeCount * perPersonSumInsured);
        const basicPremium = roundCurrency(sumInsured * readNumber('basicPremiumRate') / 1000);
        const discountRate = Math.min(readNumber('discountRate'), 100);
        const discountAmount = roundCurrency(basicPremium * discountRate / 100);
        const grossPremium = roundCurrency(Math.max(0, basicPremium - discountAmount));
        const gstAmount = roundCurrency(grossPremium * gstRate / 100);
        const netPayablePremium = roundCurrency(grossPremium + gstAmount);

        displayAmount('totalSumInsured', sumInsured);
        displayAmount('basicPremium', basicPremium, true);
        displayAmount('discountAmount', discountAmount, true);
        displayAmount('grossPremium', grossPremium);
        displayAmount('gstAmount', gstAmount);
        displayAmount('netPayablePremium', netPayablePremium);
    }

    function roundCurrency(amount) {
        return Math.round((amount + Number.EPSILON) * 100) / 100;
    }

    updatePremiumCalculation();
}());
