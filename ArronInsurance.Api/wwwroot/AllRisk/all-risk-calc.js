(function () {
    'use strict';

    const products = {
        '40': {
            name: 'Public Liability Insurance - Industrial Policy',
            premiumFields: ['terrorismPremium'],
            locationPremiumFields: ['netPremium'],
            riskDescription: false,
            locationFields: ['paidUpCapital', 'turnover', 'limitOfLiability']
        },
        '41': {
            name: 'Public Liability Insurance - Non-industrial Policy',
            premiumFields: ['terrorismPremium'],
            locationPremiumFields: ['netPremium'],
            riskDescription: false,
            locationFields: ['paidUpCapital', 'turnover', 'limitOfLiability']
        },
        '42': {
            name: 'Public Liability Insurance - Act Policy',
            premiumFields: ['terrorismPremium', 'erf'],
            locationPremiumFields: ['netPremium'],
            riskDescription: false,
            locationFields: ['paidUpCapital', 'turnover', 'limitOfLiability']
        },
        '50': {
            name: 'All Risk Insurance Policy',
            premiumFields: ['terrorismPremium'],
            locationPremiumFields: ['netPremium', 'stfiPremium', 'eqPremium'],
            riskDescription: true,
            locationFields: ['annualTurnover']
        }
    };
    const premiumComponents = {
        terrorismPremium: { rowId: 'terrorismRow', payloadField: 'terrorismPremium' },
        erf: { rowId: 'erfRow', payloadField: 'erfPremium' }
    };
    const locationPremiumFields = {
        netPremium: {
            containerId: 'locationNetPremiumField',
            inputId: 'locationNetPremium',
            simpleInputId: 'locationNetPremiumSimple',
            label: 'Net Premium'
        },
        stfiPremium: {
            containerId: 'locationStfiPremiumField',
            inputId: 'locationStfiPremium',
            label: 'STFI Premium'
        },
        eqPremium: {
            containerId: 'locationEqPremiumField',
            inputId: 'locationEqPremium',
            label: 'EQ Premium'
        }
    };
    const locationFields = {
        paidUpCapital: {
            containerId: 'locationLiabilityFields',
            inputId: 'locationPaidUpCapital',
            label: 'Paid Up Capital'
        },
        turnover: {
            containerId: 'locationTurnoverField',
            inputId: 'locationTurnover',
            label: 'Turn Over'
        },
        limitOfLiability: {
            containerId: 'locationLimitField',
            inputId: 'locationLimit',
            label: 'Limit of Liability (AOA)'
        },
        annualTurnover: {
            containerId: 'locationAnnualTurnoverField',
            inputId: 'locationAnnualTurnover',
            label: 'Annual Turnover (Rs.)'
        }
    };

    const $ = id => document.getElementById(id);
    const params = new URLSearchParams(window.location.search);
    const productId = params.get('Info');
    const product = productId ? products[productId] : null;
    const state = {
        loginId: sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || '',
        entityId: 0,
        companies: [],
        selectedCompanyIds: [],
        companyRequestId: 0,
        companiesLoadedForEntity: null,
        companiesLoading: false,
        associatedProducts: [],
        associatedProductsLoaded: false,
        associatedProductsRequest: null,
        locations: [],
        usesLegacyPremiumTotals: false,
        hasLegacyPremiumAllocation: false,
        legacyPremiumTotals: null,
        editingLocationNo: null,
        quoteId: null,
        quotationId: null,
        quoteNumber: '',
        isLoadingQuote: false,
        isSaving: false,
        activeRequests: 0,
        hasUnsavedChanges: false
    };

    $('year').textContent = new Date().getFullYear();

    if (!product) {
        $('pageTitle').textContent = 'Unsupported Product';
        $('pageMessage').textContent = 'A valid Info value is required. Supported product IDs are 40, 41, 42, and 50.';
        $('pageMessage').hidden = false;
        $('calculationForm').hidden = true;
        return;
    }

    $('productId').value = productId;
    $('pageTitle').textContent = product.name;
    document.title = `${product.name} - Calculation`;
    Object.entries(premiumComponents).forEach(([fieldId, component]) =>
        setVisible(component.rowId, product.premiumFields.includes(fieldId)));
    setVisible('stfiRow', product.locationPremiumFields.includes('stfiPremium'));
    setVisible('eqRow', product.locationPremiumFields.includes('eqPremium'));
    Object.entries(locationPremiumFields).forEach(([fieldId, field]) =>
        setVisible(field.containerId,
            productId === '50' && product.locationPremiumFields.includes(fieldId)));
    setVisible('locationNetPremiumSimpleField', productId !== '50');
    setVisible('locationPremiumTableField', productId === '50');
    setVisible('riskDescriptionField', product.riskDescription);
    Object.entries(locationFields).forEach(([fieldId, field]) =>
        setVisible(field.containerId, product.locationFields.includes(fieldId)));
    $('riskDescription').required = product.riskDescription;

    document.querySelectorAll('.premium-component').forEach(input => {
        input.addEventListener('input', updatePremium);
    });
    $('addGst').addEventListener('change', updatePremium);
    $('companyControl').addEventListener('click', event => {
        if (event.target.closest('.all-risk-chip button')) return;
        openCompanyOptions();
        $('companySearch').focus();
    });
    $('companySearch').addEventListener('input', renderCompanyOptions);
    $('companySearch').addEventListener('focus', openCompanyOptions);
    $('companySearch').addEventListener('keydown', event => {
        if (event.key === 'Escape') {
            closeCompanyOptions();
            $('companySearch').blur();
        }
    });
    document.addEventListener('click', event => {
        if (!event.target.closest('.all-risk-company-picker')) closeCompanyOptions();
    });
    $('entity').addEventListener('change', onEntityChanged);
    $('riskDescription').addEventListener('change', updateRiskDescriptionSelection);
    $('locationNo').addEventListener('change', loadLocationForm);
    $('saveLocation').addEventListener('click', saveLocation);
    $('cancelLocationEdit').addEventListener('click', resetLocationForm);
    [
        'locationCompany',
        'typeOfPlant',
        'locationPaidUpCapital',
        'locationTurnover',
        'locationLimit',
        'locationAnnualTurnover',
        'locationNetPremium',
        'locationNetPremiumSimple',
        'locationStfiPremium',
        'locationEqPremium',
        'locationAddress',
        'configuration'
    ].forEach(id => {
        $(id).addEventListener('input', () => clearLocationFieldError(id));
        $(id).addEventListener('change', () => clearLocationFieldError(id));
    });
    $('locationRows').addEventListener('click', onLocationAction);
    $('notesToggle').addEventListener('click', toggleNotes);
    $('saveQuotation').addEventListener('click', () => void saveQuotation());
    $('generateSlip').addEventListener('click', () => void generateSlip());
    $('cancelQuotation').addEventListener('click', () => void cancelQuotation());
    $('calculationForm').addEventListener('input', markQuoteChanged);
    $('calculationForm').addEventListener('change', markQuoteChanged);
    $('calculationForm').addEventListener('reset', () => {
        window.setTimeout(() => {
            $('productId').value = productId;
            state.quoteId = null;
            state.quotationId = null;
            state.quoteNumber = '';
            state.hasUnsavedChanges = false;
            updateActionButtons();
            state.selectedCompanyIds = [];
            state.entityId = 0;
            state.companies = [];
            state.companiesLoadedForEntity = null;
            state.locations = [];
            state.editingLocationNo = null;
            state.usesLegacyPremiumTotals = false;
            state.hasLegacyPremiumAllocation = false;
            state.legacyPremiumTotals = null;
            $('legacyPremiumNotice').hidden = true;
            updateRiskDescriptionSelection();
            renderCompanyChips();
            updateLocationCompanies();
            renderLocations();
            resetLocationForm();
            updatePremium();
        }, 0);
    });

    renderLocationNumbers();
    renderLocationHeaders();
    renderLocations();
    resetLocationForm();
    updateRiskDescriptionSelection();
    updatePremium();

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

    const requestedQuoteId = Number(params.get('quoteId') || params.get('QuoteId') || 0);
    const requestedQuotationId = Number(params.get('quotationId') || params.get('QuotationId') || 0);
    Promise.all([loadEntities(), loadInsuranceCompanies()])
        .then(async () => {
            if (requestedQuoteId > 0)
                await loadQuote(requestedQuoteId, requestedQuotationId > 0 ? requestedQuotationId : null);
        })
        .catch(error => showMessage(error.message, false, 'Unable to Load Data', false));

    function setVisible(id, visible) {
        $(id).hidden = !visible;
    }

    function toggleNotes() {
        const body = $('notesBody');
        const open = body.hidden;
        body.hidden = !open;
        $('notesToggle').setAttribute('aria-expanded', String(open));
        $('notesToggleIcon').textContent = open ? '-' : '+';
    }

    function loadAssociatedProducts() {
        if (state.associatedProductsLoaded) return Promise.resolve();
        if (state.associatedProductsRequest) return state.associatedProductsRequest;

        const select = $('associatedProduct');
        select.replaceChildren(new Option('Loading products...', '0,0'));
        select.disabled = true;
        state.associatedProductsRequest = api('/api/all-risk/lookups/products')
            .then(result => {
                const products = Array.isArray(result) ? result : (result?.data || []);
                state.associatedProducts = products.map(item => ({
                    departmentId: item.departmentId ?? item.DepartmentId,
                    departmentName: item.departmentName ?? item.DepartmentName ?? '',
                    productId: item.productId ?? item.ProductId,
                    productName: item.productName ?? item.ProductName ?? ''
                }));
                state.associatedProductsLoaded = true;
                renderAssociatedProducts();
            })
            .finally(() => {
                state.associatedProductsRequest = null;
                select.disabled = false;
            });

        return state.associatedProductsRequest;
    }

    function renderAssociatedProducts() {
        const select = $('associatedProduct');
        select.replaceChildren(new Option('Select Product', '0,0'));
        state.associatedProducts.forEach(item => {
            select.add(new Option(
                `${item.departmentName}- ${item.productName}`,
                `${item.departmentId},${item.productId}`
            ));
        });
    }

    function updateRiskDescriptionSelection() {
        if (!product.riskDescription) return;

        const selectedType = $('riskDescription').value;
        const transactionPrompts = {
            Endorsement: ['Select Endorsement For', 'Endorsement Policy'],
            Installments: ['Select Installment For', 'Installment Policy'],
            'Addition & Deletions': ['Select Addition & Deletions For', 'Addition & Deletions Policy'],
            Certificate: ['Select Certificate For', 'Certificate Policy'],
            Extension: ['Select Extension For', 'Extension Policy']
        };
        const transaction = transactionPrompts[selectedType];
        const isTransaction = Boolean(transaction);

        setVisible('associatedProductField', isTransaction);
        setVisible('riskDescriptionSpacer', !isTransaction);
        $('associatedProductLabel').textContent = transaction?.[0] || 'Select Product For';
        $('associatedProduct').required = isTransaction;
        $('associatedProduct').value = '0,0';
        $('pageTitle').textContent = transaction?.[1] || product.name;
        document.title = `${transaction?.[1] || product.name} - Calculation`;
        if (isTransaction) {
            loadAssociatedProducts().catch(error =>
                showMessage(error.message, false, 'Unable to Load Data', false));
        }
    }

    async function api(url, options = {}) {
        const token = sessionStorage.getItem('authToken') ||
            localStorage.getItem('authToken') ||
            '';
        const headers = {
            'X-Login-Id': state.loginId,
            ...(token ? { Authorization: `Bearer ${token}` } : {})
        };
        startLoading();
        try {
            const response = await fetch(url, {
                ...options,
                headers: { ...headers, ...(options.headers || {}) }
            });
            const body = await response.json().catch(() => null);

            if (response.status === 401) {
                sessionStorage.clear();
                window.location.replace('/AdminLogin.html');
                throw new Error('Your session has expired. Please sign in again.');
            }
            if (!response.ok) {
                throw new Error(body?.message || body?.title || `Request failed (${response.status}).`);
            }
            return body;
        } finally {
            stopLoading();
        }
    }

    async function loadEntities() {
        const result = await api('/api/master/entity/listed-entities');
        const entities = Array.isArray(result) ? result : (result?.data || []);
        const select = $('entity');
        select.replaceChildren(new Option('-- Select Entity --', ''));
        entities.forEach(item => {
            select.add(new Option(
                item.listedEntity ?? item.ListedEntity ?? '',
                item.id ?? item.ID ?? item.Id
            ));
        });
    }

    async function loadCompanies(entityId) {
        const result = await api(`/api/common/entities/${encodeURIComponent(entityId)}/companies`);
        return Array.isArray(result) ? result : (result?.data || []);
    }

    async function loadInsuranceCompanies() {
        const result = await api('/api/common/insurance-companies');
        const companies = Array.isArray(result) ? result : (result?.data || []);
        const excludedWords = ['life', 'adani', 'health', 'uiic', 'hdfc general', 'testing company'];
        const unique = new Map();
        companies.forEach(company => {
            const name = String(company.companyName ?? company.CompanyName ?? '').trim();
            const id = company.id ?? company.Id;
            if (!name || excludedWords.some(word => name.toLowerCase().includes(word))) return;
            if (!unique.has(name.toLowerCase())) unique.set(name.toLowerCase(), { id, name });
        });
        const select = $('insuranceCompany');
        select.replaceChildren(new Option('Select', ''));
        [...unique.values()]
            .sort((left, right) => left.name.localeCompare(right.name))
            .forEach(company => select.add(new Option(company.name, company.id)));
    }

    function onEntityChanged() {
        state.entityId = Number($('entity').value || 0);
        state.companies = [];
        state.selectedCompanyIds = [];
        state.companiesLoadedForEntity = null;
        state.companiesLoading = false;
        state.locations = [];
        state.usesLegacyPremiumTotals = false;
        state.hasLegacyPremiumAllocation = false;
        state.legacyPremiumTotals = null;
        $('legacyPremiumNotice').hidden = true;
        ++state.companyRequestId;
        $('insuredName').value = '';
        $('companySearch').value = '';
        renderCompanyChips();
        renderCompanyOptions();
        updateLocationCompanies();
        renderLocations();
        resetLocationForm();
        closeCompanyOptions();
    }

    async function loadQuote(quoteId, quotationId) {
        state.isLoadingQuote = true;
        setFormBusy(true);
        try {
            const query = quotationId ? `?quotationId=${encodeURIComponent(quotationId)}` : '';
            const quote = await api(
                `/api/all-risk/view-all-risk-quotation/${encodeURIComponent(quoteId)}${query}`);

            if (Number(quote.productId ?? quote.ProductId) !== Number(productId)) {
                throw new Error('The quotation product does not match this calculation page.');
            }

            state.quoteId = Number(quote.quoteId ?? quote.QuoteId);
            state.quotationId = Number(quote.quotationId ?? quote.QuotationId);
            state.quoteNumber = quote.quoteNumber ?? quote.QuoteNumber ?? '';
            state.entityId = Number(quote.groupId ?? quote.GroupId ?? 0);
            $('entity').value = state.entityId ? String(state.entityId) : '';

            if (!state.entityId)
                throw new Error('The saved quotation does not have a valid entity.');

            state.companies = await loadCompanies(state.entityId);
            state.companiesLoadedForEntity = state.entityId;
            state.selectedCompanyIds = (quote.selectedEntityIds ?? quote.SelectedEntityIds ?? [])
                .map(Number)
                .filter(id => state.companies.some(company =>
                    Number(company.id ?? company.Id) === id));
            const savedCompanyIds = quote.selectedEntityIds ?? quote.SelectedEntityIds ?? [];
            if (state.selectedCompanyIds.length !== savedCompanyIds.length)
                throw new Error('One or more saved company codes could not be loaded for this quotation.');

            renderCompanyChips();
            renderCompanyOptions();
            updateLocationCompanies();

            const insuranceCompanyId = Number(
                quote.insuranceCompanyId ?? quote.InsuranceCompanyId ?? 0);
            if (insuranceCompanyId > 0 &&
                ![...$('insuranceCompany').options].some(option => Number(option.value) === insuranceCompanyId)) {
                const insuranceCompanyName =
                    quote.insuranceCompanyName ?? quote.InsuranceCompanyName ?? `Insurance company ${insuranceCompanyId}`;
                $('insuranceCompany').add(new Option(insuranceCompanyName, String(insuranceCompanyId)));
            }
            $('insuranceCompany').value = String(insuranceCompanyId);
            $('insuredName').value = quote.insuredName ?? quote.InsuredName ?? $('insuredName').value;
            $('email').value = quote.email ?? quote.Email ?? '';
            $('mobile').value = quote.mobile ?? quote.Mobile ?? '';
            $('inceptionDate').value = dateInputValue(quote.inceptionDate ?? quote.InceptionDate);
            $('expiryDate').value = dateInputValue(quote.expiryDate ?? quote.ExpiryDate);
            $('occupancy').value = quote.occupancy ?? quote.Occupancy ?? '';
            $('subjectMatterInsured').value =
                quote.subjectMatterInsured ?? quote.SubjectMatterInsured ?? '';
            $('coverage').value = quote.coverage ?? quote.Coverage ?? '';
            state.legacyPremiumTotals = {
                netPremium: Number(quote.netPremium ?? quote.NetPremium ?? 0),
                stfiPremium: Number(quote.stfiPremium ?? quote.StfiPremium ?? 0),
                eqPremium: Number(quote.eqPremium ?? quote.EqPremium ?? 0)
            };
            $('terrorismPremium').value = quote.terrorismPremium ?? quote.TerrorismPremium ?? 0;
            $('erf').value = quote.erfPremium ?? quote.ErfPremium ?? 0;
            $('addGst').checked = Number(quote.taxPercent ?? quote.TaxPercent ?? 0) > 0;
            $('notes').value = quote.notes ?? quote.Notes ?? '';

            if (product.riskDescription) {
                const riskType = quote.typeOfPolicy ?? quote.TypeOfPolicy ?? 'ALL RISK';
                const riskSelect = $('riskDescription');
                riskSelect.value = [...riskSelect.options].some(option => option.value === riskType)
                    ? riskType
                    : 'ALL RISK';
                updateRiskDescriptionSelection();
                if (Number(quote.departmentId ?? quote.DepartmentId ?? 0) > 0 &&
                    Number(quote.associatedProductId ?? quote.AssociatedProductId ?? 0) > 0) {
                    await loadAssociatedProducts();
                    $('associatedProduct').value =
                        `${quote.departmentId ?? quote.DepartmentId},${quote.associatedProductId ?? quote.AssociatedProductId}`;
                }
            }

            state.locations = (quote.locations ?? quote.Locations ?? []).map(location => ({
                locationNo: Number(location.locationNo ?? location.LocationNo),
                companyId: Number(location.entityMigrationMasterId ?? location.EntityMigrationMasterId),
                companyName: location.entityName ?? location.EntityName ?? '',
                companyCode: location.coCode ?? location.CoCode ?? '',
                typeOfPlant: location.typeOfPlant ?? location.TypeOfPlant ?? '',
                paidUpCapital: location.paidUpCapital ?? location.PaidUpCapital ?? null,
                turnover: location.turnover ?? location.Turnover ?? null,
                limitOfLiability: location.limitOfLiability ?? location.LimitOfLiability ?? null,
                annualTurnover: location.annualTurnover ?? location.AnnualTurnover ?? null,
                netPremium: location.netPremium ?? location.NetPremium ?? null,
                stfiPremium: location.stfiPremium ?? location.StfiPremium ?? null,
                eqPremium: location.eqPremium ?? location.EqPremium ?? null,
                address: location.address ?? location.Address ?? '',
                configuration: location.configuration ?? location.Configuration ?? ''
            }));
            const missingLocationPremium = state.locations.some(location =>
                product.locationPremiumFields.some(field => location[field] == null));
            state.usesLegacyPremiumTotals = state.locations.length > 0 &&
                state.locations.every(location => product.locationPremiumFields.every(field =>
                    location[field] == null));
            state.hasLegacyPremiumAllocation = missingLocationPremium;
            updateLegacyPremiumNotice();
            renderLocationNumbers();
            renderLocations();
            resetLocationForm();
            updatePremium();
            state.hasUnsavedChanges = false;
            $('pageTitle').textContent = product.name;
            updateActionButtons();
        } finally {
            state.isLoadingQuote = false;
            setFormBusy(false);
        }
    }

    async function saveQuotation(showSuccess = true) {
        if (state.isSaving || state.isLoadingQuote) return false;
        clearMessage();
        if (!$('calculationForm').reportValidity()) return false;
        if (!state.entityId || state.selectedCompanyIds.length === 0 ||
            !$('insuredName').value.trim()) {
            showMessage('Select an entity and at least one company code.');
            return false;
        }
        if (!/^[0-9]{10}$/.test($('mobile').value.trim())) {
            showMessage('Enter a valid 10-digit mobile number.');
            return false;
        }
        if (product.riskDescription && $('associatedProduct').required &&
            $('associatedProduct').value === '0,0') {
            showMessage('Select the associated product for this transaction type.');
            return false;
        }
        if (product.riskDescription && !$('riskDescription').value) {
            showMessage('Select a type of risk.');
            return false;
        }
        if (state.locations.some(location => product.locationPremiumFields.some(field =>
            location[field] == null || !Number.isFinite(Number(location[field])) || Number(location[field]) < 0))) {
            showMessage(
                'Enter premium amounts for all required components in every location before saving.',
                false,
                'Location Premiums Required');
            return false;
        }

        const associatedProduct = $('associatedProduct').value.split(',').map(Number);
        const payload = {
            quoteId: state.quoteId,
            quotationId: state.quotationId,
            productId: Number(productId),
            groupId: state.entityId,
            selectedEntityIds: [...state.selectedCompanyIds],
            insuredName: $('insuredName').value.trim(),
            mobile: $('mobile').value.trim(),
            email: $('email').value.trim(),
            typeOfPolicy: product.riskDescription
                ? $('riskDescription').value
                : product.name,
            departmentId: associatedProduct[0] > 0 ? associatedProduct[0] : null,
            associatedProductId: associatedProduct[1] > 0 ? associatedProduct[1] : null,
            insuranceCompanyId: Number($('insuranceCompany').value),
            inceptionDate: $('inceptionDate').value,
            expiryDate: $('expiryDate').value,
            occupancy: $('occupancy').value.trim(),
            subjectMatterInsured: $('subjectMatterInsured').value.trim(),
            coverage: $('coverage').value.trim(),
            sumInsured: calculateSumInsured(),
            netPremium: sumLocationPremium('netPremium'),
            stfiPremium: product.locationPremiumFields.includes('stfiPremium')
                ? sumLocationPremium('stfiPremium')
                : 0,
            eqPremium: product.locationPremiumFields.includes('eqPremium')
                ? sumLocationPremium('eqPremium')
                : 0,
            ...Object.fromEntries(Object.entries(premiumComponents).map(([fieldId, component]) => [
                component.payloadField,
                product.premiumFields.includes(fieldId) ? readAmount(fieldId) : 0
            ])),
            isGstApplicable: $('addGst').checked,
            notes: $('notes').value.trim(),
            locations: state.locations.map(location => ({
                locationNo: location.locationNo,
                entityMigrationMasterId: location.companyId,
                typeOfPlant: location.typeOfPlant,
                paidUpCapital: location.paidUpCapital,
                turnover: location.turnover,
                limitOfLiability: location.limitOfLiability,
                annualTurnover: location.annualTurnover,
                netPremium: location.netPremium,
                stfiPremium: location.stfiPremium,
                eqPremium: location.eqPremium,
                address: location.address,
                configuration: location.configuration
            }))
        };
        const isUpdate = state.quoteId !== null;
        state.isSaving = true;
        updateActionButtons();
        try {
            const result = await api(
                isUpdate ? '/api/all-risk/update-quotation' : '/api/all-risk/save-quotation',
                {
                    method: isUpdate ? 'PUT' : 'POST',
                    headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify(payload)
                });
            state.quoteId = Number(result.quoteId ?? result.QuoteId);
            state.quotationId = Number(result.quotationId ?? result.QuotationId);
            state.quoteNumber = result.quoteNumber ?? result.QuoteNumber ?? '';
            if (!state.quoteId || !state.quotationId)
                throw new Error('The API did not return quotation identifiers.');

            state.hasUnsavedChanges = false;
            updatePageUrl();
            $('pageTitle').textContent = product.name;
            updateActionButtons();
            const quoteNumberMessage = state.quoteNumber
                ? ` Quote Number: ${state.quoteNumber}.`
                : '';
            if (showSuccess) {
                showMessage(
                    `${isUpdate ? 'Quotation updated' : 'Quotation saved'} successfully...!!${quoteNumberMessage}`,
                    true);
            }
            return true;
        } catch (error) {
            showMessage(error.message);
            return false;
        } finally {
            state.isSaving = false;
            updateActionButtons();
        }
    }

    async function generateSlip() {
        if (!(await confirmAction(
            'Generate Slip',
            'Do you want to generate a slip for this quotation?'))) return;

        if (!state.quoteId || !state.quotationId || state.hasUnsavedChanges) {
            const saved = await saveQuotation(false);
            if (!saved) return;
        }

        const url = new URL('/AllRisk/generate-slip.html', window.location.origin);
        url.searchParams.set('Info', productId);
        url.searchParams.set('quoteId', state.quoteId);
        url.searchParams.set('quotationId', state.quotationId);
        window.location.assign(`${url.pathname}${url.search}`);
    }

    async function cancelQuotation() {
        if (state.isSaving || state.isLoadingQuote) return;
        if (!(await confirmAction(
            'Cancel Changes',
            state.quoteId
                ? 'Discard your changes and reload the saved quotation?'
                : 'Clear the quotation details entered on this page?'))) return;

        if (state.quoteId) {
            void loadQuote(state.quoteId, state.quotationId)
                .catch(error => showMessage(error.message));
            return;
        }
        $('calculationForm').reset();
    }

    function markQuoteChanged() {
        if (state.quoteId && !state.isLoadingQuote) {
            state.hasUnsavedChanges = true;
            updateActionButtons();
        }
    }

    function updateActionButtons() {
        $('saveQuotation').disabled = state.isSaving || state.isLoadingQuote;
        $('saveQuotation').textContent = state.isSaving
            ? 'Saving...'
            : state.quoteId ? 'Update Quotation' : 'Save Quotation';
        $('generateSlip').disabled = state.isSaving || state.isLoadingQuote;
        $('cancelQuotation').disabled = state.isSaving || state.isLoadingQuote;
    }

    function setFormBusy(isBusy) {
        $('calculationForm').querySelectorAll('input, select, textarea, button').forEach(control => {
            if (control.id === 'saveQuotation' || control.id === 'generateSlip' ||
                control.id === 'cancelQuotation') return;
            control.disabled = isBusy;
        });
        updateActionButtons();
    }

    function updatePageUrl() {
        const url = new URL(window.location.href);
        url.searchParams.set('Info', productId);
        url.searchParams.set('quoteId', state.quoteId);
        url.searchParams.set('quotationId', state.quotationId);
        window.history.replaceState(null, '', url);
    }

    function dateInputValue(value) {
        return value ? String(value).slice(0, 10) : '';
    }

    function showMessage(
        message,
        success = false,
        title = success ? 'Success' : 'Cannot Save',
        showPopup = true) {
        $('pageMessage').textContent = message;
        $('pageMessage').classList.toggle('success', success);
        $('pageMessage').hidden = false;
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

    function clearMessage() {
        $('pageMessage').textContent = '';
        $('pageMessage').classList.remove('success');
        $('pageMessage').hidden = true;
    }

    function startLoading() {
        state.activeRequests += 1;
        $('allRiskLoader').hidden = false;
        document.body.setAttribute('aria-busy', 'true');
    }

    function stopLoading() {
        state.activeRequests = Math.max(0, state.activeRequests - 1);
        if (state.activeRequests === 0) {
            $('allRiskLoader').hidden = true;
            document.body.removeAttribute('aria-busy');
        }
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
            showMessage(error.message);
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
        const options = state.companies.filter(company => {
            const name = company.entityName ?? company.EntityName ?? '';
            const code = company.coCode ?? company.CoCode ?? '';
            return `${name} ${code}`.toLowerCase().includes(filter);
        });
        container.replaceChildren();

        if (state.companiesLoading) {
            addOptionMessage(container, 'Loading companies...');
        } else if (!state.entityId) {
            addOptionMessage(container, 'Select an entity first.');
        } else if (options.length === 0) {
            addOptionMessage(container, state.companiesLoadedForEntity === state.entityId
                ? 'No matching companies.'
                : 'No companies available.');
        } else {
            options.forEach(company => {
                const id = Number(company.id ?? company.Id);
                const name = company.entityName ?? company.EntityName ?? '';
                const code = company.coCode ?? company.CoCode ?? '';
                const option = document.createElement('button');
                option.type = 'button';
                option.className = 'all-risk-company-option';
                option.setAttribute('role', 'option');
                option.setAttribute('aria-selected', String(state.selectedCompanyIds.includes(id)));
                option.textContent = `${name} (${code})`;
                option.addEventListener('click', event => {
                    event.stopPropagation();
                    toggleCompany(id);
                });
                container.appendChild(option);
            });
        }
    }

    function addOptionMessage(container, text) {
        const message = document.createElement('div');
        message.className = 'all-risk-company-option all-risk-company-message';
        message.textContent = text;
        container.appendChild(message);
    }

    function toggleCompany(id) {
        if (state.selectedCompanyIds.includes(id) &&
            state.locations.some(location => location.companyId === id)) {
            showMessage('Remove or reassign locations for this company before removing it from the company list.');
            return;
        }
        if (!state.selectedCompanyIds.includes(id) && state.selectedCompanyIds.length >= 25) {
            showMessage('Select no more than 25 companies.');
            return;
        }
        state.selectedCompanyIds = state.selectedCompanyIds.includes(id)
            ? state.selectedCompanyIds.filter(selectedId => selectedId !== id)
            : [...state.selectedCompanyIds, id];
        renderCompanyChips();
        updateLocationCompanies();
        renderCompanyOptions();
        $('companySearch').focus();
    }

    function updateInsuredName() {
        $('insuredName').value = state.selectedCompanyIds
            .map(id => {
                const company = state.companies.find(item => Number(item.id ?? item.Id) === id);
                return company?.entityName ?? company?.EntityName ?? '';
            })
            .filter(Boolean)
            .join(', ');
    }

    function renderCompanyChips() {
        const container = $('companyChips');
        const control = $('companyControl');
        container.replaceChildren();
        control.classList.toggle('has-companies', state.selectedCompanyIds.length > 0);
        $('companySearch').placeholder = state.selectedCompanyIds.length > 0
            ? 'Search companies...'
            : 'Select or search Company Code / Name';

        state.selectedCompanyIds.forEach(id => {
            const company = state.companies.find(item => Number(item.id ?? item.Id) === id);
            const name = company?.entityName ?? company?.EntityName ?? `Company ${id}`;
            const code = company?.coCode ?? company?.CoCode ?? '';
            const chip = document.createElement('span');
            chip.className = 'all-risk-chip';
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
        updateInsuredName();
    }

    function closeCompanyOptions() {
        $('companyOptions').hidden = true;
        $('companySearch').setAttribute('aria-expanded', 'false');
    }

    function updateLocationCompanies(selectedId) {
        const select = $('locationCompany');
        const current = selectedId == null ? select.value : String(selectedId);
        select.replaceChildren(new Option('Select Company', ''));
        state.selectedCompanyIds.forEach(id => {
            const company = state.companies.find(item => Number(item.id ?? item.Id) === id);
            if (!company) return;
            const name = company.entityName ?? company.EntityName ?? '';
            const code = company.coCode ?? company.CoCode ?? '';
            select.add(new Option(code ? `${name} (${code})` : name, String(id)));
        });
        if ([...select.options].some(option => option.value === current)) {
            select.value = current;
        }
    }

    function nextLocationNumber() {
        return Array.from({ length: 25 }, (_, index) => index + 1)
            .find(number => !state.locations.some(location => location.locationNo === number)) || null;
    }

    function renderLocationNumbers(selectedNumber = nextLocationNumber()) {
        const select = $('locationNo');
        select.replaceChildren();
        select.add(new Option('Select Location', ''));

        const numbers = new Set();
        const nextNumber = nextLocationNumber();
        if (nextNumber) numbers.add(nextNumber);
        if (state.locations.some(location => location.locationNo === selectedNumber)) {
            numbers.add(selectedNumber);
        }

        for (const number of numbers) {
            const option = new Option(`Location ${number}`, String(number));
            select.add(option);
        }
        select.value = selectedNumber ? String(selectedNumber) : '';
    }

    function resetLocationForm(resetNumber = true) {
        state.editingLocationNo = null;
        if (resetNumber || $('locationNo').value === '') renderLocationNumbers();
        clearLocationErrors();
        updateLocationCompanies('');
        $('typeOfPlant').value = '';
        $('locationPaidUpCapital').value = '';
        $('locationTurnover').value = '';
        $('locationLimit').value = '';
        $('locationAnnualTurnover').value = '';
        $(getLocationPremiumInputId('netPremium')).value = '';
        $('locationNetPremium').value = '';
        $('locationNetPremiumSimple').value = '';
        $('locationStfiPremium').value = '';
        $('locationEqPremium').value = '';
        $('locationAddress').value = '';
        $('configuration').value = '';
        $('saveLocation').textContent = 'Add Location';
    }

    function loadLocationForm() {
        const locationNo = Number($('locationNo').value);
        const row = state.locations.find(location => location.locationNo === locationNo);
        if (!row) {
            resetLocationForm(false);
            return;
        }
        state.editingLocationNo = row.locationNo;
        updateLocationCompanies(row.companyId);
        $('typeOfPlant').value = row.typeOfPlant;
        $('locationPaidUpCapital').value = row.paidUpCapital ?? '';
        $('locationTurnover').value = row.turnover ?? '';
        $('locationLimit').value = row.limitOfLiability ?? '';
        $('locationAnnualTurnover').value = row.annualTurnover ?? '';
        $('locationNetPremium').value = row.netPremium ?? '';
        $('locationNetPremiumSimple').value = row.netPremium ?? '';
        $('locationStfiPremium').value = row.stfiPremium ?? '';
        $('locationEqPremium').value = row.eqPremium ?? '';
        $('locationAddress').value = row.address;
        $('configuration').value = row.configuration;
        $('saveLocation').textContent = 'Update Location';
    }

    function saveLocation() {
        clearMessage();
        const companyId = Number($('locationCompany').value || 0);
        const errors = {};
        if (!companyId) {
            errors.locationCompany = 'Company Name is required.';
        } else {
            [
                ['typeOfPlant', 'Type of Plant'],
                ['locationAddress', 'Address'],
                ['configuration', 'Configuration']
            ].forEach(([id, label]) => {
                if (!$(id).value.trim()) {
                    errors[id] = `${label} is required.`;
                }
            });

            for (const fieldId of product.locationFields) {
                const field = locationFields[fieldId];
                const value = $(field.inputId).value.trim();
                if (value === '') {
                    errors[field.inputId] = `${field.label} is required.`;
                } else if (!Number.isFinite(Number(value)) || Number(value) <= 0) {
                    errors[field.inputId] = `${field.label} must be greater than 0.`;
                }
            }

            for (const fieldId of product.locationPremiumFields) {
                const field = locationPremiumFields[fieldId];
                const inputId = getLocationPremiumInputId(fieldId);
                const value = $(inputId).value.trim();
                if (value === '') {
                    errors[inputId] = `${field.label} is required.`;
                } else if (!Number.isFinite(Number(value)) || Number(value) < 0) {
                    errors[inputId] = `${field.label} must be zero or more.`;
                }
            }
        }
        displayLocationErrors(errors);
        if (Object.keys(errors).length) return;

        const locationNo = Number($('locationNo').value);
        if (!locationNo) {
            showMessage('Select an available location number, or edit an existing location.', false, 'Cannot Save', false);
            return;
        }
        const existing = state.locations.find(location => location.locationNo === locationNo);
        if (existing && state.editingLocationNo !== locationNo) {
            showMessage('This location number is already in use. Select an available number.', false, 'Cannot Save', false);
            return;
        }
        if (!existing && state.locations.length >= 25) {
            showMessage('Maximum 25 locations can be added.', false, 'Cannot Save', false);
            return;
        }

        const company = state.companies.find(item => Number(item.id ?? item.Id) === companyId);
        const amounts = Object.fromEntries(Object.entries(locationFields).map(([fieldId, field]) => [
            fieldId,
            product.locationFields.includes(fieldId) ? optionalNumber(field.inputId) : null
        ]));
        const row = {
            locationNo,
            companyId,
            companyName: company?.entityName ?? company?.EntityName ?? '',
            companyCode: company?.coCode ?? company?.CoCode ?? '',
            typeOfPlant: $('typeOfPlant').value.trim(),
            ...amounts,
            ...Object.fromEntries(Object.entries(locationPremiumFields).map(([fieldId, field]) => [
                fieldId,
                product.locationPremiumFields.includes(fieldId)
                    ? optionalNumber(getLocationPremiumInputId(fieldId))
                    : null
            ])),
            address: $('locationAddress').value.trim(),
            configuration: $('configuration').value.trim()
        };

        if (existing) {
            state.locations = state.locations.map(location => location.locationNo === locationNo ? row : location);
        } else {
            state.locations.push(row);
        }
        state.usesLegacyPremiumTotals = false;
        updateLegacyPremiumNotice();
        markQuoteChanged();
        renderLocations();
        resetLocationForm();
        clearMessage();
    }

    function displayLocationErrors(errors) {
        clearLocationErrors();
        Object.entries(errors).forEach(([fieldId, message]) => {
            const input = $(fieldId);
            const error = $(`${fieldId}Error`);
            input.setAttribute('aria-invalid', 'true');
            if (error) error.textContent = message;
        });

        const firstInvalidField = Object.keys(errors)[0];
        if (firstInvalidField) $(firstInvalidField).focus();
    }

    function clearLocationFieldError(fieldId) {
        const input = $(fieldId);
        const error = $(`${fieldId}Error`);
        input.removeAttribute('aria-invalid');
        if (error) error.textContent = '';
    }

    function clearLocationErrors() {
        [
            'locationCompany',
            'typeOfPlant',
            'locationPaidUpCapital',
            'locationTurnover',
            'locationLimit',
            'locationAnnualTurnover',
            'locationNetPremium',
            'locationNetPremiumSimple',
            'locationStfiPremium',
            'locationEqPremium',
            'locationAddress',
            'configuration'
        ].forEach(clearLocationFieldError);
    }

    function optionalNumber(id) {
        const value = $(id).value.trim();
        return value === '' ? null : Number(value);
    }

    async function onLocationAction(event) {
        const button = event.target.closest('button[data-action]');
        if (!button) return;
        const locationNo = Number(button.dataset.locationNo);
        if (button.dataset.action === 'edit') {
            renderLocationNumbers(locationNo);
            loadLocationForm();
        } else if (button.dataset.action === 'remove') {
            if (!(await confirmAction('Remove Location', 'Remove this location?'))) return;
            state.locations = state.locations.filter(location => location.locationNo !== locationNo);
            state.usesLegacyPremiumTotals = false;
            updateLegacyPremiumNotice();
            markQuoteChanged();
            renderLocations();
            resetLocationForm();
        }
    }

    function renderLocations() {
        const tbody = $('locationRows');
        tbody.replaceChildren();
        const rows = [...state.locations].sort((left, right) => left.locationNo - right.locationNo);
        $('locationCount').textContent = `${rows.length} ${rows.length === 1 ? 'Location' : 'Locations'}`;
        $('locationEmpty').hidden = rows.length > 0;
        tbody.closest('.all-risk-table-wrap').hidden = rows.length === 0;

        rows.forEach(row => {
            const tr = document.createElement('tr');
            const values = [
                `Location ${row.locationNo}`,
                row.companyCode ? `${row.companyName} (${row.companyCode})` : row.companyName,
                row.typeOfPlant,
                ...product.locationFields.map(fieldId => row[fieldId] ?? ''),
                ...product.locationPremiumFields.map(fieldId =>
                    row[fieldId] == null ? '' : formatAmount(Number(row[fieldId]))),
                row.address,
                row.configuration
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
        $('sumInsured').textContent = formatAmount(calculateSumInsured());
        updatePremium();
    }

    function calculateSumInsured() {
        return state.locations.reduce((total, location) =>
            total + product.locationFields.reduce((fieldTotal, fieldId) => {
                const amount = Number(location[fieldId]);
                return fieldTotal + (Number.isFinite(amount) && amount > 0 ? amount : 0);
            }, 0), 0);
    }

    function renderLocationHeaders() {
        const headers = $('locationHeaders');
        headers.replaceChildren();
        const labels = [
            'Location No.',
            'Company Name',
            'Type of Plant',
            ...product.locationFields.map(fieldId => locationFields[fieldId].label),
            ...product.locationPremiumFields.map(fieldId => locationPremiumFields[fieldId].label),
            'Address',
            'Configuration',
            'Actions'
        ];
        labels.forEach(label => {
            const th = document.createElement('th');
            th.textContent = label;
            headers.appendChild(th);
        });
    }

    function createLocationAction(action, locationNo, text, cssClass) {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = `all-risk-grid-action ${cssClass}`;
        button.dataset.action = action;
        button.dataset.locationNo = String(locationNo);
        button.textContent = text;
        return button;
    }

    function updatePremium() {
        const totals = state.usesLegacyPremiumTotals
            ? state.legacyPremiumTotals
            : {
                netPremium: sumLocationPremium('netPremium'),
                stfiPremium: sumLocationPremium('stfiPremium'),
                eqPremium: sumLocationPremium('eqPremium')
            };
        const netPremium = totals?.netPremium || 0;
        const stfiPremium = totals?.stfiPremium || 0;
        const eqPremium = totals?.eqPremium || 0;
        $('netPremium').textContent = formatAmount(netPremium);
        $('stfiPremium').textContent = formatAmount(stfiPremium);
        $('eqPremium').textContent = formatAmount(eqPremium);
        const total = netPremium + stfiPremium + eqPremium +
            product.premiumFields.reduce((sum, id) => sum + readAmount(id), 0);
        const rate = Number($('gstRate').textContent) || 0;
        const gst = $('addGst').checked ? total * rate / 100 : 0;

        $('totalPremium').textContent = formatAmount(total);
        $('gstAmount').textContent = formatAmount(gst);
        $('grossPremium').textContent = formatAmount(total + gst);
    }

    function sumLocationPremium(fieldId) {
        return state.locations.reduce((total, location) => {
            const amount = Number(location[fieldId]);
            return total + (location[fieldId] != null && Number.isFinite(amount) ? amount : 0);
        }, 0);
    }

    function getLocationPremiumInputId(fieldId) {
        const field = locationPremiumFields[fieldId];
        return productId !== '50' && field.simpleInputId
            ? field.simpleInputId
            : field.inputId;
    }

    function updateLegacyPremiumNotice() {
        const hasUnallocatedLocation = state.locations.some(location =>
            product.locationPremiumFields.some(field => location[field] == null));
        $('legacyPremiumNotice').hidden =
            !state.hasLegacyPremiumAllocation || !hasUnallocatedLocation;
    }

    function readAmount(id) {
        const value = Number($(id).value);
        return Number.isFinite(value) && value > 0 ? value : 0;
    }

    function formatAmount(value) {
        return value.toLocaleString('en-IN', {
            minimumFractionDigits: 2,
            maximumFractionDigits: 2
        });
    }
})();
