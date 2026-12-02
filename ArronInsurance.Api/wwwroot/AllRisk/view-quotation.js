(function () {
    'use strict';

    const products = {
        40: 'Public Liability Insurance - Industrial Policy',
        41: 'Public Liability Insurance - Non-industrial Policy',
        42: 'Public Liability Insurance - Act Policy',
        50: 'All Risk Insurance Policy'
    };
    const pageSize = 20;
    const months = Array.from({ length: 12 }, (_, index) =>
        new Intl.DateTimeFormat('en', { month: 'long', timeZone: 'UTC' })
            .format(new Date(Date.UTC(2020, index, 1))));
    const params = new URLSearchParams(window.location.search);
    const infoKey = [...params.keys()].find(key => key.toLowerCase() === 'info');
    const productId = infoKey ? Number(params.get(infoKey)) : 0;
    const productName = products[productId];
    const loginId = sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || '';
    let allQuotes = [];
    let filteredQuotes = [];
    let currentPage = 1;
    let productsLookupTask = null;

    const $ = id => document.getElementById(id);

    document.addEventListener('DOMContentLoaded', initialize);
    window.addEventListener('pageshow', event => {
        if (event.persisted && productName && loginId && getJwtToken())
            void loadQuotes();
    });

    async function initialize() {
        if (!productName) {
            setMessage('A valid Info value is required. Supported product IDs are 40, 41, 42, and 50.', false);
            $('quotesLoading').hidden = true;
            $('newQuoteLink').hidden = true;
            return;
        }
        $('quotesLoading').textContent = `Loading ${productName} quotations...`;
        if (!loginId || !getJwtToken()) {
            window.location.replace('/AdminLogin.html');
            return;
        }

        document.title = `View ${productName} Quotations`;
        $('pageTitle').textContent = `View ${productName} Quotations`;
        $('pageSubtitle').textContent = `Search, review and manage saved ${productName} quotations`;
        $('quotationListTitle').textContent = `${productName} Quotations`;
        $('emptyQuotes').textContent = `No ${productName} quotations found.`;
        $('newQuoteLink').href = `/AllRisk/all-risk-calc.html?Info=${productId}`;
        $('locationFilterRow').hidden = !canSelectLocation();
        $('welcomeUser').textContent =
            sessionStorage.getItem('loginName') ||
            sessionStorage.getItem('welcomeUser') ||
            sessionStorage.getItem('UserID') ||
            'Welcome';
        $('logoutBtn').addEventListener('click', logout);

        populateDateFilters();
        bindEvents();
        await loadLocations();
        await loadQuotes();
    }

    function bindEvents() {
        $('searchQuotes').addEventListener('click', searchQuotes);
        $('resetFilters').addEventListener('click', resetFilters);
        $('combineFilters').addEventListener('change', updateSelectedFilter);
        $('locationFilter').addEventListener('change', () => void loadQuotes());
        document.querySelectorAll('input[name="searchMode"]').forEach(input => {
            input.addEventListener('change', updateSelectedFilter);
        });
        $('quotesBody').addEventListener('click', event => void handleQuoteAction(event));
        $('previousPage').addEventListener('click', () => renderPage(currentPage - 1));
        $('nextPage').addEventListener('click', () => renderPage(currentPage + 1));
    }

    function populateDateFilters() {
        months.forEach((month, index) => {
            $('filterMonthValue').add(new Option(month, String(index + 1)));
        });
        const currentYear = new Date().getFullYear();
        for (let year = currentYear; year >= 2020; year -= 1) {
            $('filterYearValue').add(new Option(String(year), String(year)));
        }
        $('filterYearValue').value = String(currentYear);
    }

    async function loadQuotes() {
        setMessage('', false);
        setProgress(true, `Loading ${productName} quotations...`);
        $('quotesLoading').hidden = false;
        $('quotesTableWrap').hidden = true;
        $('emptyQuotes').hidden = true;
        $('pagination').hidden = true;
        allQuotes = [];
        filteredQuotes = [];

        try {
            const locationId = $('locationFilterRow').hidden
                ? getSessionLocationId()
                : $('locationFilter').value;
            const response = await fetch('/api/all-risk/view-all-risk-quotation', {
                headers: getAuthHeaders({
                    'X-Login-Id': loginId,
                    ...(canSelectLocation() ? { 'X-Location-Id': locationId } : {})
                })
            });
            if (response.status === 401) {
                logout();
                return;
            }
            if (!response.ok) throw await createResponseError(response);

            const result = await response.json();
            if (!Array.isArray(result))
                throw new Error('The quotations response has an unexpected format.');

            allQuotes = result.filter(quote => Number(value(quote, 'productId', 'ProductId')) === productId);
            applyFilters();
        } catch (error) {
            setMessage(error.message, false);
            $('quotationCount').textContent = '0 Quotations';
        } finally {
            $('quotesLoading').hidden = true;
            setProgress(false);
        }
    }

    async function loadLocations() {
        if ($('locationFilterRow').hidden) return;
        const sessionLocationId = getSessionLocationId();
        try {
            const response = await fetch('/api/master/user/locations', {
                headers: getAuthHeaders()
            });
            if (response.status === 401) {
                logout();
                return;
            }
            if (!response.ok) throw await createResponseError(response);

            const locations = await response.json();
            if (!Array.isArray(locations))
                throw new Error('The locations response has an unexpected format.');

            const select = $('locationFilter');
            select.replaceChildren(new Option('All Locations', '0'));
            locations.forEach(location => select.add(new Option(
                location.locationName ?? location.LocationName ?? '',
                String(location.locationId ?? location.LocationId))));
            if ([...select.options].some(option => option.value === sessionLocationId))
                select.value = sessionLocationId;
        } catch (error) {
            $('locationFilterRow').hidden = true;
            setMessage(error.message, false);
        }
    }

    function searchQuotes() {
        setMessage('', false);
        const combine = $('combineFilters').checked;
        const selectedMode = document.querySelector('input[name="searchMode"]:checked')?.value;
        if (!combine && !selectedMode) {
            setMessage('Please select a filter option to search.', false);
            return;
        }

        const modes = combine ? ['month', 'name', 'date'] : [selectedMode];
        const month = Number($('filterMonthValue').value);
        const year = Number($('filterYearValue').value);
        const name = normalizeForSearch($('insuredNameFilter').value.trim());
        const date = parseDate($('generateDateFilter').value);
        if (modes.includes('month') && month === 0) {
            setMessage('Please select a month.', false);
            return;
        }
        if (modes.includes('name') && !name) {
            setMessage('Please enter a name to search.', false);
            return;
        }
        if (modes.includes('date') && !date) {
            setMessage('Please enter a valid date (dd/mm/yyyy).', false);
            return;
        }
        applyFilters({ modes, month, year, name, date });
    }

    function applyFilters(search = null) {
        filteredQuotes = allQuotes.filter(quote => {
            if (!search) return true;
            const createdOn = parseTimestamp(value(quote, 'createdOn', 'CreatedOn'));
            if (!createdOn) return false;
            if (search.modes.includes('month') &&
                (createdOn.getMonth() + 1 !== search.month || createdOn.getFullYear() !== search.year))
                return false;
            if (search.modes.includes('name') &&
                !normalizeForSearch(value(quote, 'insuredName', 'InsuredName')).includes(search.name))
                return false;
            if (search.modes.includes('date') &&
                formatDateKey(createdOn) !== formatDateKey(search.date))
                return false;
            return true;
        });
        currentPage = 1;
        renderPage(currentPage);
    }

    function resetFilters() {
        setMessage('', false);
        $('combineFilters').checked = false;
        document.querySelectorAll('input[name="searchMode"]').forEach(input => {
            input.checked = false;
        });
        $('filterMonthValue').value = '0';
        $('filterYearValue').value = String(new Date().getFullYear());
        $('insuredNameFilter').value = '';
        $('generateDateFilter').value = '';
        updateSelectedFilter();
        applyFilters();
    }

    function updateSelectedFilter() {
        document.querySelectorAll('.cgl-filter-option').forEach(option => {
            option.classList.toggle(
                'selected',
                Boolean(option.querySelector('input[type="radio"]:checked')));
        });
    }

    function renderPage(page) {
        const pageCount = Math.max(1, Math.ceil(filteredQuotes.length / pageSize));
        currentPage = Math.min(Math.max(1, page), pageCount);
        const start = (currentPage - 1) * pageSize;
        const pageQuotes = filteredQuotes.slice(start, start + pageSize);
        const body = $('quotesBody');
        body.replaceChildren();
        $('quotationCount').textContent =
            `${filteredQuotes.length} ${filteredQuotes.length === 1 ? 'Quotation' : 'Quotations'}`;
        $('quotesTableWrap').hidden = pageQuotes.length === 0;
        $('emptyQuotes').hidden = pageQuotes.length !== 0;

        pageQuotes.forEach((quote, index) =>
            body.appendChild(createQuoteRow(quote, start + index + 1)));
        const hasPages = filteredQuotes.length > pageSize;
        $('pagination').hidden = !hasPages;
        $('pageSummary').textContent = filteredQuotes.length
            ? `Showing ${start + 1}-${start + pageQuotes.length} of ${filteredQuotes.length}`
            : 'No quotations found.';
        $('previousPage').disabled = currentPage <= 1;
        $('nextPage').disabled = currentPage >= pageCount;
    }

    function createQuoteRow(quote, rowNumber) {
        const row = document.createElement('tr');
        if (rowNumber % 2 === 0) row.className = 'cgl-grid-alt-row';
        const slipDate = parseTimestamp(value(quote, 'slipGeneratedOn', 'SlipGeneratedOn'));
        const generated = Boolean(value(quote, 'slipGenerated', 'SlipGenerated')) || Boolean(slipDate);
        const transferred = Boolean(value(quote, 'isTransferred', 'IsTransferred'));
        const cells = [
            { text: rowNumber, center: true },
            { text: value(quote, 'quoteNumber', 'QuoteNumber') || '-', center: true },
            { text: formatDate(parseTimestamp(value(quote, 'createdOn', 'CreatedOn'))), center: true },
            { text: formatDate(slipDate), center: true },
            { text: formatTime(slipDate), center: true },
            { insured: value(quote, 'insuredName', 'InsuredName') || '-' },
            { text: formatPremium(value(quote, 'premiumPayable', 'PremiumPayable')) },
            { creator: value(quote, 'createdByName', 'CreatedByName') || '-' },
            { status: generated ? 'Generated' : 'Pending', done: generated },
            { status: transferred ? 'Transferred' : 'Pending', done: transferred }
        ];

        cells.forEach(cellData => {
            const cell = document.createElement('td');
            if (cellData.center) cell.classList.add('cgl-cell-center');
            if ('insured' in cellData) appendInsuredNames(cell, cellData.insured);
            else if ('creator' in cellData) appendCreator(cell, cellData.creator);
            else if ('status' in cellData) appendStatus(cell, cellData.status, cellData.done);
            else cell.textContent = String(cellData.text ?? '-');
            row.appendChild(cell);
        });

        const actionCell = document.createElement('td');
        actionCell.className = 'cgl-cell-center';
        appendActions(actionCell, quote);
        row.appendChild(actionCell);
        return row;
    }

    function appendActions(cell, quote) {
        const actions = document.createElement('div');
        actions.className = 'cgl-actions';
        const quoteId = Number(value(quote, 'quoteId', 'QuoteId'));
        const quotationId = Number(value(quote, 'quotationId', 'QuotationId'));
        actions.append(
            createAction('edit', 'Edit quotation', quoteId, quotationId),
            createAction('slip', 'Generate Slip', quoteId, quotationId),
            createAction('delete', 'Delete quotation', quoteId, quotationId)
        );
        cell.appendChild(actions);
    }

    function createAction(action, title, quoteId, quotationId) {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = `cgl-icon-btn ${action === 'view' ? 'edit' : action}`;
        button.title = title;
        button.setAttribute('aria-label', title);
        button.dataset.action = action;
        button.dataset.quoteId = String(quoteId);
        button.dataset.quotationId = String(quotationId || '');
        if (action === 'view') button.setAttribute('aria-expanded', 'false');
        button.innerHTML = actionIcon(action);
        return button;
    }

    async function handleQuoteAction(event) {
        const button = event.target.closest('button[data-action]');
        if (!button) return;
        const quoteId = Number(button.dataset.quoteId);
        const quotationId = Number(button.dataset.quotationId);
        if (!Number.isSafeInteger(quoteId) || quoteId <= 0) {
            setMessage('This quotation is missing its identifier.', false);
            return;
        }

        switch (button.dataset.action) {
            case 'view':
                await toggleQuoteDetails(button, quoteId, quotationId);
                break;
            case 'edit':
                window.location.assign(calculationUrl(quoteId, quotationId));
                break;
            case 'slip':
                if (quotationId <= 0) {
                    setMessage('This quotation has no saved detail record for slip generation.', false);
                    return;
                }
                window.location.assign(
                    `/AllRisk/generate-slip.html?Info=${productId}&quoteId=${quoteId}&quotationId=${quotationId}`);
                break;
            case 'delete':
                await deleteQuote(button, quoteId);
                break;
            default:
                break;
        }
    }

    async function toggleQuoteDetails(button, quoteId, quotationId) {
        const existing = button.closest('tr').nextElementSibling;
        if (existing?.classList.contains('all-risk-view-details-row')) {
            existing.remove();
            button.setAttribute('aria-expanded', 'false');
            return;
        }

        const detailRow = document.createElement('tr');
        detailRow.className = 'all-risk-view-details-row';
        const cell = document.createElement('td');
        cell.colSpan = 11;
        cell.innerHTML = '<div class="all-risk-view-detail">Loading quotation details...</div>';
        detailRow.appendChild(cell);
        button.closest('tr').after(detailRow);
        button.setAttribute('aria-expanded', 'true');

        try {
            const query = quotationId > 0 ? `?quotationId=${encodeURIComponent(quotationId)}` : '';
            const quote = await request(
                `/api/all-risk/view-all-risk-quotation/${encodeURIComponent(quoteId)}${query}`);
            if (Number(value(quote, 'productId', 'ProductId')) !== productId)
                throw new Error('The quotation product does not match the selected view page.');
            cell.replaceChildren(await renderQuoteDetails(quote));
        } catch (error) {
            const detail = document.createElement('div');
            detail.className = 'all-risk-view-detail';
            detail.textContent = error.message;
            cell.replaceChildren(detail);
        }
    }

    async function renderQuoteDetails(quote) {
        const detail = document.createElement('div');
        detail.className = 'all-risk-view-detail';
        const detailTitle = document.createElement('h3');
        detailTitle.className = 'all-risk-view-detail-title';
        detailTitle.textContent = 'Quotation Details';
        detail.appendChild(detailTitle);
        const fields = [
            ['Quote Number', value(quote, 'quoteNumber', 'QuoteNumber')],
            ['Product', productName],
            ['Insured Name', value(quote, 'insuredName', 'InsuredName')],
            ['Insurance Company', value(quote, 'insuranceCompanyName', 'InsuranceCompanyName')],
            ['Inception Date', value(quote, 'inceptionDate', 'InceptionDate')],
            ['Expiry Date', value(quote, 'expiryDate', 'ExpiryDate')],
            ['Occupancy', value(quote, 'occupancy', 'Occupancy')],
            ['Subject Matter Insured', value(quote, 'subjectMatterInsured', 'SubjectMatterInsured')],
            ['Coverage', value(quote, 'coverage', 'Coverage')],
            ['Sum Insured', formatPremium(value(quote, 'sumInsured', 'SumInsured'))],
            ['Net Premium', formatPremium(value(quote, 'netPremium', 'NetPremium'))]
        ];
        const premiumFields = productId === 50
            ? [
                ['STFI Premium', 'stfiPremium', 'StfiPremium'],
                ['EQ Premium', 'eqPremium', 'EqPremium'],
                ['Terrorism Premium', 'terrorismPremium', 'TerrorismPremium']
            ]
            : [
                ['Terrorism Premium', 'terrorismPremium', 'TerrorismPremium'],
                ...(productId === 42 ? [['ERF Premium', 'erfPremium', 'ErfPremium']] : [])
            ];
        premiumFields.forEach(([label, camel, pascal]) =>
            fields.push([label, formatPremium(value(quote, camel, pascal))]));
        fields.push(
            ['Total Premium', formatPremium(value(quote, 'totalPremium', 'TotalPremium'))],
            ['Tax', formatPremium(value(quote, 'taxAmount', 'TaxAmount'))],
            ['Premium Payable', formatPremium(value(quote, 'premiumPayable', 'PremiumPayable'))]);
        if (productId === 50) {
            const associatedProductName = await getAssociatedProductName(quote);
            fields.splice(2, 0, ['Type of Risk', value(quote, 'typeOfPolicy', 'TypeOfPolicy')]);
            fields.splice(4, 0, ['Select Endorsement For', associatedProductName]);
        }
        const grid = document.createElement('div');
        grid.className = 'all-risk-view-detail-grid';
        fields.forEach(([label, fieldValue]) => {
            const item = document.createElement('div');
            item.className = 'all-risk-view-detail-item';
            const heading = document.createElement('strong');
            heading.textContent = label;
            const text = document.createElement('span');
            text.textContent = fieldValue == null || fieldValue === '' ? '-' : String(fieldValue);
            item.append(heading, text);
            grid.appendChild(item);
        });
        detail.appendChild(grid);

        const locations = value(quote, 'locations', 'Locations') || [];
        const locationsTitle = document.createElement('h3');
        locationsTitle.className = 'all-risk-view-detail-title';
        locationsTitle.textContent = 'Location Details';
        detail.appendChild(locationsTitle);
        const table = document.createElement('table');
        table.className = 'all-risk-view-detail-table';
        const headers = [
            'Location No.', 'Company Name', 'Type of Plant',
            ...(productId === 50
                ? ['Annual Turnover (Rs.)']
                : ['Paid Up Capital', 'Turn Over', 'Limit of Liability (AOA)']),
            'Net Premium',
            ...(productId === 50
                ? ['STFI Premium', 'EQ Premium']
                : []),
            'Address', 'Configuration'
        ];
        const thead = table.createTHead();
        const headerRow = thead.insertRow();
        headers.forEach(label => {
            const th = document.createElement('th');
            th.textContent = label;
            headerRow.appendChild(th);
        });
        const tbody = table.createTBody();
        locations.forEach(location => {
            const row = tbody.insertRow();
            const values = [
                value(location, 'locationNo', 'LocationNo'),
                `${value(location, 'entityName', 'EntityName') || ''} (${value(location, 'coCode', 'CoCode') || ''})`,
                value(location, 'typeOfPlant', 'TypeOfPlant'),
                ...(productId === 50
                    ? [value(location, 'annualTurnover', 'AnnualTurnover')]
                    : [
                        value(location, 'paidUpCapital', 'PaidUpCapital'),
                        value(location, 'turnover', 'Turnover'),
                        value(location, 'limitOfLiability', 'LimitOfLiability')
                    ]),
                formatPremium(value(location, 'netPremium', 'NetPremium')),
                ...(productId === 50
                    ? [
                        formatPremium(value(location, 'stfiPremium', 'StfiPremium')),
                        formatPremium(value(location, 'eqPremium', 'EqPremium'))
                    ]
                    : []),
                value(location, 'address', 'Address'),
                value(location, 'configuration', 'Configuration')
            ];
            values.forEach(locationValue => {
                const td = row.insertCell();
                td.textContent = locationValue == null || locationValue === ''
                    ? '-'
                    : String(locationValue);
            });
        });
        if (!locations.length) {
            const row = tbody.insertRow();
            const cell = row.insertCell();
            cell.colSpan = headers.length;
            cell.textContent = 'No location details are saved for this quotation.';
        }
        const tableWrap = document.createElement('div');
        tableWrap.className = 'all-risk-view-detail-table-wrap';
        tableWrap.appendChild(table);
        detail.appendChild(tableWrap);

        const notes = value(quote, 'notes', 'Notes');
        if (notes) {
            const notesTitle = document.createElement('h3');
            notesTitle.className = 'all-risk-view-detail-title';
            notesTitle.textContent = 'Notes';
            const notesBlock = document.createElement('p');
            notesBlock.className = 'all-risk-view-detail-notes';
            notesBlock.textContent = notes;
            detail.append(notesTitle, notesBlock);
        }
        return detail;
    }

    async function getAssociatedProductName(quote) {
        const departmentId = Number(value(quote, 'departmentId', 'DepartmentId') || 0);
        const associatedProductId = Number(value(quote, 'associatedProductId', 'AssociatedProductId') || 0);
        if (!departmentId || !associatedProductId) return '-';

        productsLookupTask ??= request('/api/all-risk/lookups/products');
        const productsList = await productsLookupTask;
        const associatedProduct = productsList.find(item =>
            Number(value(item, 'departmentId', 'DepartmentId')) === departmentId &&
            Number(value(item, 'productId', 'ProductId')) === associatedProductId);
        return associatedProduct
            ? `${value(associatedProduct, 'departmentName', 'DepartmentName')} - ${value(associatedProduct, 'productName', 'ProductName')}`
            : `Product ${associatedProductId}`;
    }

    async function deleteQuote(button, quoteId) {
        const confirmed = window.Swal
            ? (await window.Swal.fire({
                icon: 'warning',
                title: 'Delete quotation?',
                text: 'This quotation will be removed from the active list.',
                showCancelButton: true,
                confirmButtonText: 'Delete',
                cancelButtonText: 'Cancel',
                confirmButtonColor: '#d81919'
            })).isConfirmed
            : window.confirm('Delete this quotation? This cannot be undone.');
        if (!confirmed) return;

        button.disabled = true;
        setMessage('', false);
        setProgress(true, 'Deleting quotation...');
        try {
            await request(`/api/all-risk/quotes/${encodeURIComponent(quoteId)}`, { method: 'DELETE' });
            allQuotes = allQuotes.filter(quote =>
                Number(value(quote, 'quoteId', 'QuoteId')) !== quoteId);
            applyFilters();
            setMessage('Quotation deleted successfully.', true);
        } catch (error) {
            setMessage(error.message, false);
            button.disabled = false;
        } finally {
            setProgress(false);
        }
    }

    function calculationUrl(quoteId, quotationId) {
        const query = new URLSearchParams({ Info: String(productId), quoteId: String(quoteId) });
        if (quotationId > 0) query.set('quotationId', String(quotationId));
        return `/AllRisk/all-risk-calc.html?${query}`;
    }

    function actionIcon(action) {
        const icons = {
            view: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><circle cx="11" cy="11" r="7"></circle><path d="m20 20-4-4"></path><path d="M8 11h6"></path></svg>',
            edit: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 20h9"></path><path d="M16.5 3.5a2.121 2.121 0 0 1 3 3L7 19l-4 1 1-4Z"></path></svg>',
            slip: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z"></path><polyline points="14 2 14 8 20 8"></polyline><line x1="16" y1="13" x2="8" y2="13"></line><line x1="16" y1="17" x2="8" y2="17"></line></svg>',
            delete: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><polyline points="3 6 5 6 21 6"></polyline><path d="m19 6-1 14a2 2 0 0 1-2 2H8a2 2 0 0 1-2-2L5 6"></path><path d="M10 11v6"></path><path d="M14 11v6"></path><path d="M9 6V4a1 1 0 0 1 1-1h4a1 1 0 0 1 1 1v2"></path></svg>'
        };
        return icons[action];
    }

    function appendInsuredNames(cell, rawName) {
        const list = document.createElement('div');
        list.className = 'cgl-insured-list';
        const entities = [];
        String(rawName ?? '').split(',').map(part => part.trim()).filter(Boolean).forEach(part => {
            if (part.startsWith('(') && entities.length)
                entities[entities.length - 1] += `, ${part}`;
            else
                entities.push(part);
        });
        entities.forEach(part => {
                const item = document.createElement('div');
                item.className = 'cgl-insured-item';
                item.textContent = part;
                list.appendChild(item);
            });
        cell.appendChild(list);
    }

    function appendCreator(cell, rawName) {
        const name = String(rawName ?? '').trim();
        const container = document.createElement('div');
        container.className = 'cgl-created-by';
        const avatar = document.createElement('span');
        avatar.className = 'cgl-avatar';
        avatar.textContent = getInitials(name);
        const label = document.createElement('span');
        label.textContent = name || '-';
        container.append(avatar, label);
        cell.appendChild(container);
    }

    function appendStatus(cell, status, done) {
        const badge = document.createElement('span');
        badge.className = `cgl-badge ${done ? 'cgl-status-ok' : 'cgl-status-pending'}`;
        badge.textContent = status;
        cell.appendChild(badge);
    }

    function value(item, camelName, pascalName) {
        return item?.[camelName] ?? item?.[pascalName];
    }

    function parseTimestamp(value) {
        if (!value) return null;
        const date = new Date(value);
        return Number.isNaN(date.getTime()) ? null : date;
    }

    function parseDate(value) {
        const match = /^(\d{2})\/(\d{2})\/(\d{4})$/.exec(value.trim());
        if (!match) return null;
        const [, day, month, year] = match.map(Number);
        const date = new Date(year, month - 1, day);
        return date.getFullYear() === year &&
            date.getMonth() === month - 1 &&
            date.getDate() === day ? date : null;
    }

    function formatDate(date) {
        return date
            ? new Intl.DateTimeFormat('en-GB', {
                day: '2-digit', month: '2-digit', year: 'numeric'
            }).format(date)
            : '-';
    }

    function formatDateKey(date) {
        return `${date.getFullYear()}-${date.getMonth() + 1}-${date.getDate()}`;
    }

    function formatTime(date) {
        return date
            ? new Intl.DateTimeFormat('en-GB', {
                hour: '2-digit', minute: '2-digit', hourCycle: 'h23'
            }).format(date)
            : '-';
    }

    function formatPremium(amount) {
        if (amount == null || amount === '') return '-';
        const number = Number(amount);
        return Number.isFinite(number)
            ? new Intl.NumberFormat('en-IN', { maximumFractionDigits: 2 }).format(number)
            : '-';
    }

    function normalizeForSearch(text) {
        return String(text ?? '').replace(/\u00a0/g, ' ').toLowerCase();
    }

    function getInitials(name) {
        const parts = String(name ?? '').split(/\s+/).filter(Boolean);
        if (!parts.length) return '?';
        return (parts.length === 1
            ? parts[0][0]
            : parts[0][0] + parts[parts.length - 1][0]).toUpperCase();
    }

    function getJwtToken() {
        return sessionStorage.getItem('authToken') || localStorage.getItem('authToken') || '';
    }

    function getAuthHeaders(additionalHeaders = {}) {
        const token = getJwtToken();
        if (!token) throw new Error('Login token is missing. Please log in again.');
        return {
            ...additionalHeaders,
            Authorization: `Bearer ${token}`
        };
    }

    async function request(url, options = {}) {
        const response = await fetch(url, {
            ...options,
            headers: getAuthHeaders(options.headers || {})
        });
        if (response.status === 401) {
            logout();
            throw new Error('Your session has expired. Please log in again.');
        }
        if (!response.ok) throw await createResponseError(response);
        if (response.status === 204) return null;
        return response.json();
    }

    async function createResponseError(response) {
        const body = await response.json().catch(() => null);
        return new Error(body?.message || body?.title || `Request failed (${response.status}).`);
    }

    function canSelectLocation() {
        return (sessionStorage.getItem('loginType') || sessionStorage.getItem('TempLoginType')) === '1' &&
            getSessionLocationId() === '1';
    }

    function getSessionLocationId() {
        return sessionStorage.getItem('LocationID') ||
            sessionStorage.getItem('TempLocation') ||
            '';
    }

    function logout() {
        sessionStorage.clear();
        localStorage.removeItem('authToken');
        window.location.replace('/AdminLogin.html');
    }

    function setProgress(isVisible, message = 'Loading quotations...') {
        $('allRiskViewProgress').hidden = !isVisible;
        $('allRiskViewProgressText').textContent = message;
    }

    function setMessage(text, success) {
        const error = $('listError');
        const message = $('listSuccess');
        error.hidden = true;
        message.hidden = true;
        if (!text) return;
        const target = success ? message : error;
        target.textContent = text;
        target.hidden = false;
    }
})();
