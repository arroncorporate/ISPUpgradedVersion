(function () {
    'use strict';

    const $ = id => document.getElementById(id);
    const marineProducts = {
        15: {
            name: 'Marine Inland Open Policy',
            policyType: 'Marine Inland Open Policy'
        },
        16: {
            name: 'Marine Export Open Policy',
            policyType: 'Marine Export Open Policy'
        },
        17: {
            name: 'Marine Import Open Policy',
            policyType: 'Marine Import Open Policy'
        },
        18: {
            name: 'Marine Inland Specific Policy',
            policyType: 'Marine Inland Specific Policy',
            specific: true
        },
        19: {
            name: 'Marine Export Specific Policy',
            policyType: 'Marine Export Specific Policy',
            specific: true
        },
        20: {
            name: 'Marine Import Specific Policy',
            policyType: 'Marine Import Specific Policy',
            specific: true
        },
        21: {
            name: 'Marine Sales Turn Over Policy (STOP) Policy',
            policyType: 'Marine Sales Turn Over Policy'
        }
    };
    const state = {
        loginId: sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || '',
        productId: null,
        quoteId: null,
        quotationId: null,
        quoteNumber: '',
        generateSlipStatus: '',
        policyTypes: [],
        locations: [],
        activeLocationIndex: -1,
        claims: [],
        activeClaimIndex: -1,
        isLoadingQuote: false,
        isSaving: false,
        quotationLoaded: false,
        hasUnsavedChanges: false,
        claimYears: ['2021-2022', '2022-2023', '2023-2024', '2024-2025', '2025-2026']
    };

    document.addEventListener('DOMContentLoaded', initialize);

    async function initialize() {
        if (!configureProduct()) return;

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
            localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
        });

        bindEvents();
        addSpecialConditionRow();
        renderClaimYearRows();
        calculatePremium();

        const tasks = [
            loadEntities(),
            loadClauses(),
            loadSpecialConditions(),
            loadPolicyTypes(),
            loadInsuranceCompanies()
        ];
        await Promise.allSettled(tasks);
        if (state.quoteId !== null) {
            await loadQuotation();
        } else {
            updateSaveActions();
        }
    }

    function configureProduct() {
        const params = new URLSearchParams(window.location.search.replace(/^\?+/, ''));
        const quoteIdPresent = [...params.keys()].some(key => key.toLowerCase() === 'quoteid');
        const quotationIdPresent = [...params.keys()].some(key => key.toLowerCase() === 'quotationid');
        state.quoteId = getQueryNumber(params, 'quoteid', 'quoteId');
        state.quotationId = getQueryNumber(params, 'quotationId', 'quotationid');
        if ((quoteIdPresent && state.quoteId === null) ||
            (quotationIdPresent && (!quoteIdPresent || state.quotationId === null))) {
            showMessage('A valid quoteid is required, and quotationId must be valid when provided.', false);
            document.querySelectorAll('.form-actions button').forEach(button => {
                button.disabled = true;
            });
            return false;
        }

        const requestedProductId = Number(params.get('productId') || params.get('Info') || 21);
        const product = marineProducts[requestedProductId];
        if (!product) {
            showMessage('Select a valid Marine product (15-21) in the URL.', false);
            document.querySelectorAll('.form-actions button').forEach(button => {
                button.disabled = true;
            });
            return false;
        }

        state.productId = requestedProductId;
        document.body.dataset.productId = String(requestedProductId);
        const policyGrid = document.querySelector('.policy-grid');
        policyGrid.dataset.productSpecific = String(Boolean(product.specific));
        document.title = product.name;
        $('productHeading').textContent = product.name;
        $('policyTypeSearch').value = product.policyType;
        $('policyTypeSearch').disabled = true;

        document.querySelectorAll('[data-product-hide="specific"]').forEach(field => {
            field.hidden = Boolean(product.specific);
        });
        document.querySelectorAll('[data-product-show="specific"]').forEach(field => {
            field.hidden = !product.specific;
        });

        if (product.specific) {
            const journeyFields = document.querySelectorAll('.product-journey');
            journeyFields[0].style.gridArea = 'journey-from';
            journeyFields[1].style.gridArea = 'journey-to';
            $('basisInland').value = 'Invoice/CIF/FOB/C&F/Ex Work + 10%';
            $('basisExport').value = 'Invoice/CIF/FOB/C&F/Ex Work + 10%';
            $('basisImport').value = 'Invoice/CIF/FOB/C&F/Ex Work + 10%';
            $('sendingLimitLabel').textContent = 'Invoice Details :';
            $('locationLimitLabel').textContent = 'BL/LR Details :';
            $('sumInsuredLabel').textContent = 'Sum Insured in INR :';
        }
        return true;
    }

    function getQueryNumber(params, ...names) {
        const key = [...params.keys()].find(item =>
            names.some(name => item.toLowerCase() === name.toLowerCase()));
        if (!key) return null;
        const value = Number(params.get(key));
        return Number.isSafeInteger(value) && value > 0 ? value : null;
    }

    function bindEvents() {
        $('listedEntity').addEventListener('change', () => {
            void loadCompanies();
        });
        $('companyControl').addEventListener('click', event => {
            if (event.target.closest('.company-chip button')) return;
            void openCompanyOptions();
            $('companySearch').focus();
        });
        $('companySearch').addEventListener('input', renderCompanyOptions);
        $('companySearch').addEventListener('focus', () => void openCompanyOptions());
        $('companySearch').addEventListener('keydown', event => {
            if (event.key === 'Escape') {
                closeCompanyPicker();
                $('companySearch').blur();
            }
        });
        document.addEventListener('click', event => {
            if (!event.target.closest('.company-picker')) closeCompanyPicker();
        });
        $('companies').addEventListener('change', onCompaniesSelected);
        $('policyTypeSearch').addEventListener('input', onPolicyTypeSearch);
        $('policyStartDate').addEventListener('change', loadDateLookups);
        $('policyStartDate').addEventListener('change', setPolicyEndDate);
        $('locationPrevious').addEventListener('click', () => moveLocation(-1));
        $('locationNext').addEventListener('click', () => moveLocation(1));
        $('locationNumber').addEventListener('change', onLocationNumberChange);
        $('locationCompany').addEventListener('change', calculateLocationPremium);
        ['locationImport', 'locationDomestic', 'locationExportSales', 'locationDomesticSales'].forEach(id => {
            $(id).addEventListener('input', calculateLocationPremium);
            $(id).addEventListener('change', calculateLocationPremium);
        });
        $('locationRate').addEventListener('input', onLocationRateChanged);
        $('locationRate').addEventListener('change', onLocationRateChanged);
        ['locationStampDuty', 'locationApplyTax'].forEach(id => {
            $(id).addEventListener('change', onLocationPremiumOptionChanged);
        });
        $('saveLocation').addEventListener('click', saveLocation);
        $('savedLocationRows').addEventListener('click', onSavedLocationAction);
        $('claimYearRows').addEventListener('input', onClaimYearInput);
        $('saveClaim').addEventListener('click', saveClaim);
        $('clearClaim').addEventListener('click', clearClaimForm);
        $('customConditions').addEventListener('click', event => {
            const button = event.target.closest('.remove-row');
            if (!button) return;
            if ($('customConditions').children.length === 1) {
                button.previousElementSibling.value = '';
            } else {
                button.closest('.custom-condition-row').remove();
            }
            markQuotationChanged();
        });
        $('savedClaims').addEventListener('click', onSavedClaimAction);
        document.querySelectorAll('.section-title').forEach(button => {
            button.addEventListener('click', () => {
                const expanded = button.getAttribute('aria-expanded') === 'true';
                button.setAttribute('aria-expanded', String(!expanded));
                button.nextElementSibling.hidden = expanded;
                if (button.id === 'notesToggle') {
                    $('notesToggleIcon').textContent = expanded ? '+' : '−';
                }
            });
        });
        document.querySelectorAll('[data-open-dialog]').forEach(button => {
            button.addEventListener('click', () => {
                if (button.dataset.openDialog === 'locationDialog') openLocationDialog();
                if (button.dataset.openDialog === 'locationViewDialog') openLocationViewDialog();
                if (button.dataset.openDialog === 'claimDialog') openClaimDialog();
                if (button.dataset.openDialog === 'claimViewDialog') openClaimViewDialog();
            });
        });
        document.querySelectorAll('[data-close-dialog]').forEach(button => {
            button.addEventListener('click', () => button.closest('dialog').close());
        });
        document.querySelectorAll('.editor-dialog').forEach(dialog => {
            dialog.addEventListener('click', event => {
                if (event.target === dialog) dialog.close();
            });
        });
        ['sumInsured', 'rate', 'stampDuty', 'applyTax'].forEach(id => {
            $(id).addEventListener('input', calculatePremium);
            $(id).addEventListener('change', calculatePremium);
        });
        $('saveQuotation').addEventListener('click', () => void saveQuotation());
        $('generateSlip').addEventListener('click', () => {
            if (!window.confirm('Do you want to generate a slip for this quotation?')) return;
            void generateSlip();
        });
        $('addCompare').addEventListener('click', addToCompare);
        $('cancelQuotation').addEventListener('click', () => {
            window.location.assign(`/Marine/view-quotation?Info=${state.productId}`);
        });
        document.addEventListener('input', markQuotationChanged);
        document.addEventListener('change', markQuotationChanged);
    }

    // CLONE MODE (?clone=1): the existing quotation is loaded into the form but kept as a NEW record
    // (quoteId / quotationId / quote number cleared), so "Save Quotation" inserts a new quotation.
    function isCloneMode() {
        const params = new URLSearchParams(window.location.search.replace(/^\?+/, ''));
        const key = [...params.keys()].find(name => name.toLowerCase() === 'clone');
        const value = String(key ? params.get(key) : '').toLowerCase();
        return value === '1' || value === 'true';
    }

    async function loadQuotation() {
        state.isLoadingQuote = true;
        state.quotationLoaded = false;
        updateSaveActions();
        setPageBusy(true, 'Loading...');
        try {
            const quoteUrl = new URLSearchParams();
            if (state.quotationId !== null) {
                quoteUrl.set('quotationId', String(state.quotationId));
            }
            const quotation = await api(
                `/api/marine/view-marine-quotation/${state.quoteId}` +
                (quoteUrl.size ? `?${quoteUrl}` : '')
            );
            state.quotationId = Number(quotation.quotationId);
            if (!Number.isSafeInteger(state.quotationId) || state.quotationId <= 0) {
                throw new Error('The quotation response did not contain a valid quotation ID.');
            }
            const header = quotation.header || {};
            const details = quotation.details || {};
            state.quoteNumber = String(
                getRecordValue(header, 'Marine_QuoteNumber') || ''
            );
            state.generateSlipStatus = String(
                getRecordValue(details, 'Generate_Slip_Status') || ''
            );
            const locations = quotation.locations || [];
            const claims = quotation.claims || [];
            const conditions = quotation.specialConditions || [];
            const savedProductId = Number(getRecordValue(header, 'ProductID'));

            if (savedProductId && savedProductId !== state.productId) {
                throw new Error(
                    `This quotation belongs to Marine product ${savedProductId}; the URL selects product ${state.productId}.`
                );
            }

            const cloning = isCloneMode();
            await populateQuotation(header, details, locations, claims, conditions);
            state.quotationLoaded = true;
            state.hasUnsavedChanges = false;
            if (cloning) {
                // CLONE = INSERT mode: keep every value, but detach from the source record
                state.quoteId = null;
                state.quotationId = null;
                state.quoteNumber = '';
                state.generateSlipStatus = '';
                updateSaveActions();
                showMessage('Clone mode: values are copied from the existing quotation. Click Save Quotation to create a NEW quotation; the original will not be changed.', true);
            } else {
                updateSaveActions();
                updateQuotationUrl();
            }
        } catch (error) {
            state.quotationLoaded = false;
            updateSaveActions();
            showMessage(`Unable to load quotation ${state.quotationId}: ${error.message}`, false);
        } finally {
            state.isLoadingQuote = false;
            setPageBusy(false);
            updateSaveActions();
        }
    }

    async function populateQuotation(header, details, locations, claims, conditions) {
        const entity = getRecordValue(header, 'Marine_Entity');
        const entityOption = [...$('listedEntity').options].find(option =>
            option.textContent.trim().toLowerCase() === String(entity || '').trim().toLowerCase());
        let companyRows = [];
        if (entityOption) {
            $('listedEntity').value = entityOption.value;
            companyRows = await loadCompanies();
        }

        const savedInsuredName = String(getRecordValue(header, 'Marine_InsuredName') || '');
        restoreCompanySelection(savedInsuredName, companyRows);
        setField('address', header, 'Marine_Address');
        setField('email', header, 'Marine_EmailID');
        setField('mobile', header, 'Marine_Mobile');
        setField('clientType', header, 'Marine_clientType');
        setField('deductibles', details, 'Marine_Duty1', 'Marine_Duty');
        setField('policyNotes', details, 'Marine_Notes1', 'Marine_Notes');
        if (!getRecordValue(details, 'Marine_Notes1', 'Marine_Notes')) {
            setField('policyNotes', header, 'Marine_Notes');
        }

        setField('previousPolicyNo', details, 'Marine_previous_policy');
        setDateField('policyStartDate', details, 'Marine_policy_period');
        setDateField('policyEndDate', details, 'Marine_policy_period_too');
        setField('journeyFrom', details, 'Marine_MOT_Journey_From');
        setField('journeyTo', details, 'Marine_MOT_Journey_Too');
        setField('subjectMatters', details, 'Marine_Description_of_Commodity');
        setField('conveyance', details, 'Marine_Conveyance');
        setField('inlandTransit', details, 'Domestic_Purchase');
        setField('dutyTransit', details, 'Marine_Duty');
        setField('exportTransit', details, 'Exports');
        setField('importTransit', details, 'Imports');
        setField('cifTransit', details, 'CIF_Import');
        setField('stockTransit', details, 'Stock_Transfer');
        setField('carrier', details, 'Carrier_Info');
        setField('packing', details, 'Marine_Details_of_Packing');
        setField('basisInland', details, 'Basic_Domestic_Valuation');
        setField('basisExport', details, 'Basic_Export_Valuation');
        setField('basisIgm', details, 'Basic_IGM_Valuation');
        setField('basisImport', details, 'Basic_Import_Valuation');
        setField('basisDuty', details, 'Marine_Basis_of_Valuation_Other');
        setField('basisContainer', details, 'Basic_Container_Valuation');
        setField('perSendingLimit', details, 'Marine_Per_Sending_Limit');
        setField('perLocationLimit', details, 'Marine_Limit_Per_Location');
        setField('annualSumInsured', details, 'Estimated_Turnover');
        setField('sumInsured', details, 'Marine_Total_Sum_Insured', 'Marine_Amount');
        setField('rate', details, 'Marine_Rate');

        $('stampDuty').checked = Number(getRecordValue(details, 'Marine_Stamp_Duty')) > 0;
        $('applyTax').checked = Number(getRecordValue(details, 'Marine_STaxPercent')) > 0;
        $('taxRate').dataset.rate = String(getRecordValue(details, 'Marine_STaxPercent') || 0);
        $('taxRateCaption').textContent = $('applyTax').checked
            ? `${$('taxRate').dataset.rate}%`
            : '';
        const insurerId = getRecordValue(details, 'Marine_InsuranceCompany');
        if ($('policyStartDate').value) {
            setPolicyEndDate();
            void loadDateLookups().then(() => {
                $('insuranceCompany').value = String(insurerId || '');
            });
        } else {
            $('insuranceCompany').value = String(insurerId || '');
        }

        const clauseIds = String(getRecordValue(details, 'Marine_Clauses') || '')
            .split(',')
            .map(value => value.trim())
            .filter(Boolean);
        document.querySelectorAll('#clauses input[type="checkbox"]').forEach(checkbox => {
            checkbox.checked = clauseIds.includes(checkbox.value);
        });

        document.querySelectorAll('#specialConditions .requirement-row').forEach(row => {
            const checkbox = row.querySelector('input[type="checkbox"]');
            const saved = conditions.find(condition =>
                String(getRecordValue(condition, 'Policy_Type')) === checkbox.value);
            if (!saved) return;
            checkbox.checked = true;
            row.querySelector('textarea').value =
                getRecordValue(saved, 'Special_Requirements') || getRecordValue(saved, 'Condition') || '';
        });
        const customConditions = conditions
            .filter(condition => Number(getRecordValue(condition, 'Policy_Type')) === 0)
            .map(condition => String(
                getRecordValue(condition, 'Special_Requirements', 'Condition') || '').trim())
            .filter(Boolean);
        $('customConditions').replaceChildren();
        (customConditions.length ? customConditions : ['']).forEach(value => addSpecialConditionRow(value));
        state.locations = locations.map(location => ({
            company: String(getRecordValue(location, 'Marine_Company_Name') || ''),
            import: Number(getRecordValue(location, 'Marine_Import')) || 0,
            domestic: Number(getRecordValue(location, 'Marine_Domestic')) || 0,
            exportSales: Number(getRecordValue(location, 'Marine_Exports_sales')) || 0,
            domesticSales: Number(getRecordValue(location, 'Marine_Domestic_sales')) || 0,
            rate: Number(getRecordValue(location, 'Marine_Rate')) || 0,
            stampDuty: Number(getRecordValue(location, 'Marine_Stamp_Duty')) > 0,
            applyTax: Number(getRecordValue(location, 'Marine_Service_Tax')) > 0,
            taxRate: Number(getRecordValue(details, 'Marine_STaxPercent')) || 0
        }));
        renderSavedLocations();
        renderLocationNavigation();
        updateLocationSumInsured();

        const groupedClaims = new Map();
        claims.forEach(claim => {
            const company = String(getRecordValue(claim, 'Company_Name') || '');
            const key = company.toLowerCase();
            if (!groupedClaims.has(key)) {
                groupedClaims.set(key, {
                    company,
                    lineOfBusiness: String(getRecordValue(claim, 'Line_of_Business') || ''),
                    rows: []
                });
            }
            const premium = Number(getRecordValue(claim, 'Premium_paid_till')) || 0;
            const claimPaid = Number(getRecordValue(claim, 'Claim_Paid')) || 0;
            const claimOutstanding = Number(getRecordValue(claim, 'Claim_Outstanding')) || 0;
            const incurred = Number(getRecordValue(claim, 'Incurred_Claims')) || claimPaid + claimOutstanding;
            groupedClaims.get(key).rows.push({
                year: String(getRecordValue(claim, 'Year') || ''),
                premium,
                claimPaid,
                claimOutstanding,
                incurred,
                ratio: Number(getRecordValue(claim, 'Claim_experience')) || 0,
                remarks: String(getRecordValue(claim, 'Remarks') || '')
            });
        });
        state.claims = [...groupedClaims.values()];
        renderSavedClaims();
        refreshCompanySelects();

        calculatePremium();
    }

    function setField(id, record, ...keys) {
        const value = getRecordValue(record, ...keys);
        if (value !== null && value !== undefined && $(id)) {
            $(id).value = String(value);
        }
    }

    function setDateField(id, record, ...keys) {
        const value = getRecordValue(record, ...keys);
        if (!value || !$(id)) return;
        const datePart = String(value).match(/^\d{4}-\d{2}-\d{2}/)?.[0];
        const date = new Date(`${datePart || value}T00:00:00`);
        if (!Number.isNaN(date.getTime())) {
            $(id).value = [
                date.getFullYear(),
                String(date.getMonth() + 1).padStart(2, '0'),
                String(date.getDate()).padStart(2, '0')
            ].join('-');
        }
    }

    function getRecordValue(record, ...keys) {
        if (!record || typeof record !== 'object') return null;
        for (const candidate of keys) {
            const key = Object.keys(record).find(name =>
                name.toLowerCase() === candidate.toLowerCase());
            if (key && record[key] !== null && record[key] !== undefined) {
                return record[key];
            }
        }
        return null;
    }


    function getJwtToken() {
        return sessionStorage.getItem('authToken') ||
            localStorage.getItem('authToken') ||
            '';
    }

    async function api(url, options = {}) {
        const token = getJwtToken();

        if (!token) {
            sessionStorage.clear();
            localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
            throw new Error('Login token is missing. Please log in again.');
        }

        const headers = {
            'Authorization': `Bearer ${token}`,
            'X-Login-Id': state.loginId,
            'X-Login-Type': sessionStorage.getItem('loginType') ||
                sessionStorage.getItem('TempLoginType') || '',
            'X-Location-Id': sessionStorage.getItem('LocationID') ||
                sessionStorage.getItem('TempLocation') || '',
            ...(options.headers || {})
        };

        const response = await fetch(url, {
            ...options,
            headers
        });

        if (response.status === 401) {
            sessionStorage.clear();
            localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
            throw new Error('Your session has expired. Please log in again.');
        }

        const data = await response.json().catch(() => null);

        if (!response.ok) {
            throw new Error(
                data?.message ||
                data?.title ||
                `Request failed(${response.status}).`
            );
        }

        return data;
    }


    // async function api(url, options = {}) {
    //     const headers = state.loginId ? {
    //         'X-Login-Id': state.loginId,
    //         'X-Login-Type': sessionStorage.getItem('loginType') ||
    //             sessionStorage.getItem('TempLoginType') || '',
    //         'X-Location-Id': sessionStorage.getItem('LocationID') ||
    //             sessionStorage.getItem('TempLocation') || ''
    //     } : {};
    //     const response = await fetch(url, {
    //         ...options,
    //         headers: { ...headers, ...options.headers }
    //     });
    //     const data = await response.json().catch(() => null);
    //     if (!response.ok) {
    //         throw new Error(data?.message || data?.title || `Request failed (${response.status}).`);
    //     }
    //     return data;
    // }

    async function loadEntities() {
        try {
            const rows = await api('/api/master/entity/listed-entities');
            $('listedEntity').replaceChildren(new Option('Select entity', ''));
            rows.forEach(row => $('listedEntity').add(new Option(row.listedEntity, row.id)));
        } catch (error) {
            showMessage(`Entity lookup: ${error.message}`, false);
        }
    }

    async function loadCompanies() {
        const entityId = $('listedEntity').value;
        $('companies').replaceChildren();
        $('companyOptions').replaceChildren();
        $('companyChips').replaceChildren();
        $('companySearch').value = '';
        $('companyControl').classList.remove('has-companies');
        $('insuredName').value = '';
        $('companySearch').disabled = !entityId;
        $('companySearch').placeholder = entityId
            ? 'Select or search Company Code / Name'
            : 'Select an entity first';
        if (!entityId) return [];
        try {
            const rows = await api(`/api/common/entities/${encodeURIComponent(entityId)}/companies`);
            rows.forEach(row => {
                const name = getRecordValue(row, 'entityName', 'EntityName');
                const code = getRecordValue(row, 'coCode', 'CoCode');
                const option = new Option(`${name} (${code})`, String(code || ''));
                option.dataset.name = String(name || '');
                $('companies').add(option);
            });
            $('companySearch').disabled = rows.length === 0;
            $('companySearch').placeholder = rows.length
                ? 'Select or search Company Code / Name'
                : 'No company codes available';
            refreshCompanySelects();
            renderCompanyOptions();
            return rows;
        } catch (error) {
            showMessage(`Company-code lookup: ${error.message}`, false);
            return [];
        }
    }

    function restoreCompanySelection(savedInsuredName, companyRows) {
        const savedNames = savedInsuredName.split(',')
            .map(name => normalizeCompanyName(name))
            .filter(Boolean);
        const wantedNames = new Set(savedNames);
        const options = [...$('companies').options];
        options.forEach(option => {
            option.selected = wantedNames.has(normalizeCompanyName(option.dataset.name));
        });
        onCompaniesSelected();

        if (!options.some(option => option.selected)) {
            $('insuredName').value = savedInsuredName;
            if (savedInsuredName.trim()) {
                const suffix = companyRows.length
                    ? ' No listed company name matched the saved insured name.'
                    : ' Company codes could not be loaded.';
                showMessage(`Saved insured name was retained, but company codes could not be restored.${suffix}`, false);
            }
            return;
        }

        const restoredNames = new Set(
            options.filter(option => option.selected)
                .map(option => normalizeCompanyName(option.dataset.name)));
        const unmatchedNames = savedNames.filter(name => !restoredNames.has(name));
        if (unmatchedNames.length) {
            $('insuredName').value = savedInsuredName;
            showMessage(
                `Some saved company codes could not be matched: ${unmatchedNames.join(', ')}. The saved insured name was retained.`,
                false);
        } else {
            $('insuredName').value = savedInsuredName;
        }
    }

    function normalizeCompanyName(value) {
        return String(value || '').replace(/\s+/g, ' ').trim().toLocaleLowerCase();
    }

    async function openCompanyOptions() {
        renderCompanyOptions();
        $('companyOptions').hidden = false;
        $('companySearch').setAttribute('aria-expanded', 'true');
        if ($('listedEntity').value && $('companies').options.length === 0) {
            await loadCompanies();
            $('companyOptions').hidden = false;
        }
    }

    function closeCompanyPicker() {
        $('companyOptions').hidden = true;
        $('companySearch').setAttribute('aria-expanded', 'false');
    }

    function renderCompanyOptions() {
        const container = $('companyOptions');
        const filter = $('companySearch').value.trim().toLowerCase();
        const companies = [...$('companies').options].filter(option =>
            `${option.dataset.name || ''} ${option.value}`.toLowerCase().includes(filter));
        container.replaceChildren();
        if (!$('listedEntity').value) {
            addCompanyOptionMessage(container, 'Select an entity first.');
        } else if (companies.length === 0) {
            addCompanyOptionMessage(container, filter ? 'No matching companies.' : 'No company codes available.');
        } else {
            companies.forEach(option => {
                const button = document.createElement('button');
                button.type = 'button';
                button.className = 'company-option';
                button.setAttribute('role', 'option');
                button.setAttribute('aria-selected', String(option.selected));
                button.textContent = `${option.dataset.name || option.textContent} (${option.value})`;
                button.addEventListener('click', event => {
                    event.stopPropagation();
                    option.selected = !option.selected;
                    onCompaniesSelected();
                    renderCompanyOptions();
                    $('companySearch').focus();
                });
                container.appendChild(button);
            });
        }
    }

    function addCompanyOptionMessage(container, text) {
        const message = document.createElement('div');
        message.className = 'company-option company-option-message';
        message.textContent = text;
        container.appendChild(message);
    }

    function onCompaniesSelected() {
        const selected = [...$('companies').selectedOptions];
        refreshCompanySelects();
        const chips = $('companyChips');
        chips.replaceChildren();
        selected.forEach(option => {
            const chip = document.createElement('span');
            chip.className = 'company-chip';
            const label = document.createElement('span');
            label.textContent = `${option.dataset.name || option.textContent} (${option.value})`;
            const remove = document.createElement('button');
            remove.type = 'button';
            remove.textContent = '×';
            remove.setAttribute('aria-label', `Remove ${option.dataset.name || option.value}`);
            remove.addEventListener('click', event => {
                event.stopPropagation();
                option.selected = false;
                onCompaniesSelected();
                renderCompanyOptions();
            });
            chip.append(remove, label);
            chips.appendChild(chip);
        });
        $('companyControl').classList.toggle('has-companies', selected.length > 0);
        $('companySearch').placeholder = selected.length
            ? 'Search companies...'
            : 'Select or search Company Code / Name';
        $('insuredName').value = selected.map(option => option.dataset.name).filter(Boolean).join(', ');
    }

    async function loadPolicyTypes() {
        try {
            const rows = await api('/api/marine/lookups/policy-types');
            state.policyTypes = rows;
            renderPolicyTypes(rows);
        } catch (error) {
            showMessage(`Policy-type lookup: ${error.message}`, false);
        }
    }

    function onPolicyTypeSearch() {
        const searchTerm = $('policyTypeSearch').value.trim();
        if (searchTerm.length < 2) return;
        const exact = state.policyTypes.find(
            item => item.description.toLowerCase() === searchTerm.toLowerCase());
        if (exact) {
            $('basisOfValuation').value = exact.basisOfValuation;
        }
    }

    function renderPolicyTypes(rows) {
        const list = $('policyTypes');
        list.replaceChildren();
        rows.forEach(item => list.appendChild(new Option(item.description, item.description)));
    }

    async function loadDateLookups() {
        const policyStartDate = $('policyStartDate').value;
        if (!policyStartDate) return;

        try {
            const tax = await api(
                `/api/marine/lookups/tax-rate?effectiveDate=${encodeURIComponent(policyStartDate)}`
            );
            $('taxRate').value = `${tax.rate}% (from ${tax.effectiveDate})`;
            $('taxRate').dataset.rate = tax.rate;
            $('taxRateCaption').textContent = `${tax.rate}%`;
        } catch (error) {
            $('taxRate').value = '';
            $('taxRate').dataset.rate = '0';
            $('taxRateCaption').textContent = '';
            showMessage(`Tax-rate lookup: ${error.message}`, false);
        }

        await loadInsuranceCompanies(policyStartDate);
        calculatePremium();
    }

    async function loadInsuranceCompanies(policyStartDate = getTodayLocalDate()) {
        const select = $('insuranceCompany');
        select.replaceChildren(new Option('Loading insurance companies...', ''));
        try {
            const companies = await api(
                `/api/marine/lookups/insurance-companies?policyStartDate=${encodeURIComponent(policyStartDate)}`
            );
            $('insuranceCompany').replaceChildren(new Option('Select insurance company', ''));
            companies.forEach(item => $('insuranceCompany').add(new Option(item.name, item.id)));
            if (companies.length === 0) {
                select.replaceChildren(new Option('No insurance companies available', ''));
            }
        } catch (error) {
            select.replaceChildren(new Option('Unable to load insurers', ''));
            showMessage(`Insurance-company lookup: ${error.message}`, false);
        }
    }

    function getTodayLocalDate() {
        const today = new Date();
        const year = today.getFullYear();
        const month = String(today.getMonth() + 1).padStart(2, '0');
        const day = String(today.getDate()).padStart(2, '0');
        return `${year}-${month}-${day}`;
    }

    function setPolicyEndDate() {
        const startDate = $('policyStartDate').value;
        if (!startDate) return;
        const date = new Date(`${startDate}T00:00:00`);
        date.setFullYear(date.getFullYear() + 1);
        $('policyEndDate').value = [
            date.getFullYear(),
            String(date.getMonth() + 1).padStart(2, '0'),
            String(date.getDate()).padStart(2, '0')
        ].join('-');
    }

    async function loadClauses() {
        try {
            const rows = await api('/api/marine/lookups/clauses?type=Clause');
            const root = $('clauses');
            root.replaceChildren();
            rows
                .filter(item => item.addonId === 0)
                .forEach(item => {
                    const row = document.createElement('label');
                    row.className = 'clause-row';
                    const checkbox = document.createElement('input');
                    checkbox.type = 'checkbox';
                    checkbox.value = item.id;
                    const text = document.createElement('span');
                    text.textContent = item.itemText;
                    row.append(checkbox, text);
                    root.appendChild(row);
                });
            if (!rows.length) root.textContent = 'No clauses returned.';
        } catch (error) {
            $('clauses').textContent = 'Unable to load clauses.';
            showMessage(`Clause lookup: ${error.message}`, false);
        }
    }

    async function loadSpecialConditions() {
        try {
            const rows = await api('/api/marine/lookups/clauses?type=SpecialRequirement');
            const root = $('specialConditions');
            root.replaceChildren();
            rows.forEach(item => {
                const row = document.createElement('div');
                row.className = 'requirement-row';
                const checkbox = document.createElement('input');
                checkbox.type = 'checkbox';
                checkbox.value = item.id;
                const text = document.createElement('span');
                text.textContent = item.itemText;
                const value = document.createElement('textarea');
                value.rows = 2;
                value.setAttribute('aria-label', `Requirement detail for ${item.itemText}`);
                row.append(checkbox, text, value);
                root.appendChild(row);
            });
            if (!rows.length) root.textContent = 'No active conditions returned.';
        } catch (error) {
            $('specialConditions').textContent = 'Unable to load special conditions.';
            showMessage(`Special-condition lookup: ${error.message}`, false);
        }
    }

    function addSpecialConditionRow(value = '') {
        const row = document.createElement('div');
        row.className = 'custom-condition-row';
        const textarea = document.createElement('textarea');
        textarea.rows = 2;
        textarea.value = value;
        textarea.placeholder = 'Enter special condition';
        const remove = document.createElement('button');
        remove.type = 'button';
        remove.className = 'remove-row';
        remove.textContent = '−';
        remove.setAttribute('aria-label', 'Remove special condition');
        row.append(textarea, remove);
        $('customConditions').appendChild(row);
    }

    function refreshCompanySelects() {
        const selected = [...$('companies').selectedOptions];
        const names = [...new Set([
            ...selected.map(option => option.dataset.name || option.textContent.trim()),
            ...state.locations.map(location => location.company).filter(Boolean),
            ...state.claims.map(claim => claim.company).filter(Boolean)
        ])];

        ['locationCompany', 'claimCompany'].forEach(id => {
            const select = $(id);
            const current = select.value;
            select.replaceChildren(new Option('Select Company Name', ''));
            names.forEach(name => select.add(new Option(name, name)));
            if (names.includes(current)) select.value = current;
        });
    }

    function openLocationDialog(locationIndex = -1) {
        refreshCompanySelects();
        if (locationIndex >= 0 && state.locations[locationIndex]) {
            loadLocation(locationIndex);
        } else {
            state.activeLocationIndex = -1;
            clearLocationForm();
        }
        $('locationDialog').showModal();
    }

    function openLocationViewDialog() {
        renderSavedLocations();
        $('locationViewDialog').showModal();
    }

    function clearLocationForm() {
        $('locationNumber').replaceChildren(new Option('New location', 'new'));
        $('locationNumber').value = 'new';
        $('locationCompany').value = state.locations.length === 0
            ? $('locationCompany').options[1]?.value || ''
            : '';
        ['locationImport', 'locationDomestic', 'locationExportSales', 'locationDomesticSales'].forEach(id => {
            $(id).value = '0';
        });
        $('locationRate').value = $('rate').value;
        $('locationStampDuty').checked = $('stampDuty').checked;
        $('locationApplyTax').checked = $('applyTax').checked;
        renderLocationNavigation();
        calculateLocationPremium();
    }

    function loadLocation(index) {
        const location = state.locations[index];
        if (!location) {
            state.activeLocationIndex = -1;
            clearLocationForm();
            return;
        }
        state.activeLocationIndex = index;
        populateLocationNumber();
        $('locationNumber').value = String(index);
        $('locationCompany').value = location.company;
        $('locationImport').value = location.import;
        $('locationDomestic').value = location.domestic;
        $('locationExportSales').value = location.exportSales;
        $('locationDomesticSales').value = location.domesticSales;
        $('locationRate').value = location.rate;
        $('locationStampDuty').checked = location.stampDuty;
        $('locationApplyTax').checked = location.applyTax;
        renderLocationNavigation();
        calculateLocationPremium();
    }

    function populateLocationNumber() {
        const select = $('locationNumber');
        select.replaceChildren();
        state.locations.forEach((location, index) => {
            select.add(new Option(`Location ${index + 1}`, String(index)));
        });
        select.add(new Option('New location', 'new'));
    }

    function renderLocationNavigation() {
        populateLocationNumber();
        if (state.activeLocationIndex >= 0) {
            $('locationNumber').value = String(state.activeLocationIndex);
            $('locationCounter').textContent = `${state.activeLocationIndex + 1} of ${state.locations.length}`;
        } else {
            $('locationNumber').value = 'new';
            $('locationCounter').textContent = `${state.locations.length + 1} of ${state.locations.length + 1}`;
        }
        $('locationPrevious').disabled = state.activeLocationIndex <= 0;
        $('locationNext').disabled = state.activeLocationIndex < 0 || state.activeLocationIndex >= state.locations.length - 1;
    }

    function onLocationNumberChange() {
        const value = $('locationNumber').value;
        if (value === 'new') {
            state.activeLocationIndex = -1;
            clearLocationForm();
        } else {
            loadLocation(Number(value));
        }
    }

    function moveLocation(offset) {
        if (!state.locations.length) return;
        const next = Math.min(Math.max(state.activeLocationIndex + offset, 0), state.locations.length - 1);
        loadLocation(next);
    }

    function locationDraft() {
        return {
            company: $('locationCompany').value,
            import: numberValue('locationImport'),
            domestic: numberValue('locationDomestic'),
            exportSales: numberValue('locationExportSales'),
            domesticSales: numberValue('locationDomesticSales'),
            rate: numberValue('locationRate'),
            stampDuty: $('locationStampDuty').checked,
            applyTax: $('locationApplyTax').checked,
            taxRate: Number($('taxRate').dataset.rate || 0)
        };
    }

    function calculateLocationPremium() {
        const location = locationDraft();
        const sumInsured = location.import + location.domestic + location.exportSales + location.domesticSales;
        const rawPremium = sumInsured * location.rate / 100;
        const premium = roundLikeDotNet(rawPremium);
        const stamp = location.stampDuty ? 1 : 0;
        const gross = premium + stamp;
        const tax = location.applyTax ? roundLikeDotNet(rawPremium * location.taxRate / 100) : 0;
        const payable = gross + tax;

        $('locationTotalSumInsured').textContent = money(sumInsured);
        $('locationStampSumInsured').textContent = money(sumInsured);
        $('locationPremium').textContent = money(premium);
        $('locationStampAmount').textContent = money(stamp);
        $('locationTotalPremium').textContent = money(gross);
        $('locationGrossPremium').textContent = money(gross);
        $('locationTaxRate').textContent = location.applyTax ? `${location.taxRate}%` : '';
        $('locationTaxAmount').textContent = money(tax);
        $('locationPremiumPayable').textContent = money(payable);
    }

    function onLocationRateChanged() {
        $('rate').value = $('locationRate').value;
        calculatePremium();
        calculateLocationPremium();
    }

    function onLocationPremiumOptionChanged(event) {
        const target = event.target.id === 'locationStampDuty' ? 'stampDuty' : 'applyTax';
        $(target).checked = event.target.checked;
        calculatePremium();
        calculateLocationPremium();
    }

    function saveLocation() {
        const location = locationDraft();
        if (!location.company) {
            showMessage('Select a company name before saving the location.', false);
            $('locationCompany').focus();
            return;
        }

        if (state.activeLocationIndex >= 0) {
            state.locations[state.activeLocationIndex] = location;
        } else {
            if (state.locations.length >= 25) {
                showMessage('A maximum of 25 locations can be added.', false);
                return;
            }
            state.locations.push(location);
            state.activeLocationIndex = state.locations.length - 1;
        }

        renderSavedLocations();
        renderLocationNavigation();
        updateLocationSumInsured();
        markQuotationChanged();
        window.alert('Location saved to this quotation form. Save or update the quotation to store it permanently.');
    }

    function renderSavedLocations() {
        const body = $('savedLocationRows');
        body.replaceChildren();
        let totals = { sumInsured: 0, premium: 0, gross: 0, tax: 0, payable: 0 };
        $('savedLocationCount').textContent = `${state.locations.length} ${state.locations.length === 1 ? 'Location' : 'Locations'}`;

        state.locations.forEach((location, index) => {
            const amount = location.import + location.domestic + location.exportSales + location.domesticSales;
            const rawPremium = amount * location.rate / 100;
            const premium = roundLikeDotNet(rawPremium);
            const gross = premium + (location.stampDuty ? 1 : 0);
            const tax = location.applyTax ? roundLikeDotNet(rawPremium * location.taxRate / 100) : 0;
            const payable = gross + tax;
            totals.sumInsured += amount;
            totals.premium += premium;
            totals.gross += gross;
            totals.tax += tax;
            totals.payable += payable;

            const row = document.createElement('tr');
            [
                location.company, money(location.import), money(location.domestic),
                money(location.exportSales), money(location.domesticSales), money(amount),
                `${location.rate}%`, money(premium), money(gross), money(tax), money(payable)
            ].forEach(value => {
                const cell = document.createElement('td');
                cell.textContent = value;
                row.appendChild(cell);
            });
            const action = document.createElement('td');
            action.append(
                createActionButton('Edit', 'edit-location', index),
                createActionButton('Delete', 'delete-location', index)
            );
            row.appendChild(action);
            body.appendChild(row);
        });
        if (!state.locations.length) {
            const row = document.createElement('tr');
            const empty = document.createElement('td');
            empty.colSpan = 12;
            empty.className = 'claims-empty';
            empty.textContent = 'No locations added yet.';
            row.appendChild(empty);
            body.appendChild(row);
        }

        const footer = $('savedLocationFooter');
        footer.replaceChildren();
        if (state.locations.length) {
            const row = document.createElement('tr');
            const label = document.createElement('th');
            label.colSpan = 5;
            label.textContent = 'TOTAL PREMIUM CALCULATION';
            row.appendChild(label);
            [money(totals.sumInsured), '', money(totals.premium), money(totals.gross), money(totals.tax), money(totals.payable), ''].forEach(value => {
                const cell = document.createElement('td');
                cell.textContent = value;
                row.appendChild(cell);
            });
            footer.appendChild(row);
        }
    }

    function onSavedLocationAction(event) {
        const button = event.target.closest('button[data-action]');
        if (!button) return;
        const index = Number(button.dataset.index);
        if (button.dataset.action === 'edit-location') {
            $('locationViewDialog').close();
            openLocationDialog(index);
        }
        if (button.dataset.action === 'delete-location') {
            state.locations.splice(index, 1);
            if (state.activeLocationIndex === index) state.activeLocationIndex = -1;
            else if (state.activeLocationIndex > index) state.activeLocationIndex--;
            renderSavedLocations();
            updateLocationSumInsured();
            markQuotationChanged();
        }
    }

    function updateLocationSumInsured() {
        const total = state.locations.reduce((sum, location) =>
            sum + location.import + location.domestic + location.exportSales + location.domesticSales, 0);
        $('sumInsured').value = total.toFixed(2);
        calculatePremium();
    }

    function renderClaimYearRows(rows = []) {
        const body = $('claimYearRows');
        body.replaceChildren();
        state.claimYears.forEach((year, index) => {
            const saved = rows.find(item => item.year === year) || {};
            const row = document.createElement('tr');
            const label = document.createElement('th');
            label.textContent = year;
            row.appendChild(label);
            [['premium', false], ['claimPaid', false], ['claimOutstanding', false], ['incurred', true], ['remarks', false]].forEach(([field, readOnly]) => {
                const cell = document.createElement('td');
                const input = field === 'remarks' ? document.createElement('input') : document.createElement('input');
                input.dataset.claimField = field;
                input.dataset.year = year;
                input.setAttribute('aria-label', `${year} ${field}`);
                if (field !== 'remarks') {
                    input.type = 'number';
                    input.min = '0';
                    input.step = '0.01';
                    input.value = String(saved[field] || 0);
                } else {
                    input.type = 'text';
                    input.placeholder = 'Remarks';
                    input.value = saved[field] || '';
                }
                input.readOnly = readOnly;
                if (readOnly) input.className = 'claim-incurred';
                cell.appendChild(input);
                row.appendChild(cell);
            });
            body.appendChild(row);
        });
        recalculateClaimRows();
    }

    function onClaimYearInput(event) {
        if (event.target.matches('[data-claim-field="claimPaid"],[data-claim-field="claimOutstanding"]')) {
            recalculateClaimRows();
        }
    }

    function recalculateClaimRows() {
        [...$('claimYearRows').rows].forEach(row => {
            const paid = Number(row.querySelector('[data-claim-field="claimPaid"]').value || 0);
            const outstanding = Number(row.querySelector('[data-claim-field="claimOutstanding"]').value || 0);
            row.querySelector('[data-claim-field="incurred"]').value = (paid + outstanding).toFixed(2);
        });
    }

    function openClaimDialog(claimIndex = -1) {
        refreshCompanySelects();
        clearClaimForm(false);
        const claim = state.claims[claimIndex];
        if (claim) {
            if (![...$('claimCompany').options].some(option => option.value === claim.company)) {
                $('claimCompany').add(new Option(claim.company, claim.company));
            }
            $('claimCompany').value = claim.company;
            $('claimLineOfBusiness').value = claim.lineOfBusiness;
            renderClaimYearRows(claim.rows);
            state.activeClaimIndex = claimIndex;
        }
        $('claimDialog').showModal();
    }

    function openClaimViewDialog() {
        renderSavedClaims();
        $('claimViewDialog').showModal();
    }

    function clearClaimForm(resetCompany = true) {
        if (resetCompany) $('claimCompany').value = '';
        $('claimLineOfBusiness').value = '';
        renderClaimYearRows();
        state.activeClaimIndex = -1;
    }

    function saveClaim() {
        const company = $('claimCompany').value;
        if (!company) {
            showMessage('Select a company name before saving claim details.', false);
            $('claimCompany').focus();
            return;
        }
        const rows = [...$('claimYearRows').rows].map(row => {
            const get = field => row.querySelector(`[data-claim-field="${field}"]`).value;
            const premium = Number(get('premium') || 0);
            const claimPaid = Number(get('claimPaid') || 0);
            const claimOutstanding = Number(get('claimOutstanding') || 0);
            const incurred = claimPaid + claimOutstanding;
            return {
                year: row.querySelector('[data-claim-field="premium"]').dataset.year,
                premium,
                claimPaid,
                claimOutstanding,
                incurred,
                ratio: premium ? Math.round(incurred / premium * 10000) / 100 : 0,
                remarks: get('remarks').trim()
            };
        }).filter(row => row.premium || row.claimPaid || row.claimOutstanding || row.remarks);

        if (!rows.length) {
            showMessage('Enter at least one year of claim or premium data.', false);
            return;
        }

        const claim = { company, lineOfBusiness: $('claimLineOfBusiness').value.trim(), rows };
        if (state.activeClaimIndex >= 0) {
            state.claims[state.activeClaimIndex] = claim;
        } else {
            const existingIndex = state.claims.findIndex(item => item.company === company);
            if (existingIndex >= 0) state.claims[existingIndex] = claim;
            else state.claims.push(claim);
        }
        renderSavedClaims();
        clearClaimForm();
        markQuotationChanged();
        window.alert('Claim details saved to this quotation form. Save or update the quotation to store them permanently.');
    }

    function renderSavedClaims() {
        const root = $('savedClaims');
        root.replaceChildren();
        state.claims.forEach((claim, index) => {
            const card = document.createElement('section');
            card.className = 'saved-claim-card';
            const heading = document.createElement('div');
            heading.className = 'saved-claim-heading';
            const company = document.createElement('strong');
            company.textContent = claim.company;
            const lob = document.createElement('span');
            lob.textContent = claim.lineOfBusiness ? `LOB: ${claim.lineOfBusiness}` : '';
            const actions = document.createElement('div');
            actions.append(
                createActionButton('Edit', 'edit-claim', index),
                createActionButton('Delete', 'delete-claim', index)
            );
            heading.append(company, lob, actions);
            card.appendChild(heading);

            const scroll = document.createElement('div');
            scroll.className = 'table-scroll';
            const table = document.createElement('table');
            table.className = 'editor-table saved-claim-table';
            const thead = document.createElement('thead');
            const header = document.createElement('tr');
            ['Year', 'Premium bef. GST (Rs.)', 'Claims Paid', 'Outstanding Claims', 'Incurred Claims (Rs.)', 'Claims Ratio (%)', 'Remarks'].forEach(value => {
                const cell = document.createElement('th');
                cell.textContent = value;
                header.appendChild(cell);
            });
            thead.appendChild(header);
            const tbody = document.createElement('tbody');
            claim.rows.forEach(item => {
                const row = document.createElement('tr');
                [item.year, money(item.premium), money(item.claimPaid), money(item.claimOutstanding), money(item.incurred), `${item.ratio.toFixed(2)} %`, item.remarks || ''].forEach(value => {
                    const cell = document.createElement('td');
                    cell.textContent = value;
                    row.appendChild(cell);
                });
                tbody.appendChild(row);
            });
            table.append(thead, tbody);
            scroll.appendChild(table);
            card.appendChild(scroll);
            root.appendChild(card);
        });
        if (!state.claims.length) {
            const empty = document.createElement('div');
            empty.className = 'claims-empty';
            empty.textContent = 'No claim details added yet.';
            root.appendChild(empty);
        }
    }

    function onSavedClaimAction(event) {
        const button = event.target.closest('button[data-action]');
        if (!button) return;
        const index = Number(button.dataset.index);
        if (button.dataset.action === 'edit-claim') {
            if (!state.claims[index]) return;
            $('claimViewDialog').close();
            openClaimDialog(index);
        }
        if (button.dataset.action === 'delete-claim') {
            state.claims.splice(index, 1);
            if (state.activeClaimIndex === index) clearClaimForm();
            else if (state.activeClaimIndex > index) state.activeClaimIndex--;
            renderSavedClaims();
            markQuotationChanged();
        }
    }

    function createActionButton(text, action, index) {
        const button = document.createElement('button');
        button.type = 'button';
        button.dataset.action = action;
        button.dataset.index = String(index);
        button.className = `table-action ${action.startsWith('delete') ? 'delete-action' : ''}`;
        button.textContent = text;
        return button;
    }

    function calculatePremium() {
        const sumInsured = numberValue('sumInsured');
        const rate = numberValue('rate');
        const taxRate = $('applyTax').checked ? Number($('taxRate').dataset.rate || 0) : 0;
        const stampAmount = $('stampDuty').checked ? 1 : 0;
        const rawPremium = sumInsured * rate / 100;
        const roundedPremium = roundLikeDotNet(rawPremium);
        const grossPremium = roundedPremium + stampAmount;
        const taxAmount = roundLikeDotNet(rawPremium * taxRate / 100);
        const premiumPayable = grossPremium + taxAmount;
        const excessPremium = 0;

        $('sumInsuredTotal').textContent = money(sumInsured);
        $('premium').textContent = money(roundedPremium);
        $('stampAmount').textContent = money(stampAmount);
        $('stampPremium').textContent = money(stampAmount);
        $('totalPremium').textContent = money(grossPremium);
        $('grossPremium').textContent = money(grossPremium);
        $('taxAmount').textContent = money(taxAmount);
        $('premiumPayable').textContent = money(premiumPayable);
        $('excessPremium').textContent = money(excessPremium);
        $('taxRow').hidden = !$('applyTax').checked;
    }

    function numberValue(id) {
        const value = Number($(id).value);
        return Number.isFinite(value) ? value : 0;
    }

    function money(value) {
        return new Intl.NumberFormat('en-IN', { maximumFractionDigits: 0 }).format(value);
    }

    function roundLikeDotNet(value) {
        const lower = Math.floor(value);
        const fraction = value - lower;
        const tolerance = Number.EPSILON * Math.max(1, Math.abs(value)) * 2;
        if (Math.abs(fraction - 0.5) <= tolerance) {
            return lower % 2 === 0 ? lower : lower + 1;
        }
        return Math.round(value);
    }

    function markQuotationChanged() {
        if (state.quoteId !== null && state.quotationLoaded && !state.isLoadingQuote) {
            state.hasUnsavedChanges = true;
        }
    }

    // Opens the comparison page: what each insurance company answered for the RFQ sent from Generate Slip.
    function addToCompare() {
        if (state.quoteId === null || state.quotationId === null) {
            showSaveMessage('Please save the quotation first before adding to compare.', false);
            return;
        }
        if (!state.quotationLoaded) {
            showSaveMessage('The saved quotation has not loaded successfully. Reload it before adding to compare.', false);
            return;
        }
        if (state.hasUnsavedChanges &&
            !window.confirm('You have unsaved changes. Open the comparison without saving them?')) return;

        const query = new URLSearchParams({
            Info: String(state.productId),
            quoteId: String(state.quoteId),
            quotationId: String(state.quotationId)
        });
        window.location.assign(`/Marine/AddToCompare.html?${query}`);
    }

    async function generateSlip() {
        if (state.quoteId !== null && !state.quotationLoaded) {
            showSaveMessage('The saved quotation has not loaded successfully. Reload it before generating a slip.', false);
            return;
        }
        if (state.quoteId !== null && state.quotationId !== null && !state.hasUnsavedChanges) {
            navigateToSlip();
            return;
        }
        await saveQuotation(true);
    }

    async function saveQuotation(generateSlipAfterSave = false) {
        if (state.isSaving) return false;
        if (state.quoteId !== null && !state.quotationLoaded) {
            showSaveMessage('The saved quotation has not loaded successfully. It cannot be updated yet.', false);
            return false;
        }

        const requiredFields = [
            ['listedEntity', 'Select an entity.'],
            ['address', 'Enter the insured address.'],
            ['email', 'Enter a valid email address.'],
            ['mobile', 'Enter a valid 10-digit mobile number.'],
            ['insuranceCompany', 'Select an insurance company.'],
            ['policyStartDate', 'Select the policy start date.'],
            ['policyEndDate', 'Select the policy end date.'],
            ['policyTypeSearch', 'Select a policy type.']
        ];
        for (const [id, message] of requiredFields) {
            const field = $(id);
            if (!field.value.trim() || !field.validity.valid) {
                showSaveMessage(message, false);
                return false;
            }
        }
        if (!$('insuredName').value.trim()) {
            showSaveMessage('Select at least one company code to set the insured name.', false);
            $('companySearch').focus();
            return false;
        }
        if (!/^\d{10}$/.test($('mobile').value.trim())) {
            showSaveMessage('Enter a valid 10-digit mobile number.', false);
            $('mobile').focus();
            return false;
        }
        if ($('policyEndDate').value <= $('policyStartDate').value) {
            showSaveMessage('The policy end date must be after the start date.', false);
            $('policyEndDate').focus();
            return false;
        }

        const policyType = $('policyTypeSearch').value.trim();
        const policy = state.policyTypes.find(item =>
            item.description.toLowerCase() === policyType.toLowerCase());
        const sumInsured = numberValue('sumInsured');
        const rate = numberValue('rate');
        const rawPremium = sumInsured * rate / 100;
        const premium = roundLikeDotNet(rawPremium);
        const stamp = $('stampDuty').checked ? 1 : 0;
        const grossPremium = premium + stamp;
        const taxRate = $('applyTax').checked ? Number($('taxRate').dataset.rate || 0) : 0;
        const taxAmount = roundLikeDotNet(rawPremium * taxRate / 100);
        const premiumPayable = grossPremium + taxAmount;
        const selectedSpecialConditions = [
            ...document.querySelectorAll('#specialConditions .requirement-row')
        ].filter(row => row.querySelector('input[type="checkbox"]').checked)
            .map(row => ({
                id: Number(row.querySelector('input[type="checkbox"]').value),
                condition: row.querySelector('span').textContent.trim(),
                specialRequirement: row.querySelector('textarea').value.trim()
            }));
        const customSpecialConditions = [
            ...$('customConditions').querySelectorAll('.custom-condition-row textarea')
        ].map(textarea => textarea.value.trim()).filter(Boolean)
            .map(condition => ({ id: 0, condition, specialRequirement: condition }));
        const checkSales = $('checkExport').checked;
        const checkPurchase = $('checkPurchase').checked;
        const checkCif = $('checkCif').checked;
        const payload = {
            quoteId: state.quoteId,
            quotationId: state.quotationId,
            productId: state.productId,
            listedEntityId: Number($('listedEntity').value),
            companyCode: $('companies').selectedOptions[0]?.value || '',
            entity: $('listedEntity').selectedOptions[0].textContent.trim(),
            insuredName: $('insuredName').value.trim(),
            address: $('address').value.trim(),
            email: $('email').value.trim(),
            mobile: $('mobile').value.trim(),
            policyStartDate: $('policyStartDate').value,
            policyEndDate: $('policyEndDate').value,
            previousPolicyNumber: $('previousPolicyNo').value.trim(),
            policyType,
            conveyance: $('conveyance').value.trim(),
            packingDetails: $('packing').value.trim(),
            modeOfTransit: policy?.modeOfTransit || '',
            journeyFrom: $('journeyFrom').value.trim(),
            journeyTo: $('journeyTo').value.trim(),
            commodityDescription: $('subjectMatters').value.trim(),
            basisOfValuation: policy?.basisOfValuation || '',
            otherBasisOfValuation: $('basisDuty').value.trim(),
            limitPerLocation: $('perLocationLimit').value.trim() ||
                $('perSendingLimit').value.trim(),
            insuranceCompanyId: Number($('insuranceCompany').value),
            description: $('subjectMatters').value.trim(),
            sumInsured,
            rate,
            premium,
            stampDuty: $('stampDuty').checked,
            totalPremium: grossPremium,
            grossPremium,
            taxAmount,
            taxRate,
            premiumPayable,
            deductibles: $('deductibles').value.trim(),
            notes: $('policyNotes').value.trim(),
            generateSlipStatus: state.generateSlipStatus,
            stopApply: [
                checkSales ? 'Sales' : '',
                checkPurchase ? 'Purchase' : '',
                checkCif ? 'CIF' : ''
            ].filter(Boolean).join(','),
            domesticPurchase: $('checkPurchase').checked ? $('inlandTransit').value.trim() : '',
            domesticSales: $('checkPurchase').checked ? $('inlandTransit').value.trim() : '',
            exports: $('checkExport').checked ? $('exportTransit').value.trim() : '',
            imports: $('checkImport').checked ? $('importTransit').value.trim() : '',
            cifImport: checkCif ? $('cifTransit').value.trim() : '',
            stockTransfer: $('checkStockTransfer').checked ? $('stockTransit').value.trim() : '',
            carrierInfo: $('checkCarrier').checked ? $('carrier').value.trim() : '',
            domesticValuation: $('basisInland').value.trim(),
            exportValuation: $('basisExport').value.trim(),
            igmValuation: $('basisIgm').value.trim(),
            importValuation: $('basisImport').value.trim(),
            containerValuation: $('basisContainer').value.trim(),
            estimatedTurnover: $('annualSumInsured').value,
            checkSales,
            checkPurchase,
            checkCif,
            clauseIds: [...document.querySelectorAll('#clauses input[type="checkbox"]:checked')]
                .map(checkbox => Number(checkbox.value)),
            specialConditions: [...selectedSpecialConditions, ...customSpecialConditions],
            locations: state.locations.map(location => ({
                company: location.company,
                import: location.import,
                domestic: location.domestic,
                exportSales: location.exportSales,
                domesticSales: location.domesticSales,
                rate: location.rate,
                stampDuty: location.stampDuty,
                applyTax: location.applyTax,
                taxRate: location.taxRate
            })),
            claims: state.claims.flatMap(claim => claim.rows.map(row => ({
                company: claim.company,
                lineOfBusiness: claim.lineOfBusiness,
                year: row.year,
                premium: row.premium,
                claimPaid: row.claimPaid,
                claimOutstanding: row.claimOutstanding,
                incurred: row.incurred,
                claimExperience: row.ratio,
                remarks: row.remarks
            })))
        };

        const isUpdate = state.quoteId !== null;
        const previousQuotationId = state.quotationId;
        state.isSaving = true;
        updateSaveActions();
        setPageBusy(true, isUpdate ? 'Updating...' : 'Saving...');
        try {
            const result = await api(
                isUpdate ? '/api/marine/update-quotation' : '/api/marine/save-quotation',
                {
                    method: isUpdate ? 'PUT' : 'POST',
                    headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify(payload)
                });
            state.quoteId = Number(result.quoteId ?? result.QuoteId);
            state.quotationId = Number(result.quotationId ?? result.QuotationId);
            state.quoteNumber = String(result.quoteNumber ?? result.QuoteNumber ?? '');
            if (!Number.isSafeInteger(state.quoteId) || state.quoteId <= 0 ||
                !Number.isSafeInteger(state.quotationId) || state.quotationId <= 0) {
                throw new Error('The save response did not include valid quotation identifiers.');
            }
            state.quotationLoaded = true;
            state.hasUnsavedChanges = false;
            updateQuotationUrl();
            if (generateSlipAfterSave) {
                navigateToSlip();
            } else {
                const message = result.message || result.Message ||
                    (isUpdate ? 'Quotation updated successfully.' : 'Quotation saved successfully.');
                showSaveMessage(
                    state.quoteNumber ? `${message} Quote Number: ${state.quoteNumber}` : message,
                    true);
            }
            return true;
        } catch (error) {
            showSaveMessage(`Unable to ${isUpdate ? 'update' : 'save'} quotation: ${error.message}`, false);
            return false;
        } finally {
            state.isSaving = false;
            setPageBusy(false);
            updateSaveActions();
        }
    }

    function updateQuotationUrl() {
        const url = new URL(window.location.href);
        url.searchParams.set('Info', String(state.productId));
        [...url.searchParams.keys()].forEach(key => {      // a saved clone is now a normal quotation
            if (key.toLowerCase() === 'clone') url.searchParams.delete(key);
        });
        if (state.quoteId !== null)
            url.searchParams.set('quoteid', String(state.quoteId));
        if (state.quotationId !== null)
            url.searchParams.set('quotationId', String(state.quotationId));
        window.history.replaceState(null, '', url);
    }

    function updateSaveActions() {
        const saveButton = $('saveQuotation');
        const slipButton = $('generateSlip');
        const quotationIsLoading = state.quoteId !== null && !state.quotationLoaded;
        saveButton.textContent = state.isSaving
            ? (state.quoteId === null ? 'Saving...' : 'Updating...')
            : state.quoteId === null ? 'Save Quotation' : 'Update Quotation';
        saveButton.disabled = state.isSaving || quotationIsLoading;
        slipButton.disabled = state.isSaving || quotationIsLoading;
        const compareButton = $('addCompare');
        //if (compareButton) compareButton.end = state.isSaving || quotationIsLoading;
        document.querySelectorAll(
            '[data-open-dialog="locationDialog"], [data-open-dialog="locationViewDialog"], ' +
            '[data-open-dialog="claimDialog"], [data-open-dialog="claimViewDialog"]'
        ).forEach(button => {
            button.disabled = quotationIsLoading;
        });
    }

    function setPageBusy(isBusy, message = '') {
        const progress = $('pageProgress');
        progress.hidden = !isBusy;
        if (isBusy)
            $('pageProgressText').textContent = message;
        document.querySelector('.marine-page').setAttribute('aria-busy', String(isBusy));
    }

    function navigateToSlip() {
        const query = new URLSearchParams({
            Info: String(state.productId),
            quoteid: String(state.quoteId),
            quotationId: String(state.quotationId)
        });
        window.location.assign(`/Marine/generate-slip.html?${query}`);
    }

    function showMessage(message, success) {
        const element = $('message');
        element.textContent = message;
        element.className = success ? 'message success' : 'message error';
        element.hidden = false;
    }

    function showSaveMessage(message, success) {
        showMessage(message, success);
    }
}());