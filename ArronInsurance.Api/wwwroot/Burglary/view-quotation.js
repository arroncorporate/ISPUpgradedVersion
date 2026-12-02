(function () {
    'use strict';

    const $ = id => document.getElementById(id);
    const pageSize = 20;
    const months = Array.from({ length: 12 }, (_, index) =>
        new Intl.DateTimeFormat('en', { month: 'long', timeZone: 'UTC' })
            .format(new Date(Date.UTC(2020, index, 1))));
    const loginId = sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || '';
    const sessionLocationId = sessionStorage.getItem('LocationID') ||
        sessionStorage.getItem('TempLocation') || '';
    let activeSearch = null;
    let currentPage = 1;
    let totalCount = 0;
    let isLoading = false;

    document.addEventListener('DOMContentLoaded', initialize);
    window.addEventListener('pageshow', event => {
        if (event.persisted && loginId)
            void loadQuotes(currentPage);
    });

    async function initialize() {
        if (!loginId || !getJwtToken()) {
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

        populateDateFilters();
        $('locationFilterRow').hidden = !canSelectLocation();
        bindEvents();
        await loadLocations();
        void loadQuotes(1);
    }

    function populateDateFilters() {
        months.forEach((month, index) => {
            $('filterMonthValue').add(new Option(month, String(index + 1)));
        });

        const currentYear = new Date().getFullYear();
        for (let year = currentYear; year >= 2020; year--)
            $('filterYearValue').add(new Option(String(year), String(year)));
        $('filterYearValue').value = String(currentYear);
    }

    function bindEvents() {
        $('searchQuotes').addEventListener('click', searchQuotes);
        $('resetFilters').addEventListener('click', resetFilters);
        $('combineFilters').addEventListener('change', updateSelectedFilter);
        $('locationFilter').addEventListener('change', () => void loadQuotes(1));
        document.querySelectorAll('input[name="searchMode"]').forEach(input => {
            input.addEventListener('change', updateSelectedFilter);
        });
        $('quotesBody').addEventListener('click', handleQuoteAction);
        $('previousPage').addEventListener('click', () => void loadQuotes(currentPage - 1));
        $('nextPage').addEventListener('click', () => void loadQuotes(currentPage + 1));
        $('insuredNameFilter').addEventListener('input', () => {
            if ($('insuredNameFilter').value.trim())
                $('filterName').checked = true;
            updateSelectedFilter();
        });
        $('filterMonthValue').addEventListener('change', () => {
            if ($('filterMonthValue').value !== '0')
                $('filterMonth').checked = true;
            updateSelectedFilter();
        });
        $('generateDateFilter').addEventListener('change', () => {
            if ($('generateDateFilter').value)
                $('filterDate').checked = true;
            updateSelectedFilter();
        });
    }

    async function loadQuotes(requestedPage) {
        if (isLoading || requestedPage < 1)
            return false;

        isLoading = true;
        setMessage('', false);
        setProgress(true);
        $('quotesLoading').hidden = false;
        $('quotesTableWrap').hidden = true;
        $('emptyQuotes').hidden = true;
        $('pagination').hidden = true;

        try {
            const query = new URLSearchParams({ page: String(requestedPage) });
            if (activeSearch) {
                query.set('searchMode', activeSearch.mode);
                if (activeSearch.month)
                    query.set('month', String(activeSearch.month));
                if (activeSearch.year)
                    query.set('year', String(activeSearch.year));
                if (activeSearch.insuredName)
                    query.set('insuredName', activeSearch.insuredName);
                if (activeSearch.generateDate)
                    query.set('generateDate', activeSearch.generateDate);
            }

            const locationId = $('locationFilterRow').hidden
                ? sessionLocationId
                : $('locationFilter').value;
            const response = await fetch(`/api/burglary/quotations?${query}`, {
                headers: getJwtHeaders(canSelectLocation()
                    ? { 'X-Location-Id': locationId }
                    : {})
            });
            if (response.status === 401) {
                sessionStorage.clear();
                localStorage.removeItem('authToken');
                window.location.replace('/AdminLogin.html');
                return false;
            }
            if (!response.ok)
                throw await createResponseError(response);

            const result = await response.json();
            const quotations = getValue(result, 'quotations', 'Quotations');
            if (!Array.isArray(quotations))
                throw new Error('The Burglary quotations response has an unexpected format.');

            const responsePage = Number(getValue(result, 'page', 'Page'));
            currentPage = Number.isSafeInteger(responsePage) && responsePage > 0
                ? responsePage
                : requestedPage;
            totalCount = Number(getValue(result, 'totalCount', 'TotalCount')) || 0;
            renderPage(quotations);
            return true;
        } catch (error) {
            $('quotesLoading').hidden = true;
            setMessage(error.message || 'Unable to load Burglary quotations.', false);
            return false;
        } finally {
            isLoading = false;
            setProgress(false);
        }
    }

    async function loadLocations() {
        if ($('locationFilterRow').hidden)
            return;

        try {
            const response = await fetch('/api/master/user/locations', {
                headers: getJwtHeaders()
            });
            if (response.status === 401) {
                logout();
                return;
            }
            if (!response.ok)
                throw await createResponseError(response);
            const locations = await response.json();
            if (!Array.isArray(locations))
                throw new Error('The locations response has an unexpected format.');

            const select = $('locationFilter');
            select.replaceChildren(new Option('All Locations', '0'));
            locations.forEach(location => select.add(new Option(
                getValue(location, 'locationName', 'LocationName') || '',
                String(getValue(location, 'locationId', 'LocationId')))));
            if ([...select.options].some(option => option.value === sessionLocationId))
                select.value = sessionLocationId;
        } catch (error) {
            $('locationFilterRow').hidden = true;
            setMessage(error.message || 'Unable to load locations.', false);
        }
    }

    function searchQuotes() {
        setMessage('', false);
        const combine = $('combineFilters').checked;
        const selectedMode = document.querySelector('input[name="searchMode"]:checked')?.value;
        if (!combine && !selectedMode) {
            setMessage('Select a filter option or combine all filters to search.', false);
            return;
        }

        const modes = combine ? ['month', 'name', 'date'] : [selectedMode];
        const month = Number($('filterMonthValue').value);
        const year = Number($('filterYearValue').value);
        const insuredName = $('insuredNameFilter').value.trim();
        const generateDate = parseDate($('generateDateFilter').value);
        if (modes.includes('month') && (!month || !year)) {
            setMessage('Select a month and year.', false);
            return;
        }
        if (modes.includes('name') && !insuredName) {
            setMessage('Enter an insured name to search.', false);
            return;
        }
        if (modes.includes('date') && !generateDate) {
            setMessage('Enter a valid generate date in dd/mm/yyyy format.', false);
            return;
        }

        activeSearch = {
            mode: combine ? 'all' : selectedMode,
            month: modes.includes('month') ? month : null,
            year: modes.includes('month') ? year : null,
            insuredName: modes.includes('name') ? insuredName : '',
            generateDate: modes.includes('date') ? formatDateKey(generateDate) : ''
        };
        void loadQuotes(1);
    }

    function resetFilters() {
        $('combineFilters').checked = false;
        document.querySelectorAll('input[name="searchMode"]').forEach(input => {
            input.checked = false;
        });
        $('filterMonthValue').value = '0';
        $('filterYearValue').value = String(new Date().getFullYear());
        $('insuredNameFilter').value = '';
        $('generateDateFilter').value = '';
        activeSearch = null;
        updateSelectedFilter();
        void loadQuotes(1);
    }

    function updateSelectedFilter() {
        document.querySelectorAll('.cgl-filter-option').forEach(option => {
            option.classList.toggle(
                'selected',
                Boolean(option.querySelector('input[type="radio"]:checked')));
        });
    }

    function renderPage(quotations) {
        $('quotesLoading').hidden = true;
        $('quotationCount').textContent =
            `${totalCount} ${totalCount === 1 ? 'Quotation' : 'Quotations'}`;
        $('quotesBody').replaceChildren();
        quotations.forEach((quotation, index) => {
            $('quotesBody').appendChild(createQuoteRow(
                quotation,
                (currentPage - 1) * pageSize + index + 1));
        });

        const hasQuotations = quotations.length > 0;
        $('quotesTableWrap').hidden = !hasQuotations;
        $('emptyQuotes').hidden = hasQuotations;
        const pageCount = Math.ceil(totalCount / pageSize);
        $('pagination').hidden = pageCount <= 1;
        $('pageSummary').textContent = hasQuotations
            ? `Showing ${(currentPage - 1) * pageSize + 1}-${(currentPage - 1) * pageSize + quotations.length} of ${totalCount}`
            : 'No quotations found.';
        $('previousPage').disabled = currentPage <= 1;
        $('nextPage').disabled = currentPage >= pageCount;
    }

    function createQuoteRow(quotation, rowNumber) {
        const quoteId = Number(getValue(quotation, 'quoteId', 'QuoteId'));
        const quotationId = Number(getValue(quotation, 'quotationId', 'QuotationId'));
        const locationId = Number(getValue(quotation, 'locationId', 'LocationId'));
        const row = document.createElement('tr');
        if (rowNumber % 2 === 0)
            row.className = 'cgl-grid-alt-row';

        const slipGenerated = Boolean(getValue(quotation, 'slipGenerated', 'SlipGenerated'));
        const cells = [
            { text: rowNumber, center: true },
            { text: getValue(quotation, 'quoteNumber', 'QuoteNumber') || '-', center: true },
            { text: formatDate(parseTimestamp(getValue(quotation, 'createdOn', 'CreatedOn'))), center: true },
            { text: '-', center: true },
            { text: '-', center: true },
            { insured: getValue(quotation, 'insuredName', 'InsuredName') || '-' },
            { text: formatPremium(getValue(quotation, 'premiumPayable', 'PremiumPayable')) },
            { creator: getValue(quotation, 'createdByName', 'CreatedByName') || '-' },
            { status: slipGenerated ? 'Generated' : 'Pending', done: slipGenerated },
            { status: 'Pending', done: false }
        ];
        cells.forEach(cellData => {
            const cell = document.createElement('td');
            if (cellData.center)
                cell.classList.add('cgl-cell-center');
            if ('insured' in cellData)
                appendInsuredNames(cell, cellData.insured);
            else if ('creator' in cellData)
                appendCreator(cell, cellData.creator);
            else if ('status' in cellData)
                appendStatus(cell, cellData.status, cellData.done);
            else
                cell.textContent = String(cellData.text ?? '-');
            row.appendChild(cell);
        });

        const actionCell = document.createElement('td');
        actionCell.className = 'cgl-cell-center';
        actionCell.appendChild(createActions(quoteId, quotationId, locationId));
        row.appendChild(actionCell);
        return row;
    }

    function appendInsuredNames(cell, rawName) {
        const list = document.createElement('div');
        list.className = 'cgl-insured-list';
        String(rawName ?? '').split(',').map(part => part.trim()).filter(Boolean).forEach(name => {
            const item = document.createElement('div');
            item.className = 'cgl-insured-item';
            item.textContent = name;
            list.appendChild(item);
        });
        if (!list.childElementCount)
            list.textContent = '-';
        cell.appendChild(list);
    }

    function appendCreator(cell, name) {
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

    function createActions(quoteId, quotationId, locationId) {
        const actions = document.createElement('div');
        actions.className = 'cgl-actions';
        if (!Number.isSafeInteger(quoteId) || quoteId <= 0 ||
            !Number.isSafeInteger(quotationId) || quotationId <= 0)
            return actions;

        actions.append(
            createActionButton('edit', 'Edit quotation', quoteId, quotationId, locationId, editIcon()),
            createActionButton('slip', 'Generate Slip', quoteId, quotationId, locationId, slipIcon()),
            createActionButton('delete', 'Delete quotation', quoteId, quotationId, locationId, deleteIcon()));
        return actions;
    }

    function createActionButton(action, label, quoteId, quotationId, locationId, icon) {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = `cgl-icon-btn ${action}`;
        button.dataset.action = action;
        button.dataset.quoteId = String(quoteId);
        button.dataset.quotationId = String(quotationId);
        button.dataset.locationId = String(locationId);
        button.setAttribute('aria-label', label);
        button.title = label;
        button.appendChild(icon);
        return button;
    }

    async function handleQuoteAction(event) {
        const button = event.target instanceof Element
            ? event.target.closest('button[data-action]')
            : null;
        if (!button)
            return;

        const quoteId = Number(button.dataset.quoteId);
        const quotationId = Number(button.dataset.quotationId);
        const locationId = Number(button.dataset.locationId);
        const query = new URLSearchParams({
            quoteId: String(quoteId),
            quotationId: String(quotationId),
            locationId: String(locationId)
        });
        if (button.dataset.action === 'edit') {
            window.location.href = `/Burglary/burglary-calc.html?${query}`;
            return;
        }
        if (button.dataset.action === 'slip') {
            window.location.href = `/Burglary/generate-slip.html?${query}`;
            return;
        }
        if (button.dataset.action !== 'delete' ||
            !window.confirm('Delete this Burglary quotation? It will no longer appear in active quotations.'))
            return;

        button.disabled = true;
        setProgress(true, 'Deleting quotation...');
        try {
            const response = await fetch(`/api/burglary/quotations/${encodeURIComponent(quoteId)}`, {
                method: 'DELETE',
                headers: getJwtHeaders({ 'X-Location-Id': String(locationId) })
            });
            if (response.status === 401) {
                logout();
                return;
            }
            if (!response.ok)
                throw await createResponseError(response);
            if (await loadQuotes(1))
                setMessage('Burglary quotation deleted successfully.', true);
        } catch (error) {
            setMessage(error.message || 'Unable to delete the Burglary quotation.', false);
            button.disabled = false;
        } finally {
            setProgress(false);
        }
    }

    function editIcon() {
        return createIcon([
            'M12 20h9',
            'M16.5 3.5a2.12 2.12 0 0 1 3 3L8 18l-4 1 1-4Z'
        ]);
    }

    function slipIcon() {
        return createIcon([
            'M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z',
            'M14 2v6h6',
            'M8 13h8',
            'M8 17h8'
        ]);
    }

    function deleteIcon() {
        return createIcon([
            'M3 6h18',
            'M8 6V4h8v2',
            'M19 6l-1 14H6L5 6',
            'M10 11v5',
            'M14 11v5'
        ]);
    }

    function createIcon(paths) {
        const namespace = 'http://www.w3.org/2000/svg';
        const icon = document.createElementNS(namespace, 'svg');
        icon.setAttribute('viewBox', '0 0 24 24');
        icon.setAttribute('fill', 'none');
        icon.setAttribute('stroke', 'currentColor');
        icon.setAttribute('stroke-width', '2');
        icon.setAttribute('stroke-linecap', 'round');
        icon.setAttribute('stroke-linejoin', 'round');
        icon.setAttribute('aria-hidden', 'true');
        paths.forEach(path => {
            const element = document.createElementNS(namespace, 'path');
            element.setAttribute('d', path);
            icon.appendChild(element);
        });
        return icon;
    }

    function getJwtHeaders(additionalHeaders = {}) {
        const token = sessionStorage.getItem('authToken') ||
            localStorage.getItem('authToken') || '';
        if (!token)
            throw new Error('Login token is missing. Please log in again.');

        return {
            Authorization: `Bearer ${token}`,
            'X-Login-Id': loginId,
            'X-Login-Type': sessionStorage.getItem('loginType') ||
                sessionStorage.getItem('TempLoginType') || '',
            ...additionalHeaders
        };
    }

    async function createResponseError(response) {
        let message = `Request failed (${response.status}).`;
        try {
            const payload = await response.json();
            message = getValue(payload, 'message', 'Message', 'detail', 'Detail') || message;
        } catch {
            if (response.statusText)
                message = response.statusText;
        }
        return new Error(message);
    }

    function getValue(object, ...keys) {
        if (!object || typeof object !== 'object')
            return undefined;
        for (const key of keys) {
            if (Object.prototype.hasOwnProperty.call(object, key))
                return object[key];
            const actualKey = Object.keys(object).find(item =>
                item.toLowerCase() === key.toLowerCase());
            if (actualKey)
                return object[actualKey];
        }
        return undefined;
    }

    function parseTimestamp(value) {
        if (!value)
            return null;
        const date = new Date(value);
        return Number.isNaN(date.getTime()) ? null : date;
    }

    function parseDate(value) {
        const match = /^(\d{2})\/(\d{2})\/(\d{4})$/.exec(value.trim());
        if (!match)
            return null;
        const [, dayText, monthText, yearText] = match;
        const day = Number(dayText);
        const month = Number(monthText);
        const year = Number(yearText);
        const date = new Date(year, month - 1, day);
        return date.getFullYear() === year &&
            date.getMonth() === month - 1 &&
            date.getDate() === day
            ? date
            : null;
    }

    function formatDate(date) {
        return date
            ? new Intl.DateTimeFormat('en-GB', {
                day: '2-digit',
                month: '2-digit',
                year: 'numeric'
            }).format(date)
            : '-';
    }

    function formatDateKey(date) {
        return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`;
    }

    function formatPremium(value) {
        const amount = Number(value);
        return Number.isFinite(amount)
            ? new Intl.NumberFormat('en-IN', { maximumFractionDigits: 2 }).format(amount)
            : '-';
    }

    function getInitials(name) {
        const parts = String(name ?? '').split(/\s+/).filter(Boolean);
        if (!parts.length)
            return '?';
        return (parts.length === 1
            ? parts[0][0]
            : parts[0][0] + parts[parts.length - 1][0]).toUpperCase();
    }

    function getJwtToken() {
        return sessionStorage.getItem('authToken') ||
            localStorage.getItem('authToken') ||
            '';
    }

    function canSelectLocation() {
        const loginType = sessionStorage.getItem('loginType') ||
            sessionStorage.getItem('TempLoginType');
        return loginType === '1' && sessionLocationId === '1';
    }

    function logout() {
        sessionStorage.clear();
        localStorage.removeItem('authToken');
        window.location.replace('/AdminLogin.html');
    }

    function setMessage(message, success) {
        $('listError').hidden = true;
        $('listSuccess').hidden = true;
        if (!message)
            return;
        const target = success ? $('listSuccess') : $('listError');
        target.textContent = message;
        target.hidden = false;
    }

    function setProgress(visible, text = 'Loading quotations...') {
        $('allRiskViewProgressText').textContent = text;
        $('allRiskViewProgress').hidden = !visible;
    }
})();
