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
            const sessionLocationId = sessionStorage.getItem('LocationID') ||
                sessionStorage.getItem('TempLocation') || '';
            const availableLocationIds = new Set([...select.options].map(option => option.value));
            const selectedLocationId = requestedLocationId &&
                availableLocationIds.has(requestedLocationId)
                ? requestedLocationId
                : sessionLocationId;
            if (!availableLocationIds.has(selectedLocationId))
                throw new Error('Your assigned location is missing from the location lookup.');
            select.value = selectedLocationId;
            return true;
        } catch (error) {
            $('locationFilterRow').hidden = true;
            console.error('Unable to load D&O quotation locations.', error);
            return false;
        }
    }

    function updateNewQuotationLink() {
        const url = new URL('/DirectorsOfficers/directors-officers-calc.html', window.location.origin);
        const locationId = getSelectedLocationId();
        if (locationId) url.searchParams.set('locationId', locationId);
        $('newQuotation').href = url.href;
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

    async function loadQuotes(validateFilters = false) {
        if (loading) return;
        const combine = $('combineFilters').checked;
        const mode = document.querySelector('input[name="searchMode"]:checked')?.value;
        const search = $('filterSearch').value.trim();
        const month = $('filterMonthValue').value;
        const year = $('filterYearValue').value;
        const selectedDate = parseDisplayDate($('filterGenerateDate').value);

        if (validateFilters && !combine && !mode) {
            showMessage('Select a filter option or combine all filters.', 'error');
            return;
        }
        if (validateFilters && (combine || mode === 'insured') && !search) {
            showMessage('Enter an insured name or quote number to search.', 'error');
            return;
        }
        if (validateFilters && (combine || mode === 'month') && !month) {
            showMessage('Select a month.', 'error');
            return;
        }
        if (validateFilters && (combine || mode === 'date') && !selectedDate) {
            showMessage('Enter a valid generate date (dd/mm/yyyy).', 'error');
            return;
        }

        loading = true;
        $('quotesBody').replaceChildren();
        $('emptyState').hidden = true;
        $('quotesTableWrap').hidden = true;
        $('pagination').hidden = true;
        setLoader(true, 'Loading D&O quotations...');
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
                $('quotationCount').textContent = '0 Quotations';
                $('pageInfo').textContent = 'No quotations';
                $('pagination').hidden = true;
                clearMessage();
                return;
            }

            const result = await request(`/api/directors-officers/quotations?${query}`);
            if (!result || !Array.isArray(result.quotations))
                throw new Error('The D&O quotation register returned an unexpected response.');
            totalCount = Number(result.totalCount) || 0;
            currentPage = Number(result.page) || currentPage;
            renderRows(result.quotations);
            updateResultState(result.quotations.length);
            $('quotationCount').textContent =
                `${totalCount} ${totalCount === 1 ? 'Quotation' : 'Quotations'}`;
            $('pageInfo').textContent = totalCount === 0
                ? 'No quotations'
                : `Page ${currentPage} of ${Math.max(1, Math.ceil(totalCount / pageSize))} (${totalCount} RFQs)`;
            $('previousPage').disabled = currentPage <= 1;
            $('nextPage').disabled = currentPage * pageSize >= totalCount;
            $('pagination').hidden = totalCount === 0;
            clearMessage();
        } catch (error) {
            $('quotationCount').textContent = 'Unable to load quotations';
            showMessage(error.message || 'Unable to load D&O quotations.', 'error');
        } finally {
            setLoader(false);
            loading = false;
        }
    }

    function renderRows(quotations) {
        const body = $('quotesBody');
        body.replaceChildren();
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
                formatAmount(quote.grossPremiumPayable)
            ];
            values.forEach((value, cellIndex) => {
                const cell = document.createElement('td');
                cell.dataset.label = [
                    'Sr. No.',
                    'Quote No.',
                    'Generate Date',
                    'Placement Date',
                    'Placement Time',
                    'Name of Insured',
                    'Gross Premium'
                ][cellIndex];
                if (cellIndex < 5 || cellIndex === 6)
                    cell.className = 'cgl-cell-center';
                if (cellIndex === 5) cell.classList.add('do-register-insured');
                cell.textContent = value ?? '';
                row.appendChild(cell);
            });

            const creatorCell = document.createElement('td');
            creatorCell.dataset.label = 'Created By';
            appendCreator(creatorCell, quote.createdByName || getCreatorName());
            row.appendChild(creatorCell);

            const statusCell = document.createElement('td');
            statusCell.dataset.label = 'Generate Status';
            const badge = document.createElement('span');
            const generated = quote.status === 'Generated';
            badge.className = `cgl-badge ${generated ? 'cgl-status-ok' : 'cgl-status-pending'}`;
            badge.textContent = generated ? 'Generated' : 'Pending';
            statusCell.appendChild(badge);
            row.appendChild(statusCell);

            const placementStatusCell = document.createElement('td');
            placementStatusCell.dataset.label = 'Placement Status';
            const placementStatus = document.createElement('span');
            placementStatus.className = 'cgl-badge cgl-status-pending';
            placementStatus.textContent = 'Pending';
            placementStatusCell.appendChild(placementStatus);
            row.appendChild(placementStatusCell);

            const actionsCell = document.createElement('td');
            actionsCell.dataset.label = 'Options';
            const actionGroup = document.createElement('div');
            actionGroup.className = 'cgl-actions';
            const query = new URLSearchParams({
                quoteId: String(quote.quoteId),
                quotationId: String(quote.quotationId)
            });
            const selectedLocationId = getSelectedLocationId();
            if (selectedLocationId) query.set('locationId', selectedLocationId);
            actionGroup.appendChild(actionLink(
                'Edit quotation',
                `/DirectorsOfficers/directors-officers-calc.html?${query}`,
                'edit'));
            if (generated) {
                actionGroup.appendChild(actionLink(
                    'View RFQ',
                    `/DirectorsOfficers/directors-officers-generate-slip.html?${query}`,
                    'view'));
            } else {
                actionGroup.appendChild(disabledAction('View RFQ', 'view'));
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

    function actionLink(label, href, iconName) {
        const link = document.createElement('a');
        link.className = `cgl-icon-btn ${iconName === 'edit' ? 'edit' : 'slip'}`;
        link.setAttribute('aria-label', label);
        link.title = label;
        link.href = href;
        appendIcon(link, iconName);
        return link;
    }

    function disabledAction(label, iconName) {
        const button = document.createElement('button');
        button.className = 'cgl-icon-btn slip';
        button.type = 'button';
        button.disabled = true;
        button.setAttribute('aria-label', label);
        button.title = `${label} is available after the quotation is generated`;
        appendIcon(button, iconName);
        return button;
    }

    async function handleAction(event) {
        const button = event.target.closest('button[data-action="delete"]');
        if (!button) return;
        const confirmed = window.Swal
            ? (await window.Swal.fire({
                icon: 'warning',
                title: 'Delete D&O quotation?',
                text: 'This quotation will be removed from the active register.',
                showCancelButton: true,
                confirmButtonText: 'Delete',
                cancelButtonText: 'Cancel',
                confirmButtonColor: '#b42318'
            })).isConfirmed
            : window.confirm('Delete this D&O quotation? It will no longer appear in the active register.');
        if (!confirmed) return;

        setLoader(true, 'Deleting D&O quotation...');
        try {
            await request(`/api/directors-officers/quotations/${encodeURIComponent(button.dataset.quoteId)}`, {
                method: 'DELETE'
            });
            showMessage('D&O quotation deleted.', 'success');
            await loadQuotes();
        } catch (error) {
            showMessage(error.message || 'Unable to delete the D&O quotation.', 'error');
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
                console.warn('Unable to parse the D&O API error response.', error);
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

    function appendCreator(cell, name) {
        if (!name) {
            cell.textContent = '-';
            return;
        }
        const container = document.createElement('div');
        container.className = 'cgl-created-by';
        const avatar = document.createElement('span');
        avatar.className = 'cgl-avatar';
        avatar.textContent = name.trim().split(/\s+/).slice(0, 2)
            .map(part => part.charAt(0).toUpperCase()).join('');
        const label = document.createElement('span');
        label.textContent = name;
        container.append(avatar, label);
        cell.appendChild(container);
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
            edit: [
                'M12 20h9',
                'M16.5 3.5a2.12 2.12 0 0 1 3 3L8 18l-4 1 1-4Z'
            ],
            view: [
                'M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z',
                'M14 2v6h6',
                'M8 13h8',
                'M8 17h8'
            ],
            delete: [
                'M3 6h18',
                'M8 6V4h8v2',
                'M19 6l-1 14H6L5 6',
                'M10 11v5',
                'M14 11v5'
            ]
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
        if (!value) return '';
        const date = new Date(value);
        return Number.isNaN(date.getTime())
            ? ''
            : new Intl.DateTimeFormat('en-GB').format(date);
    }

    function formatAmount(value) {
        if (value === null || value === undefined || value === '') return '';
        const amount = Number(value);
        return Number.isFinite(amount)
            ? new Intl.NumberFormat('en-IN', { maximumFractionDigits: 2 }).format(amount)
            : '';
    }

    function setLoader(visible, message = 'Loading quotations...') {
        $('pageLoaderText').textContent = message;
        $('pageLoader').hidden = !visible;
    }

    function showMessage(message, kind = '') {
        const element = $('pageMessage');
        element.textContent = message;
        element.className = `do-register-message${kind ? ` ${kind}` : ''}`;
        element.hidden = !message;
        if (!message) return;
        if (window.Swal) {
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

    function logout() {
        sessionStorage.clear();
        localStorage.removeItem('authToken');
        window.location.replace('/AdminLogin.html');
    }
}());
