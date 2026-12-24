(function () {
    'use strict';

    const pageSize = 20;
    const state = {
        page: 1,
        totalCount: 0,
        loading: false,
        selectedLocationId: ''
    };

    document.addEventListener('DOMContentLoaded', function () {
        const loginName = sessionStorage.getItem('loginName') ||
            sessionStorage.getItem('welcomeUser') ||
            sessionStorage.getItem('UserID');
        if (loginName) document.getElementById('welcomeUser').textContent = 'Welcome ' + loginName;
        document.getElementById('logoutBtn').addEventListener('click', logout);
        $('filterForm').addEventListener('submit', function (event) {
            event.preventDefault();
            state.page = 1;
            void loadRegister(true);
        });
        $('resetFilters').addEventListener('click', resetFilters);
        document.querySelectorAll('input[name="searchMode"]').forEach(function (input) {
            input.addEventListener('change', updateSelectedFilter);
        });
        $('combineFilters').addEventListener('change', updateSelectedFilter);
        $('locationFilter').addEventListener('change', function () {
            state.page = 1;
            state.selectedLocationId = $('locationFilter').value;
            updateNewQuotationLink();
            void loadRegister();
        });
        document.getElementById('previousPage').addEventListener('click', function () {
            if (state.page > 1) {
                state.page -= 1;
                void loadRegister();
            }
        });
        document.getElementById('nextPage').addEventListener('click', function () {
            if (state.page * pageSize < state.totalCount) {
                state.page += 1;
                void loadRegister();
            }
        });
        $('quotationRows').addEventListener('click', function (event) {
            void handleRowAction(event);
        });
        populateYears();
        updateSelectedFilter();
        setLoading(true, 'Loading quotations...');
        void initialize();
    });

    function $(id) {
        return document.getElementById(id);
    }

    function authHeaders() {
        const token = sessionStorage.getItem('authToken') ||
            localStorage.getItem('authToken') || '';
        const headers = {};
        if (token) {
            headers.Authorization = /^\s*Bearer\s/i.test(token) ? token.trim() : 'Bearer ' + token.trim();
        }
        const locationId = state.selectedLocationId ||
            new URLSearchParams(window.location.search).get('locationId') ||
            sessionStorage.getItem('LocationID') ||
            sessionStorage.getItem('TempLocation');
        if (locationId) headers['X-Location-Id'] = locationId;
        return headers;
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
                const problem = await response.json();
                message = problem.message || problem.title || message;
            } catch (error) {
                console.warn('Unable to parse the Fidelity API error response.', error);
            }
            throw new Error(message);
        }
        return response.status === 204 ? null : response.json();
    }

    async function initialize() {
        try {
            const loginType = sessionStorage.getItem('loginType') ||
                sessionStorage.getItem('TempLoginType') || '';
            const assignedLocationId = sessionStorage.getItem('LocationID') ||
                sessionStorage.getItem('TempLocation') || '';
            $('locationFilterRow').hidden = !(loginType === '1' && assignedLocationId === '1');
            state.selectedLocationId = assignedLocationId;
            const locationsLoaded = await loadLocations();
            updateNewQuotationLink();

            await loadRegister();
            if (!locationsLoaded)
                showMessage('The location selector could not be loaded. Your existing location context is being retained.');
        } catch (error) {
            showMessage(error.message);
        } finally {
            setLoading(false);
        }
    }

    async function loadLocations() {
        if ($('locationFilterRow').hidden) return true;
        try {
            const locations = await api('/api/master/user/locations');
            if (!Array.isArray(locations))
                throw new Error('The location lookup returned an unexpected response.');

            const select = $('locationFilter');
            select.replaceChildren(new Option('All Locations', '0'));
            locations.forEach(function (location) {
                const id = location.locationId === undefined
                    ? location.LocationId
                    : location.locationId;
                const name = location.locationName === undefined
                    ? location.LocationName
                    : location.locationName;
                if (id !== null && id !== undefined && name)
                    select.add(new Option(name, String(id)));
            });

            const requestedLocationId = new URLSearchParams(window.location.search).get('locationId');
            const assignedLocationId = sessionStorage.getItem('LocationID') ||
                sessionStorage.getItem('TempLocation') || '';
            const availableLocationIds = new Set(Array.from(select.options, function (option) {
                return option.value;
            }));
            const selectedLocationId = requestedLocationId &&
                availableLocationIds.has(requestedLocationId)
                ? requestedLocationId
                : assignedLocationId;
            if (!availableLocationIds.has(selectedLocationId))
                throw new Error('Your assigned location is missing from the location lookup.');
            select.value = selectedLocationId;
            state.selectedLocationId = selectedLocationId;
            return true;
        } catch (error) {
            $('locationFilterRow').hidden = true;
            console.error('Unable to load Fidelity quotation locations.', error);
            return false;
        }
    }

    function updateNewQuotationLink() {
        const url = new URL('/Fidelity/fidelity-calc.html', window.location.origin);
        let locationId = getSelectedLocationId();
        if (locationId === '0') {
            locationId = sessionStorage.getItem('LocationID') ||
                sessionStorage.getItem('TempLocation') || '';
        }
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

    async function loadRegister(validateFilters) {
        if (state.loading) return;
        $('pageTitle').textContent = 'View Fidelity Guarantee Quotations';
        $('pageSubtitle').textContent = 'Search, review and manage your saved Fidelity quotations';
        $('registerPanel').hidden = false;
        const combine = $('combineFilters').checked;
        const mode = document.querySelector('input[name="searchMode"]:checked');
        const search = $('filterSearch').value.trim();
        const month = $('filterMonthValue').value;
        const year = $('filterYearValue').value;
        const selectedDate = parseDisplayDate($('filterGenerateDate').value);
        const activeMode = mode ? mode.value : '';

        if (validateFilters && !combine && !activeMode) {
            showMessage('Select a filter option or combine all filters together.');
            return;
        }
        if (validateFilters && (combine || activeMode === 'insured') && !search) {
            showMessage('Enter an insured name or quote number.');
            return;
        }
        if (validateFilters && (combine || activeMode === 'month') && !month) {
            showMessage('Select a month.');
            return;
        }
        if (validateFilters && (combine || activeMode === 'date') && !selectedDate) {
            showMessage('Enter a valid generate date (dd/mm/yyyy).');
            return;
        }

        state.loading = true;
        $('quotationRows').replaceChildren();
        $('emptyState').hidden = true;
        $('quotesTableWrap').hidden = true;
        $('pagination').hidden = true;
        setLoading(true, 'Loading Fidelity quotations...');
        try {
            const query = new URLSearchParams({
                page: String(state.page),
                pageSize: String(pageSize)
            });
            if ((combine || activeMode === 'insured') && search)
                query.set('search', search);

            let generatedFrom = '';
            let generatedTo = '';
            if ((combine || activeMode === 'month') && month && year) {
                generatedFrom = year + '-' + month.padStart(2, '0') + '-01';
                generatedTo = lastDayOfMonth(year, month);
            }
            if ((combine || activeMode === 'date') && selectedDate) {
                generatedFrom = generatedFrom && generatedFrom > selectedDate
                    ? generatedFrom
                    : selectedDate;
                generatedTo = generatedTo && generatedTo < selectedDate
                    ? generatedTo
                    : selectedDate;
            }
            if (generatedFrom && generatedTo && generatedFrom > generatedTo) {
                state.totalCount = 0;
                renderRows([]);
                updateResultState(0);
                updatePagination();
                clearMessage();
                return;
            }
            if (generatedFrom) query.set('generatedFrom', generatedFrom);
            if (generatedTo) query.set('generatedTo', generatedTo);

            const result = await api('/api/fidelity/quotations/list?' + query.toString());
            if (!result || !Array.isArray(result.quotations))
                throw new Error('The Fidelity quotation register returned an unexpected response.');
            state.totalCount = Number(result.totalCount) || 0;
            state.page = Number(result.page) || state.page;
            renderRows(result.quotations);
            updateResultState(result.quotations.length);
            $('quotationCount').textContent =
                state.totalCount + ' ' + (state.totalCount === 1 ? 'Quotation' : 'Quotations');
            updatePagination();
            if (state.totalCount === 0)
                showMessage('No Fidelity quotations found.', 'info', 'No Quotations Found', false);
            else clearMessage();
        } catch (error) {
            $('quotationCount').textContent = 'Unable to load quotations';
            showMessage(error.message || 'Unable to load Fidelity quotations.');
        } finally {
            setLoading(false);
            state.loading = false;
        }
    }

    function renderRows(quotations) {
        const body = $('quotationRows');
        body.replaceChildren();
        const labels = [
            'Sr. No.', 'Quote No.', 'Generate Date', 'Placement Date', 'Placement Time',
            'Name of Insured', 'Sum Insured', 'Net Premium', 'Created By', 'Status',
            'Placement Status', 'Options'
        ];
        if (!quotations.length) {
            const row = document.createElement('tr');
            const cell = document.createElement('td');
            cell.colSpan = labels.length;
            cell.textContent = 'No quotations to display.';
            row.appendChild(cell);
            body.appendChild(row);
            return;
        }

        quotations.forEach(function (quote, index) {
            const row = document.createElement('tr');
            if ((index + 1) % 2 === 0) row.className = 'cgl-grid-alt-row';
            const quoteQuery = new URLSearchParams({
                quoteId: String(quote.quoteId),
                quotationId: String(quote.quotationId)
            });
            const selectedLocationId = getSelectedLocationId();
            if (selectedLocationId) quoteQuery.set('locationId', selectedLocationId);
            const values = [
                (state.page - 1) * pageSize + index + 1,
                quote.quoteNumber,
                quote.generatedOn ? formatDate(quote.generatedOn) : '-',
                '-',
                '-',
                quote.insuredName,
                formatCurrency(quote.totalSumInsured),
                formatCurrency(quote.netPayablePremium),
                quote.createdByName || getCreatorName() || '-'
            ];
            values.forEach(function (value, valueIndex) {
                const cell = document.createElement('td');
                cell.dataset.label = labels[valueIndex];
                if (valueIndex <= 4 || valueIndex === 6 || valueIndex === 7)
                    cell.classList.add('cgl-cell-center');
                if (valueIndex === 5)
                    cell.classList.add('fidelity-register-insured');
                cell.textContent = value === null || value === undefined ? '-' : String(value);
                row.appendChild(cell);
            });

            const statusCell = document.createElement('td');
            statusCell.dataset.label = labels[9];
            const status = document.createElement('span');
            const generated = normalizeStatus(quote.status) === 'Generated';
            status.className = 'cgl-badge ' + (generated ? 'cgl-status-ok' : 'cgl-status-pending');
            status.textContent = generated ? 'Generated' : 'Draft';
            statusCell.appendChild(status);
            row.appendChild(statusCell);

            const placementStatusCell = document.createElement('td');
            placementStatusCell.dataset.label = labels[10];
            const placementStatus = document.createElement('span');
            placementStatus.className = 'cgl-badge cgl-status-pending';
            placementStatus.textContent = 'Pending';
            placementStatusCell.appendChild(placementStatus);
            row.appendChild(placementStatusCell);

            const optionsCell = document.createElement('td');
            optionsCell.dataset.label = labels[11];
            const actions = document.createElement('div');
            actions.className = 'cgl-actions';
            actions.appendChild(actionLink(
                'Edit quotation',
                '/Fidelity/fidelity-calc.html?' + quoteQuery,
                'edit'));
            if (generated) {
                actions.appendChild(actionLink(
                    'View Fidelity slip',
                    '/Fidelity/fidelity-generate-slip.html?' + quoteQuery,
                    'view'));
            } else {
                actions.appendChild(disabledAction('View Fidelity slip'));
            }
            const deleteButton = document.createElement('button');
            deleteButton.className = 'cgl-icon-btn delete';
            deleteButton.type = 'button';
            deleteButton.dataset.action = 'archive';
            deleteButton.dataset.quoteId = String(quote.quoteId);
            deleteButton.dataset.quotationId = String(quote.quotationId);
            deleteButton.setAttribute('aria-label', 'Delete quotation');
            deleteButton.title = 'Delete quotation';
            appendIcon(deleteButton, 'delete');
            actions.appendChild(deleteButton);
            optionsCell.appendChild(actions);
            row.appendChild(optionsCell);
            body.appendChild(row);
        });
    }

    function updateResultState(rowCount) {
        $('quotesTableWrap').hidden = rowCount === 0;
        $('emptyState').hidden = rowCount > 0;
    }

    function updatePagination() {
        $('pageSummary').textContent = state.totalCount === 0
            ? 'No quotations'
            : 'Page ' + state.page + ' of ' +
                Math.max(1, Math.ceil(state.totalCount / pageSize)) +
                ' (' + state.totalCount + ' quotations)';
        $('previousPage').disabled = state.page <= 1;
        $('nextPage').disabled = state.page * pageSize >= state.totalCount;
        $('pagination').hidden = state.totalCount === 0;
    }

    function getCreatorName() {
        return sessionStorage.getItem('loginName') ||
            sessionStorage.getItem('welcomeUser') ||
            sessionStorage.getItem('UserID') ||
            '';
    }

    function actionLink(label, href, iconName) {
        const link = document.createElement('a');
        link.className = 'cgl-icon-btn ' + (iconName === 'edit' ? 'edit' : 'slip');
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
        button.title = label + ' is available after the quotation is generated';
        appendIcon(button, 'view');
        return button;
    }

    async function handleRowAction(event) {
        const button = event.target.closest('button[data-action="archive"]');
        if (!button) return;
        const confirmed = window.Swal
            ? (await window.Swal.fire({
                icon: 'warning',
                title: 'Delete Fidelity quotation?',
                text: 'This quotation will be removed from the active register.',
                showCancelButton: true,
                confirmButtonText: 'Delete',
                cancelButtonText: 'Cancel',
                confirmButtonColor: '#b42318'
            })).isConfirmed
            : window.confirm('Delete this Fidelity quotation? It will no longer appear in the active register.');
        if (!confirmed) return;

        setLoading(true, 'Deleting Fidelity quotation...');
        try {
            await api('/api/fidelity/quotations/' +
                encodeURIComponent(button.dataset.quoteId) + '/' +
                encodeURIComponent(button.dataset.quotationId), { method: 'DELETE' });
            if (state.page > 1 && (state.page - 1) * pageSize >= state.totalCount - 1)
                state.page--;
            await loadRegister();
            showMessage('Fidelity quotation deleted.', 'success');
        } catch (error) {
            showMessage(error.message || 'Unable to delete the Fidelity quotation.');
        } finally {
            setLoading(false);
        }
    }

    function resetFilters() {
        $('filterForm').reset();
        document.querySelectorAll('input[name="searchMode"]').forEach(function (input) {
            input.checked = false;
        });
        $('filterYearValue').value = String(new Date().getFullYear());
        updateSelectedFilter();
        state.page = 1;
        void loadRegister();
    }

    function updateSelectedFilter() {
        document.querySelectorAll('.cgl-filter-option').forEach(function (option) {
            option.classList.toggle(
                'selected',
                Boolean(option.querySelector('input[type="radio"]:checked')));
        });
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
        return year + '-' + String(month).padStart(2, '0') + '-' + String(day).padStart(2, '0');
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
        return match[3] + '-' + match[2] + '-' + match[1];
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
        paths[name].forEach(function (data) {
            const path = document.createElementNS(svgNamespace, 'path');
            path.setAttribute('d', data);
            svg.appendChild(path);
        });
        element.appendChild(svg);
    }

    function formatCurrency(value) {
        return new Intl.NumberFormat('en-IN', {
            style: 'currency',
            currency: 'INR',
            minimumFractionDigits: 2,
            maximumFractionDigits: 2
        }).format(Number(value || 0));
    }

    function normalizeStatus(status) {
        const normalized = String(status || '').trim().toLowerCase();
        if (normalized === 'draft') return 'Draft';
        if (normalized === 'generated') return 'Generated';
        return String(status || '').trim();
    }

    function formatDate(value) {
        if (!value) return '-';
        const date = new Date(/^\d{4}-\d{2}-\d{2}$/.test(value)
            ? value + 'T00:00:00'
            : value);
        return Number.isNaN(date.valueOf()) ? value : date.toLocaleDateString('en-IN');
    }

    function showMessage(message, kind, title, showPopup) {
        const panel = $('pageMessage');
        const messageKind = kind || 'error';
        const isSuccess = messageKind === 'success';
        panel.textContent = isSuccess ? '' : message;
        panel.hidden = isSuccess || !message;
        panel.classList.toggle('error', messageKind === 'error');
        panel.classList.toggle('warning', messageKind === 'warning');
        panel.classList.toggle('info', messageKind === 'info');
        if (showPopup === false) return;

        const popupTitle = title || (isSuccess ? 'Success' : 'Cannot Continue');
        if (window.Swal) {
            window.Swal.fire({
                icon: isSuccess ? 'success' : messageKind,
                title: popupTitle,
                text: message,
                confirmButtonColor: '#0739b8'
            });
        } else {
            window.alert(popupTitle + ': ' + message);
        }
    }

    function setLoading(visible, message) {
        const progress = $('pageProgress');
        progress.hidden = !visible;
        progress.setAttribute('aria-busy', String(visible));
        if (visible) $('pageProgressText').textContent = message || 'Loading quotations...';
        document.querySelector('main').setAttribute('aria-busy', String(visible));
    }

    function clearMessage() {
        const panel = $('pageMessage');
        panel.textContent = '';
        panel.hidden = true;
        panel.classList.remove('error', 'warning', 'info');
    }

    function logout() {
        sessionStorage.clear();
        localStorage.removeItem('authToken');
        window.location.replace('/AdminLogin.html');
    }
}());
