(function () {
    'use strict';

    const $ = id => document.getElementById(id);
    const pageSize = 20;
    let currentPage = 1;
    let totalCount = 0;
    let loading = false;

    document.addEventListener('DOMContentLoaded', initialize);

    async function initialize() {
        const loginName = getCreatorName();
        if (loginName) $('welcomeUser').textContent = `Welcome ${loginName}`;
        $('logoutBtn').addEventListener('click', logout);
        const sessionLocationId = sessionStorage.getItem('LocationID') ||
            sessionStorage.getItem('TempLocation') || '';
        const loginType = sessionStorage.getItem('loginType') ||
            sessionStorage.getItem('TempLoginType') || '';
        $('locationFilterRow').hidden = !(loginType === '1' && sessionLocationId === '1');
        $('locationFilter').addEventListener('change', () => {
            currentPage = 1;
            updateNewQuotationLink();
            void loadQuotes();
        });
        $('filterForm').addEventListener('submit', event => {
            event.preventDefault();
            currentPage = 1;
            void loadQuotes(true);
        });
        $('resetFilters').addEventListener('click', () => {
            $('filterForm').reset();
            document.querySelectorAll('input[name="searchMode"]').forEach(input => {
                input.checked = false;
            });
            $('filterYearValue').value = String(new Date().getFullYear());
            updateSelectedFilter();
            currentPage = 1;
            void loadQuotes();
        });
        document.querySelectorAll('input[name="searchMode"]').forEach(input => {
            input.addEventListener('change', updateSelectedFilter);
        });
        $('combineFilters').addEventListener('change', updateSelectedFilter);
        $('previousPage').addEventListener('click', () => {
            if (currentPage > 1) {
                currentPage--;
                void loadQuotes();
            }
        });
        $('nextPage').addEventListener('click', () => {
            if (currentPage * pageSize < totalCount) {
                currentPage++;
                void loadQuotes();
            }
        });
        $('quotesBody').addEventListener('click', event => void handleAction(event));
        populateYears();
        updateSelectedFilter();
        const locationsLoaded = await loadLocations();
        updateNewQuotationLink();
        await loadQuotes();
        if (!locationsLoaded)
            showMessage('The location selector could not be loaded. Your existing location context is being retained.', 'error');
    }

    async function loadLocations() {
        if ($('locationFilterRow').hidden) return true;
        try {
            const locations = await request('/api/master/user/locations');
            if (!Array.isArray(locations))
                throw new Error('The location lookup returned an unexpected response.');

            const select = $('locationFilter');
            select.replaceChildren(new Option('All Locations', '0'));
            locations.forEach(location => {
                const id = location.locationId ?? location.LocationId;
                const name = location.locationName ?? location.LocationName;
                if (id != null && name)
                    select.add(new Option(name, String(id)));
            });

            const requestedLocationId = new URLSearchParams(window.location.search).get('locationId');
            const assignedLocationId = sessionStorage.getItem('LocationID') ||
                sessionStorage.getItem('TempLocation') || '';
            const availableLocationIds = new Set([...select.options].map(option => option.value));
            const selectedLocationId = requestedLocationId &&
                availableLocationIds.has(requestedLocationId)
                ? requestedLocationId
                : assignedLocationId;
            if (!availableLocationIds.has(selectedLocationId))
                throw new Error('Your assigned location is missing from the location lookup.');
            select.value = selectedLocationId;
            return true;
        } catch (error) {
            $('locationFilterRow').hidden = true;
            console.error('Unable to load Cyber quotation locations.', error);
            return false;
        }
    }

    function getSelectedLocationId() {
        if (!$('locationFilterRow').hidden)
            return $('locationFilter').value;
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

    function updateNewQuotationLink() {
        const url = new URL('/Cyber/cyber-calc.html', window.location.origin);
        const locationId = getSelectedLocationId();
        if (locationId) url.searchParams.set('locationId', locationId);
        $('newQuotation').href = url.href;
    }

    async function loadQuotes(validateFilters = false) {
        if (loading) return;
        const combine = $('combineFilters').checked;
        const mode = document.querySelector('input[name="searchMode"]:checked')?.value;
        const search = $('filterSearch').value.trim();
        const month = $('filterMonthValue').value;
        const year = $('filterYearValue').value;
        const selectedDate = parseDisplayDate($('filterGenerateDate').value);

        if (validateFilters && !combine && !mode) {
            showMessage('Select a filter option or combine all filters.');
            return;
        }
        if (validateFilters && (combine || mode === 'insured') && !search) {
            showMessage('Enter an insured name, quote number, or business activity.');
            return;
        }
        if (validateFilters && (combine || mode === 'month') && !month) {
            showMessage('Select a month.');
            return;
        }
        if (validateFilters && (combine || mode === 'date') && !selectedDate) {
            showMessage('Enter a valid generate date (dd/mm/yyyy).');
            return;
        }

        loading = true;
        $('quotesBody').replaceChildren();
        $('emptyState').hidden = true;
        $('quotesTableWrap').hidden = true;
        $('pagination').hidden = true;
        setLoader(true, 'Loading Cyber quotations...');
        try {
            const query = new URLSearchParams({
                page: String(currentPage),
                pageSize: String(pageSize)
            });
            if (combine || mode === 'insured') {
                if (search) query.set('search', search);
            }

            let generatedFrom = '';
            let generatedTo = '';
            if (combine || mode === 'month') {
                if (month && year) {
                    generatedFrom = `${year}-${month.padStart(2, '0')}-01`;
                    generatedTo = lastDayOfMonth(year, month);
                }
            }
            if (combine || mode === 'date') {
                if (selectedDate) {
                    generatedFrom = generatedFrom && generatedFrom > selectedDate
                        ? generatedFrom : selectedDate;
                    generatedTo = generatedTo && generatedTo < selectedDate
                        ? generatedTo : selectedDate;
                }
            }
            if (generatedFrom) query.set('generatedFrom', generatedFrom);
            if (generatedTo) query.set('generatedTo', generatedTo);
            if (generatedFrom && generatedTo && generatedFrom > generatedTo) {
                totalCount = 0;
                renderRows([]);
                updateResultState(0);
                updatePagination();
                clearMessage();
                return true;
            }

            const result = await request(`/api/cyber/quotations?${query}`);
            if (!result || !Array.isArray(result.quotations))
                throw new Error('The Cyber quotation register returned an unexpected response.');
            totalCount = Number(result.totalCount) || 0;
            currentPage = Number(result.page) || currentPage;
            renderRows(result.quotations);
            updateResultState(result.quotations.length);
            $('quotationCount').textContent =
                `${totalCount} ${totalCount === 1 ? 'Quotation' : 'Quotations'}`;
            updatePagination();
            clearMessage();
            return true;
        } catch (error) {
            $('quotationCount').textContent = 'Unable to load quotations';
            showMessage(error.message || 'Unable to load Cyber quotations.', 'error');
            return false;
        } finally {
            setLoader(false);
            loading = false;
        }
    }

    function renderRows(quotations) {
        const body = $('quotesBody');
        body.replaceChildren();
        const labels = [
            'Sr. No.', 'Quote No.', 'Generate Date', 'Placement Date', 'Placement Time',
            'Name of Insured', 'Limit of Liability (Sum Insured)', 'Gross Premium Payable', 'Created By',
            'Status', 'Placement Status', 'Options'
        ];
        quotations.forEach((quote, index) => {
            const row = document.createElement('tr');
            if ((index + 1) % 2 === 0) row.className = 'cgl-grid-alt-row';
            const values = [
                (currentPage - 1) * pageSize + index + 1,
                quote.quoteNumber,
                quote.generatedOn ? formatDate(quote.generatedOn) : '-',
                '-',
                '-',
                quote.insuredName,
                quote.limitOfLiability || '-',
                quote.grossPremiumPayable == null
                    ? '-'
                    : Number(quote.grossPremiumPayable).toFixed(2),
                quote.createdByName || getCreatorName() || '-'
            ];
            values.forEach((value, cellIndex) => {
                const cell = document.createElement('td');
                cell.dataset.label = labels[cellIndex];
                if (cellIndex < 5 || cellIndex === 6 || cellIndex === 7)
                    cell.classList.add('cgl-cell-center');
                if (cellIndex === 5) cell.classList.add('cyber-register-insured');
                cell.textContent = value ?? '';
                row.appendChild(cell);
            });

            const statusCell = document.createElement('td');
            statusCell.dataset.label = labels[9];
            const badge = document.createElement('span');
            const generated = quote.status === 'Generated';
            badge.className = `cgl-badge ${generated ? 'cgl-status-ok' : 'cgl-status-pending'}`;
            badge.textContent = generated ? 'Generated' : 'Draft';
            statusCell.appendChild(badge);
            row.appendChild(statusCell);

            const placementStatusCell = document.createElement('td');
            placementStatusCell.dataset.label = labels[10];
            const placementStatus = document.createElement('span');
            placementStatus.className = 'cgl-badge cgl-status-pending';
            placementStatus.textContent = 'Pending';
            placementStatusCell.appendChild(placementStatus);
            row.appendChild(placementStatusCell);

            const actionsCell = document.createElement('td');
            actionsCell.dataset.label = labels[11];
            const actionGroup = document.createElement('div');
            actionGroup.className = 'cgl-actions';
            const quoteQuery = new URLSearchParams({
                quoteId: String(quote.quoteId),
                quotationId: String(quote.quotationId)
            });
            const selectedLocationId = getSelectedLocationId();
            if (selectedLocationId) quoteQuery.set('locationId', selectedLocationId);
            actionGroup.appendChild(actionLink(
                'Edit quotation',
                `/Cyber/cyber-calc.html?${quoteQuery}`,
                'edit'));
            if (generated) {
                actionGroup.appendChild(actionLink(
                    'View RFQ',
                    `/Cyber/cyber-generate-slip.html?${quoteQuery}`,
                    'view'));
            } else {
                actionGroup.appendChild(disabledAction('View RFQ'));
            }
            const deleteButton = document.createElement('button');
            deleteButton.className = 'cgl-icon-btn delete';
            deleteButton.type = 'button';
            deleteButton.dataset.action = 'delete';
            deleteButton.dataset.quoteId = String(quote.quoteId);
            deleteButton.setAttribute('aria-label', 'Delete quotation');
            deleteButton.title = 'Delete quotation';
            appendIcon(deleteButton, 'delete');
            actionGroup.appendChild(deleteButton);
            actionsCell.appendChild(actionGroup);
            row.appendChild(actionsCell);
            body.appendChild(row);
        });
    }

    function updateResultState(rowCount) {
        $('quotesTableWrap').hidden = rowCount === 0;
        $('emptyState').hidden = rowCount > 0;
    }

    function updatePagination() {
        $('pageInfo').textContent = totalCount === 0
            ? 'No quotations'
            : `Page ${currentPage} of ${Math.max(1, Math.ceil(totalCount / pageSize))} (${totalCount} RFQs)`;
        $('previousPage').disabled = currentPage <= 1;
        $('nextPage').disabled = currentPage * pageSize >= totalCount;
        $('pagination').hidden = totalCount === 0;
    }

    function actionLink(label, href, iconName) {
        const link = document.createElement('a');
        link.className = `cgl-icon-btn ${iconName === 'edit' ? 'edit' : 'slip'}`;
        link.setAttribute('aria-label', label);
        link.title = label;
        link.href = href;
        appendIcon(link, iconName);
        return link;
    }

    function disabledAction(label) {
        const button = document.createElement('button');
        button.className = 'cgl-icon-btn slip';
        button.type = 'button';
        button.disabled = true;
        button.setAttribute('aria-label', label);
        button.title = `${label} is available after the quotation is generated`;
        appendIcon(button, 'view');
        return button;
    }

    async function handleAction(event) {
        const button = event.target.closest('button[data-action="delete"]');
        if (!button) return;
        const confirmed = window.Swal
            ? (await window.Swal.fire({
                icon: 'warning',
                title: 'Delete Cyber quotation?',
                text: 'This quotation will be removed from the active register.',
                showCancelButton: true,
                confirmButtonText: 'Delete',
                cancelButtonText: 'Cancel',
                confirmButtonColor: '#b42318'
            })).isConfirmed
            : window.confirm('Delete this Cyber quotation? It will no longer appear in the active register.');
        if (!confirmed) return;

        setLoader(true, 'Deleting Cyber quotation...');
        try {
            await request(`/api/cyber/quotations/${encodeURIComponent(button.dataset.quoteId)}`, {
                method: 'DELETE'
            });
            if (currentPage > 1 && (currentPage - 1) * pageSize >= totalCount - 1)
                currentPage--;
            if (await loadQuotes())
                showMessage('Cyber quotation deleted.', 'success');
        } catch (error) {
            showMessage(error.message || 'Unable to delete the Cyber quotation.', 'error');
        } finally {
            setLoader(false);
        }
    }

    async function request(url, options = {}) {
        const token = sessionStorage.getItem('authToken') ||
            localStorage.getItem('authToken') || '';
        const headers = new Headers(options.headers || {});
        if (token) headers.set('Authorization', `Bearer ${token}`);
        const locationId = getSelectedLocationId();
        if (locationId) headers.set('X-Location-Id', locationId);
        const response = await fetch(url, { ...options, headers });
        if (response.status === 401) {
            logout();
            throw new Error('Your session has expired. Sign in again.');
        }
        if (!response.ok) {
            let message = `Request failed (${response.status}).`;
            try {
                const problem = await response.json();
                message = problem.message || problem.title || message;
            } catch (error) {
                console.warn('Unable to parse the Cyber API error response.', error);
            }
            throw new Error(message);
        }
        if (response.status === 204) return null;
        return response.json();
    }

    function updateSelectedFilter() {
        document.querySelectorAll('.cgl-filter-option').forEach(option => {
            option.classList.toggle(
                'selected',
                Boolean(option.querySelector('input[type="radio"]:checked')));
        });
    }

    function getCreatorName() {
        return sessionStorage.getItem('loginName') ||
            sessionStorage.getItem('welcomeUser') ||
            sessionStorage.getItem('UserID') ||
            '';
    }

    function appendIcon(element, name) {
        const svgNamespace = 'http://www.w3.org/2000/svg';
        const svg = document.createElementNS(svgNamespace, 'svg');
        svg.setAttribute('viewBox', '0 0 24 24');
        svg.setAttribute('fill', 'none');
        svg.setAttribute('stroke', 'currentColor');
        svg.setAttribute('stroke-width', '2');
        svg.setAttribute('stroke-linecap', 'round');
        svg.setAttribute('stroke-linejoin', 'round');
        svg.setAttribute('aria-hidden', 'true');
        svg.setAttribute('focusable', 'false');
        const paths = {
            edit: ['M12 20h9', 'M16.5 3.5a2.12 2.12 0 0 1 3 3L8 18l-4 1 1-4Z'],
            view: [
                'M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z',
                'M14 2v6h6', 'M8 13h8', 'M8 17h8'
            ],
            delete: ['M3 6h18', 'M8 6V4h8v2', 'M19 6l-1 14H6L5 6', 'M10 11v5', 'M14 11v5']
        };
        paths[name].forEach(data => {
            const path = document.createElementNS(svgNamespace, 'path');
            path.setAttribute('d', data);
            svg.appendChild(path);
        });
        element.appendChild(svg);
    }

    function populateYears() {
        const yearSelect = $('filterYearValue');
        const currentYear = new Date().getFullYear();
        for (let year = currentYear; year >= 2020; year--) {
            const option = document.createElement('option');
            option.value = String(year);
            option.textContent = String(year);
            if (year === currentYear) option.selected = true;
            yearSelect.appendChild(option);
        }
    }

    function lastDayOfMonth(year, month) {
        const day = new Date(Number(year), Number(month), 0).getDate();
        return `${year}-${String(month).padStart(2, '0')}-${String(day).padStart(2, '0')}`;
    }

    function parseDisplayDate(value) {
        const match = /^(\d{2})\/(\d{2})\/(\d{4})$/.exec(value.trim());
        if (!match) return null;
        const day = Number(match[1]);
        const month = Number(match[2]);
        const year = Number(match[3]);
        const date = new Date(Date.UTC(year, month - 1, day));
        if (date.getUTCFullYear() !== year ||
            date.getUTCMonth() !== month - 1 ||
            date.getUTCDate() !== day)
            return null;
        return `${match[3]}-${match[2]}-${match[1]}`;
    }

    function formatDate(value) {
        if (!value) return '-';
        const date = new Date(value);
        return Number.isNaN(date.getTime())
            ? '-'
            : new Intl.DateTimeFormat('en-GB').format(date);
    }

    function showMessage(message, kind = 'error') {
        const element = $('pageMessage');
        element.textContent = message;
        element.className = `cyber-register-message${kind ? ` ${kind}` : ''}`;
        element.hidden = !message;
        if (message && window.Swal) {
            window.Swal.fire({
                icon: kind === 'success' ? 'success' : 'error',
                title: kind === 'success' ? 'Success' : 'Unable to Complete Action',
                text: message
            });
        }
    }

    function clearMessage() {
        $('pageMessage').textContent = '';
        $('pageMessage').hidden = true;
    }

    function setLoader(visible, text) {
        $('pageLoader').hidden = !visible;
        if (text) $('pageLoaderText').textContent = text;
    }

    function logout() {
        sessionStorage.clear();
        localStorage.removeItem('authToken');
        window.location.replace('/AdminLogin.html');
    }
}());
