(function () {
    'use strict';

    const state = { page: 1, pageSize: 20, totalCount: 0 };

    const pageParams = new URLSearchParams(window.location.search);
    if (pageParams.has('locationId')) {
        pageParams.delete('locationId');
        const query = pageParams.toString();
        window.history.replaceState(
            null,
            '',
            window.location.pathname + (query ? '?' + query : '') + window.location.hash);
    }

    document.addEventListener('DOMContentLoaded', function () {
        const loginName = sessionStorage.getItem('loginName') ||
            sessionStorage.getItem('welcomeUser') ||
            sessionStorage.getItem('UserID');
        if (loginName) $('welcomeUser').textContent = 'Welcome ' + loginName;
        $('logoutBtn').addEventListener('click', logout);
        $('searchForm').addEventListener('submit', function (event) {
            event.preventDefault();
            state.page = 1;
            void loadQuotations(true);
        });
        $('clearFilters').addEventListener('click', function () {
            $('searchForm').reset();
            document.querySelectorAll('input[name="searchMode"]').forEach(function (input) {
                input.checked = false;
            });
            $('filterYearValue').value = String(new Date().getFullYear());
            updateSelectedFilter();
            state.page = 1;
            void loadQuotations(false);
        });
        document.querySelectorAll('input[name="searchMode"]').forEach(function (input) {
            input.addEventListener('change', updateSelectedFilter);
        });
        $('combineFilters').addEventListener('change', updateSelectedFilter);
        $('previousPage').addEventListener('click', function () {
            if (state.page > 1) {
                state.page--;
                void loadQuotations(false);
            }
        });
        $('nextPage').addEventListener('click', function () {
            if (state.page * state.pageSize < state.totalCount) {
                state.page++;
                void loadQuotations(false);
            }
        });
        $('quotationRows').addEventListener('click', function (event) {
            const button = event.target.closest('[data-action]');
            if (button) void handleAction(button);
        });
        populateYears();
        updateSelectedFilter();
        void loadQuotations(false);
    });

    function $(id) {
        return document.getElementById(id);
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
        const assignedLocation = sessionStorage.getItem('LocationID') ||
            sessionStorage.getItem('TempLocation') || '';
        if (/^\d+$/.test(assignedLocation || '')) {
            headers['X-Location-Id'] = assignedLocation;
        }
        return headers;
    }

    async function api(url, options) {
        const response = await fetch(url, Object.assign({
            headers: authHeaders()
        }, options || {}));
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
                message = problem.message || problem.title || message;
            } catch (error) {
                console.warn('Unable to parse the Money API error response.', error);
            }
            throw new Error(message);
        }
        return response.status === 204 ? null : response.json();
    }

    async function loadQuotations(validateFilters) {
        setLoading(true, 'Loading quotations...');
        clearMessage();
        $('quotationRows').replaceChildren();
        $('quotesTableWrap').hidden = true;
        $('pagination').hidden = true;
        $('emptyState').textContent = 'Loading Money quotations...';
        $('emptyState').hidden = false;
        $('quotationCount').textContent = 'Loading...';
        const combine = $('combineFilters').checked;
        const selectedMode = document.querySelector('input[name="searchMode"]:checked');
        const activeMode = selectedMode ? selectedMode.value : '';
        const search = $('filterSearch').value.trim();
        const month = $('filterMonthValue').value;
        const year = $('filterYearValue').value;
        const selectedDate = parseDisplayDate($('filterGenerateDate').value);
        const useSearch = combine || activeMode === 'insured';
        const useMonth = combine || activeMode === 'month';
        const useDate = combine || activeMode === 'date';
        if (validateFilters && !combine && !activeMode) {
            setLoading(false);
            showMessage('Select a filter option or combine all filters together.');
            return;
        }
        if (validateFilters && useSearch && !search) {
            setLoading(false);
            showMessage('Enter an insured name or quote number.');
            return;
        }
        if (validateFilters && useMonth && !month) {
            setLoading(false);
            showMessage('Select a month.');
            return;
        }
        if (validateFilters && useDate && !selectedDate) {
            setLoading(false);
            showMessage('Enter a valid generate date (dd/mm/yyyy).');
            return;
        }
        try {
            const params = new URLSearchParams({
                page: String(state.page),
                pageSize: String(state.pageSize)
            });
            if (useSearch && search) params.set('search', search);
            let generatedFrom = '';
            let generatedTo = '';
            if (useMonth && month && year) {
                generatedFrom = year + '-' + month.padStart(2, '0') + '-01';
                generatedTo = lastDayOfMonth(year, month);
            }
            if (useDate && selectedDate) {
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
                updatePagination();
                clearMessage();
                return;
            }
            if (generatedFrom) params.set('generatedFrom', generatedFrom);
            if (generatedTo) params.set('generatedTo', generatedTo);
            const result = await api('/api/money/quotations/list?' + params.toString());
            if (!result || !Array.isArray(result.quotations)) {
                throw new Error('The quotation register returned an unexpected response.');
            }
            state.page = result.page;
            state.pageSize = result.pageSize;
            state.totalCount = Number(result.totalCount) || 0;
            renderRows(result.quotations);
            clearMessage();
        } catch (error) {
            showMessage(error.message);
            $('quotationRows').replaceChildren();
            $('emptyState').hidden = true;
            $('quotesTableWrap').hidden = true;
            $('quotationCount').textContent = 'Unavailable';
            $('pagination').hidden = true;
            $('pageSummary').textContent = 'Unable to load quotations.';
        } finally {
            setLoading(false);
            updatePagination();
        }
    }

    function renderRows(quotations) {
        const body = $('quotationRows');
        body.replaceChildren();
        $('emptyState').textContent = 'No Money quotations found.';
        $('emptyState').hidden = quotations.length > 0;
        $('quotesTableWrap').hidden = quotations.length === 0;
        $('quotationCount').textContent = state.totalCount + ' ' +
            (state.totalCount === 1 ? 'Quotation' : 'Quotations');
        $('pagination').hidden = quotations.length === 0;
        const labels = [
            'Sr. No.', 'Quote No.', 'Generate Date', 'Placement Date', 'Placement Time',
            'Name of Insured', 'Net Premium', 'Created By',
            'Status', 'Placement Status', 'Options'
        ];
        quotations.forEach(function (quote, index) {
            const row = document.createElement('tr');
            const values = [
                (state.page - 1) * state.pageSize + index + 1,
                quote.quoteNumber,
                quote.generatedOn ? formatDate(quote.generatedOn) : '-',
                '-',
                '-',
                quote.insuredName,
                formatCurrency(quote.netPremium),
                quote.createdByName || getCreatorName()
            ];
            values.forEach(function (value, valueIndex) {
                const cell = appendCell(row, value, labels[valueIndex]);
                if (valueIndex === 0 || (valueIndex >= 2 && valueIndex <= 4) ||
                    valueIndex === 6) {
                    cell.classList.add('money-register-cell-center');
                }
            });
            const statusCell = document.createElement('td');
            statusCell.dataset.label = labels[8];
            const badge = document.createElement('span');
            badge.className = 'money-status money-status-' + String(quote.status || 'draft').toLowerCase();
            badge.textContent = quote.status || 'Draft';
            statusCell.appendChild(badge);
            row.appendChild(statusCell);

            const placementStatusCell = document.createElement('td');
            placementStatusCell.dataset.label = labels[9];
            const placementBadge = document.createElement('span');
            placementBadge.className = 'money-status money-status-pending';
            placementBadge.textContent = 'Pending';
            placementStatusCell.appendChild(placementBadge);
            row.appendChild(placementStatusCell);

            const actionCell = document.createElement('td');
            actionCell.dataset.label = labels[10];
            const actions = document.createElement('div');
            actions.className = 'money-row-actions';
            addAction(actions, 'Edit quotation', 'edit', 'edit', quote);
            if (String(quote.status).toLowerCase() === 'generated') {
                addAction(actions, 'View generated slip', 'slip', 'slip', quote);
            }
            addAction(actions, 'Archive quotation', 'archive', 'delete', quote);
            actionCell.appendChild(actions);
            row.appendChild(actionCell);
            body.appendChild(row);
        });
        $('pageSummary').textContent = quotations.length
            ? 'Showing ' + ((state.page - 1) * state.pageSize + 1) + '-' +
              Math.min(state.page * state.pageSize, state.totalCount) + ' of ' + state.totalCount
            : 'No quotations found.';
    }

    function appendCell(row, value, label) {
        const cell = document.createElement('td');
        if (label) cell.dataset.label = label;
        cell.textContent = value === null || value === undefined ? '—' : String(value);
        row.appendChild(cell);
        return cell;
    }

    function addAction(parent, label, action, icon, quote) {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = 'money-row-action';
        button.dataset.action = action;
        button.dataset.quoteId = String(quote.quoteId);
        button.dataset.quotationId = String(quote.quotationId);
        button.setAttribute('aria-label', label);
        button.title = label;
        appendActionIcon(button, icon);
        parent.appendChild(button);
    }

    function appendActionIcon(button, name) {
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
            slip: [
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
        button.appendChild(svg);
    }

    async function handleAction(button) {
        const action = button.dataset.action;
        const quoteId = button.dataset.quoteId;
        const quotationId = button.dataset.quotationId;
        const params = new URLSearchParams({
            quoteId: quoteId,
            quotationId: quotationId
        });
        const ids = params.toString();
        if (action === 'edit') {
            window.location.href = 'money-calc.html?' + ids;
            return;
        }
        if (action === 'slip') {
            window.location.href = 'money-generate-slip.html?' + ids;
            return;
        }
        if (action !== 'archive') return;
        if (!await confirmAction('Archive Quotation', 'Archive this Money quotation?', 'Archive')) return;
        button.disabled = true;
        setLoading(true, 'Archiving quotation...');
        try {
            await api('/api/money/quotations/' + quoteId + '/' + quotationId, { method: 'DELETE' });
            showMessage('Quotation archived successfully.', 'success');
            if (document.querySelectorAll('#quotationRows tr').length === 1 && state.page > 1) {
                state.page--;
            }
            await loadQuotations(false);
        } catch (error) {
            button.disabled = false;
            showMessage(error.message);
        } finally {
            setLoading(false);
        }
    }

    async function confirmAction(title, text, confirmText) {
        if (window.Swal) {
            const result = await window.Swal.fire({
                title: title,
                text: text,
                icon: 'warning',
                showCancelButton: true,
                confirmButtonText: confirmText,
                cancelButtonText: 'Cancel'
            });
            return result.isConfirmed;
        }
        return window.confirm(text);
    }

    function showMessage(message, kind) {
        const panel = $('pageMessage');
        panel.textContent = message;
        panel.hidden = !message;
        panel.classList.toggle('success', kind === 'success');
        if (kind === 'success' && window.Swal) {
            void window.Swal.fire({ title: 'Success', text: message, icon: 'success' });
        }
    }

    function clearMessage() {
        const panel = $('pageMessage');
        panel.textContent = '';
        panel.hidden = true;
        panel.classList.remove('success');
    }

    function updateSelectedFilter() {
        document.querySelectorAll('.money-register-filter-option').forEach(function (option) {
            option.classList.toggle(
                'selected',
                Boolean(option.querySelector('input[type="radio"]:checked')));
        });
    }

    function getCreatorName() {
        return sessionStorage.getItem('loginName') ||
            sessionStorage.getItem('welcomeUser') ||
            sessionStorage.getItem('UserID') ||
            '-';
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

    function updatePagination() {
        $('previousPage').disabled = state.page <= 1;
        $('nextPage').disabled = state.page * state.pageSize >= state.totalCount;
    }

    function setLoading(visible, text) {
        const progress = $('pageProgress');
        progress.hidden = !visible;
        progress.setAttribute('aria-busy', String(visible));
        if (text) $('pageProgressText').textContent = text;
    }

    function formatCurrency(value) {
        return new Intl.NumberFormat('en-IN', {
            minimumFractionDigits: 2,
            maximumFractionDigits: 2
        }).format(Number(value) || 0);
    }

    function formatDate(value) {
        if (!value) return '—';
        const parts = String(value).slice(0, 10).split('-');
        return parts.length === 3 ? parts[2] + '.' + parts[1] + '.' + parts[0] : String(value);
    }

    function logout() {
        sessionStorage.clear();
        localStorage.removeItem('authToken');
        window.location.replace('/AdminLogin.html');
    }
}());
