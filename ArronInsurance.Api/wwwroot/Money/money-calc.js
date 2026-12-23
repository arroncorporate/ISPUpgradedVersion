(function () {
    'use strict';

    const form = document.getElementById('moneyCalculationForm');
    if (!form) return;

    const pageParams = new URLSearchParams(window.location.search);
    if (pageParams.has('locationId')) {
        pageParams.delete('locationId');
        const query = pageParams.toString();
        window.history.replaceState(
            null,
            '',
            window.location.pathname + (query ? '?' + query : '') + window.location.hash);
    }

    const registerLink = document.getElementById('moneyRegisterLink');
    if (registerLink) registerLink.href = 'view-quotation-money.html';

    const state = {
        quoteId: null,
        quotationId: null,
        rowVersion: null,
        status: 'Draft',
        ready: false,
        saving: false,
        changed: false
    };
    const currencyFormatter = new Intl.NumberFormat('en-IN', {
        style: 'currency',
        currency: 'INR',
        minimumFractionDigits: 2,
        maximumFractionDigits: 2
    });

    const calculationInputs = [
        'singleDayLimit',
        'cashInTransitLimit',
        'cashInSafeLimit',
        'cashInTillLimit',
        'cashInTransitRate',
        'srccRate',
        'terrorismRate',
        'cashInSafeRate',
        'cashInTillRate'
    ];
    const gstRate = 18;

    calculationInputs.forEach(function (id) {
        const input = document.getElementById(id);
        input.addEventListener('input', updatePremiumCalculation);
        input.addEventListener('change', updatePremiumCalculation);
    });

    form.addEventListener('input', function () {
        state.changed = true;
    });
    form.addEventListener('change', function () {
        state.changed = true;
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

    updatePremiumCalculation();
    void initializeQuotation();

    function numberValue(id) {
        const value = Number(document.getElementById(id).value);
        return Number.isFinite(value) && value >= 0 ? value : 0;
    }

    function updatePremiumCalculation() {
        const transitLimit = numberValue('cashInTransitLimit');
        const safeLimit = numberValue('cashInSafeLimit');
        const tillLimit = numberValue('cashInTillLimit');

        const transitPremium = roundCurrency(transitLimit * numberValue('cashInTransitRate') / 1000);
        const srccPremium = roundCurrency(transitLimit * numberValue('srccRate') / 1000);
        const terrorismPremium = roundCurrency(transitLimit * numberValue('terrorismRate') / 1000);
        const safePremium = roundCurrency(safeLimit * numberValue('cashInSafeRate') / 100);
        const tillPremium = roundCurrency(tillLimit * numberValue('cashInTillRate') / 100);
        const totalPremium = roundCurrency(transitPremium + srccPremium + terrorismPremium +
            safePremium + tillPremium);
        const gstAmount = roundCurrency(totalPremium * gstRate / 100);

        setAmount('singleDaySumInsured', numberValue('singleDayLimit'));
        setAmount('cashInTransitSumInsured', transitLimit);
        setAmount('cashInSafeSumInsured', safeLimit);
        setAmount('cashInTillSumInsured', tillLimit);
        setAmount('cashInTransitPremium', transitPremium);
        setAmount('srccPremium', srccPremium);
        setAmount('terrorismPremium', terrorismPremium);
        setAmount('cashInSafePremium', safePremium);
        setAmount('cashInTillPremium', tillPremium);
        setAmount('totalPremium', totalPremium);
        setAmount('gstAmount', gstAmount);
        setAmount('netPremium', totalPremium + gstAmount);
    }

    function roundCurrency(value) {
        return Math.round((value + Number.EPSILON) * 100) / 100;
    }

    function setAmount(id, amount) {
        document.getElementById(id).textContent = currencyFormatter.format(amount);
    }

    async function initializeQuotation() {
        const params = new URLSearchParams(window.location.search);
        const quoteId = Number(params.get('quoteId') || 0);
        const quotationId = Number(params.get('quotationId') || 0);
        setActionButtons(false);
        setLoading(true, 'Loading Money quotation form...');
        try {
            await loadInsuranceCompanies();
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
            setLoading(false);
            setActionButtons(state.ready);
        }
    }

    function authHeaders() {
        const token = sessionStorage.getItem('authToken') ||
            localStorage.getItem('authToken') || '';
        const headers = {};
        if (token) {
            headers.Authorization = /^\s*Bearer\s/i.test(token)
                ? token.trim()
                : 'Bearer ' + token.trim();
        }
        const loginType = sessionStorage.getItem('loginType') ||
            sessionStorage.getItem('TempLoginType') || '';
        const assignedLocation = sessionStorage.getItem('LocationID') ||
            sessionStorage.getItem('TempLocation') || '';
        if (/^\d+$/.test(assignedLocation || '')) {
            headers['X-Location-Id'] = assignedLocation;
        }
        return headers;
    }

    async function api(url, options) {
        const requestOptions = Object.assign({}, options || {});
        const headers = new Headers(authHeaders());
        new Headers(requestOptions.headers || {}).forEach(function (value, key) {
            headers.set(key, value);
        });
        if (requestOptions.body) headers.set('Content-Type', 'application/json');
        requestOptions.headers = headers;
        const response = await fetch(url, requestOptions);
        if (response.status === 401) {
            sessionStorage.clear();
            localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
            throw new Error('Your session has expired. Sign in again.');
        }
        if (!response.ok) {
            let message = 'Request failed (' + response.status + ').';
            try {
                const problem = await response.json();
                message = problem.message || problem.title || firstValidationMessage(problem) || message;
            } catch (error) {
                console.warn('Unable to parse the Money API error response.', error);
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
        const select = document.getElementById('insuranceCompany');
        const message = document.getElementById('insuranceCompanyMessage');

        try {
            const result = await api('/api/common/insurance-companies');
            const companies = Array.isArray(result) ? result : result && result.data;
            if (!Array.isArray(companies)) {
                throw new Error('The insurance company lookup returned an unexpected response.');
            }

            select.replaceChildren(new Option('Select Insurance Company', ''));
            companies
                .map(function (company) {
                    return {
                        id: company.id === undefined ? company.Id : company.id,
                        name: company.companyName === undefined
                            ? company.CompanyName
                            : company.companyName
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
            message.hidden = true;
        } catch (error) {
            message.textContent = error.message || 'Unable to load insurance companies.';
            message.hidden = false;
            throw error;
        }
    }

    async function loadQuotation(quoteId, quotationId) {
        const quote = await api(
            '/api/money/quotations/get/' + quoteId + '/' + quotationId);
        const values = {
            insuredName: quote.insuredName,
            coInsured: quote.coInsured,
            insuredAddress: quote.insuredAddress,
            insuranceCompany: quote.insuranceCompanyId,
            inceptionDate: quote.inceptionDate,
            expiryDate: quote.expiryDate,
            natureOfWork: quote.natureOfWork,
            tollsCovered: quote.tollsCovered,
            riskLocation: quote.riskLocation,
            addOnCovers: quote.addOnCovers,
            excess: quote.excess,
            singleDayAddress: quote.singleDayAddress,
            singleDayLimit: quote.singleDayLimit,
            cashInTransitAddress: quote.transitAddress,
            cashInTransitLimit: quote.annualTransitLimit,
            cashInSafeAddress: quote.safeAddress,
            cashInSafeLimit: quote.safeLimit,
            moneyInTillAddress: quote.tillAddress,
            cashInTillLimit: quote.tillLimit,
            cashInTransitRate: quote.transitRatePerThousand,
            srccRate: quote.srccRatePerThousand,
            terrorismRate: quote.terrorismRatePerThousand,
            cashInSafeRate: quote.safeRatePercent,
            cashInTillRate: quote.tillRatePercent,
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
        state.status = quote.status || 'Draft';
        state.changed = false;
        updatePremiumCalculation();
    }

    function buildRequest() {
        return {
            insuredName: value('insuredName'),
            coInsured: value('coInsured') || null,
            insuredAddress: value('insuredAddress'),
            insuranceCompanyId: Number(value('insuranceCompany')),
            inceptionDate: value('inceptionDate'),
            expiryDate: value('expiryDate'),
            natureOfWork: value('natureOfWork'),
            tollsCovered: value('tollsCovered'),
            riskLocation: value('riskLocation'),
            addOnCovers: value('addOnCovers') || null,
            excess: value('excess') || null,
            singleDayAddress: value('singleDayAddress') || null,
            singleDayLimit: numberValue('singleDayLimit'),
            transitAddress: value('cashInTransitAddress') || null,
            annualTransitLimit: numberValue('cashInTransitLimit'),
            safeAddress: value('cashInSafeAddress') || null,
            safeLimit: numberValue('cashInSafeLimit'),
            tillAddress: value('moneyInTillAddress') || null,
            tillLimit: numberValue('cashInTillLimit'),
            transitRatePerThousand: numberValue('cashInTransitRate'),
            srccRatePerThousand: numberValue('srccRate'),
            terrorismRatePerThousand: numberValue('terrorismRate'),
            safeRatePercent: numberValue('cashInSafeRate'),
            tillRatePercent: numberValue('cashInTillRate'),
            notes: value('notes') || null,
            rowVersion: state.rowVersion
        };
    }

    function value(id) {
        return document.getElementById(id).value.trim();
    }

    async function saveQuotation() {
        if (state.saving || !validateForm()) return false;
        const isUpdate = Boolean(state.quoteId && state.quotationId);
        state.saving = true;
        setActionButtons(false);
        setLoading(true, isUpdate ? 'Updating quotation...' : 'Saving quotation...');
        try {
            const saved = await api(
                isUpdate
                    ? '/api/money/quotations/update/' + state.quoteId + '/' + state.quotationId
                    : '/api/money/quotations/save',
                { method: isUpdate ? 'PUT' : 'POST', body: JSON.stringify(buildRequest()) });
            state.quoteId = saved.quoteId;
            state.quotationId = saved.quotationId;
            state.rowVersion = saved.rowVersion;
            state.status = saved.status;
            state.changed = false;
            const params = new URLSearchParams({
                quoteId: String(state.quoteId),
                quotationId: String(state.quotationId)
            });
            window.history.replaceState(null, '', '?' + params.toString());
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
            setActionButtons(state.ready);
        }
    }

    async function generateSlip() {
        if (state.saving || !await confirmAction(
            'Generate Slip', 'Save this Money quotation and generate its slip?', 'Generate Slip')) return;
        if (!state.quoteId || !state.quotationId || state.changed) {
            if (!await saveQuotation()) return;
        }
        state.saving = true;
        setActionButtons(false);
        setLoading(true, 'Generating slip...');
        try {
            await api('/api/money/quotations/generate/' + state.quoteId + '/' + state.quotationId,
                { method: 'POST' });
            state.status = 'Generated';
            state.changed = false;
            const params = new URLSearchParams({
                quoteId: String(state.quoteId),
                quotationId: String(state.quotationId)
            });
            window.location.href = 'money-generate-slip.html?' + params.toString();
        } catch (error) {
            showMessage(error.message);
        } finally {
            state.saving = false;
            setLoading(false);
            setActionButtons(state.ready);
        }
    }

    async function cancelQuotation() {
        if (state.saving) return;
        if (state.changed && !await confirmAction(
            'Discard Changes', 'You have unsaved changes. Discard them and return to Home?', 'Discard')) return;
        if (!state.changed && !await confirmAction(
            'Cancel Quotation', 'Return to Home?', 'Yes, Cancel')) return;
        window.location.href = '../Default.html';
    }

    function validateForm() {
        const invalid = form.querySelector(':invalid');
        if (invalid) {
            invalid.focus();
            showMessage(invalid.validationMessage);
            return false;
        }
        if (value('expiryDate') < value('inceptionDate')) {
            document.getElementById('expiryDate').focus();
            showMessage('Expiry date cannot be earlier than inception date.');
            return false;
        }
        return true;
    }

    function setActionButtons(ready) {
        document.getElementById('saveQuotation').disabled = !ready || state.saving;
        document.getElementById('generateSlip').disabled = !ready || state.saving;
        document.getElementById('saveQuotation').textContent = state.saving
            ? (state.quoteId ? 'Updating Quotation...' : 'Saving Quotation...')
            : state.quoteId ? 'Update Quotation' : 'Save Quotation';
    }

    function setLoading(visible, text) {
        const progress = document.getElementById('pageProgress');
        progress.hidden = !visible;
        progress.setAttribute('aria-busy', String(visible));
        if (text) document.getElementById('pageProgressText').textContent = text;
    }

    async function confirmAction(title, text, confirmText) {
        if (window.Swal) {
            const result = await window.Swal.fire({
                title: title,
                text: text,
                icon: 'question',
                showCancelButton: true,
                confirmButtonText: confirmText,
                cancelButtonText: 'Go Back'
            });
            return result.isConfirmed;
        }
        return window.confirm(text);
    }

    function showMessage(message, kind, title) {
        const panel = document.getElementById('pageMessage');
        panel.textContent = message;
        panel.hidden = !message;
        panel.classList.toggle('success', kind === 'success');
        panel.classList.toggle('error', kind !== 'success');
        if (!message || !window.Swal) return;
        void window.Swal.fire({
            title: title || (kind === 'success' ? 'Success' : 'Cannot Continue'),
            text: message,
            icon: kind === 'success' ? 'success' : 'error'
        });
    }
}());
