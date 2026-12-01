(function () {
    'use strict';

    const api = window.SuretyBond;
    const $ = id => document.getElementById(id);
    const pageSize = 20;
    let currentPage = 1;
    let totalCount = 0;
    let loading = false;

    document.addEventListener('DOMContentLoaded', initialize);

    function initialize() {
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
        populateYears();
        document.querySelectorAll('input[name="searchMode"]').forEach(input => {
            input.addEventListener('change', updateSelectedFilter);
        });
        $('combineFilters').addEventListener('change', updateSelectedFilter);
        updateSelectedFilter();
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
        void loadQuotes();
    }

    async function loadQuotes(validateFilters = false) {
        if (loading)
            return;
        const combine = $('combineFilters').checked;
        const mode = document.querySelector('input[name="searchMode"]:checked')?.value;
        const search = $('filterSearch').value.trim();
        const month = $('filterMonthValue').value;
        const year = $('filterYearValue').value;
        const selectedDate = parseDisplayDate($('filterGenerateDate').value);
        if (validateFilters && !combine && !mode) {
            api.showMessage($('pageMessage'), 'Select a filter option or combine all filters.', 'error', undefined, false);
            return;
        }
        if (validateFilters && (combine || mode === 'name') && !search) {
            api.showMessage($('pageMessage'), 'Enter a bidding company to search.', 'error', undefined, false);
            return;
        }
        if (validateFilters && (combine || mode === 'month') && !month) {
            api.showMessage($('pageMessage'), 'Select a month.', 'error', undefined, false);
            return;
        }
        if (validateFilters && (combine || mode === 'date') && !selectedDate) {
            api.showMessage($('pageMessage'), 'Enter a valid generate date (dd/mm/yyyy).', 'error', undefined, false);
            return;
        }

        loading = true;
        $('quotesBody').replaceChildren();
        $('emptyState').hidden = true;
        $('quotesTableWrap').hidden = true;
        $('pagination').hidden = true;
        api.setLoader(true, 'Loading quotations...');
        try {
            const query = new URLSearchParams({
                page: String(currentPage),
                pageSize: String(pageSize)
            });
            if (combine || mode === 'name') {
                if (search) query.set('search', search);
            }
            let createdFrom = '';
            let createdTo = '';
            if (combine || mode === 'month') {
                if (month && year) {
                    createdFrom = `${year}-${month.padStart(2, '0')}-01`;
                    createdTo = lastDayOfMonth(year, month);
                }
            }
            if (combine || mode === 'date') {
                const date = selectedDate || '';
                if (date) {
                    createdFrom = createdFrom && createdFrom > date ? createdFrom : date;
                    createdTo = createdTo && createdTo < date ? createdTo : date;
                }
            }
            if (createdFrom) query.set('createdFrom', createdFrom);
            if (createdTo) query.set('createdTo', createdTo);
            if (createdFrom && createdTo && createdFrom > createdTo) {
                totalCount = 0;
                renderRows([]);
                $('quotationCount').textContent = '0 Quotations';
                $('pageInfo').textContent = 'No quotations';
                $('quotesTableWrap').hidden = true;
                $('emptyState').hidden = false;
                $('pagination').hidden = true;
                api.showMessage($('pageMessage'), '', '');
                $('pageMessage').hidden = true;
                return;
            }

            const result = await api.json(`/api/surety-bond/quotes?${query}`);
            totalCount = result.totalCount;
            currentPage = result.page;
            renderRows(result.quotations || []);
            $('quotesTableWrap').hidden = (result.quotations || []).length === 0;
            $('emptyState').hidden = (result.quotations || []).length > 0;
            $('quotationCount').textContent = `${totalCount} ${totalCount === 1 ? 'Quotation' : 'Quotations'}`;
            $('pageInfo').textContent = totalCount === 0
                ? 'No quotations'
                : `Page ${currentPage} of ${Math.max(1, Math.ceil(totalCount / pageSize))} (${totalCount} RFQs)`;
            $('previousPage').disabled = currentPage <= 1;
            $('nextPage').disabled = currentPage * pageSize >= totalCount;
            $('pagination').hidden = totalCount === 0;
            api.showMessage($('pageMessage'), '', '');
            $('pageMessage').hidden = true;
        } catch (error) {
            $('quotationCount').textContent = 'Unable to load quotations';
            api.showMessage($('pageMessage'), error.message, 'error');
        } finally {
            api.setLoader(false);
            loading = false;
        }
    }

    function renderRows(quotations) {
        const body = $('quotesBody');
        body.replaceChildren();
        quotations.forEach((quote, index) => {
            const row = document.createElement('tr');
            if ((index + 1) % 2 === 0)
                row.className = 'cgl-grid-alt-row';
            const values = [
                (currentPage - 1) * pageSize + index + 1,
                quote.quoteNumber,
                formatDate(quote.createdOn),
                '-',
                '-',
                quote.biddingCompany,
                api.formatAmount(quote.contractValue)
            ];
            values.forEach((value, cellIndex) => {
                const cell = document.createElement('td');
                if (cellIndex < 3)
                    cell.className = 'cgl-cell-center';
                cell.textContent = value ?? '';
                row.appendChild(cell);
            });

            const creatorCell = document.createElement('td');
            appendCreator(creatorCell, getCreatorName());
            row.appendChild(creatorCell);

            const statusCell = document.createElement('td');
            const badge = document.createElement('span');
            const status = quote.generatedOn ? 'Generated' : 'Pending';
            badge.className = `cgl-badge ${status === 'Generated'
                ? 'cgl-status-ok'
                : 'cgl-status-pending'}`;
            badge.textContent = status;
            statusCell.appendChild(badge);
            row.appendChild(statusCell);

            const placementStatusCell = document.createElement('td');
            const placementStatus = document.createElement('span');
            placementStatus.className = 'cgl-badge cgl-status-pending';
            placementStatus.textContent = 'Pending';
            placementStatusCell.appendChild(placementStatus);
            row.appendChild(placementStatusCell);

            const actions = document.createElement('td');
            const actionGroup = document.createElement('div');
            actionGroup.className = 'cgl-actions';
            const quoteQuery = new URLSearchParams({
                quoteId: String(quote.quoteId),
                quotationId: String(quote.quotationId)
            });
            actionGroup.appendChild(actionLink(
                'Edit',
                `/SuretyBond/surety-bond-quotation-form.html?${quoteQuery}`,
                'edit'));
            if (['Ready', 'Generated'].includes(quote.status)) {
                actionGroup.appendChild(actionLink(
                    quote.status === 'Generated' ? 'View RFQ' : 'Generate RFQ',
                    `/SuretyBond/surety-bond-rfq-slip.html?${quoteQuery}`,
                    'view'));
            } else {
                actionGroup.appendChild(disabledAction('Generate RFQ', 'view'));
            }
            const archive = document.createElement('button');
            archive.className = 'cgl-icon-btn delete';
            archive.type = 'button';
            archive.setAttribute('aria-label', 'Archive quotation');
            archive.title = 'Archive quotation';
            appendIcon(archive, 'archive');
            archive.dataset.action = 'archive';
            archive.dataset.quoteId = quote.quoteId;
            actionGroup.appendChild(archive);
            actions.appendChild(actionGroup);
            row.appendChild(actions);
            body.appendChild(row);
        });
    }

    function actionLink(text, href, iconName) {
        const link = document.createElement('a');
        link.className = `cgl-icon-btn ${iconName === 'edit' ? 'edit' : 'slip'}`;
        link.setAttribute('aria-label', text);
        link.title = text;
        link.href = href;
        appendIcon(link, iconName);
        return link;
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
        svg.setAttribute('aria-hidden', 'true');
        svg.setAttribute('focusable', 'false');
        const path = document.createElementNS(svgNamespace, 'path');
        const paths = {
            edit: 'M4 16.5V20h3.5L18.8 8.7l-3.5-3.5L4 16.5zm17.7-10.2a1 1 0 000-1.4l-2.6-2.6a1 1 0 00-1.4 0l-1.7 1.7 3.5 3.5 2.2-1.2z',
            view: 'M14 2H6a2 2 0 00-2 2v16a2 2 0 002 2h12a2 2 0 002-2V8zm0 2.5L18.5 9H14zM6 20V4h6v6h6v10zm3-7h6v1.5H9zm0 3h6v1.5H9z',
            archive: 'M6 7h12l-1 14H7L6 7zm3-4h6l1 2h4v2H4V5h4zm1 6v9h1.5V9zm3 0v9h1.5V9z'
        };
        path.setAttribute('d', paths[name]);
        path.setAttribute('fill', 'currentColor');
        svg.appendChild(path);
        element.appendChild(svg);
    }

    function populateYears() {
        const yearSelect = $('filterYearValue');
        const currentYear = new Date().getFullYear();
        for (let year = currentYear; year >= 2020; year--) {
            const option = document.createElement('option');
            option.value = String(year);
            option.textContent = String(year);
            if (year === currentYear)
                option.selected = true;
            yearSelect.appendChild(option);
        }
    }

    function lastDayOfMonth(year, month) {
        const day = new Date(Number(year), Number(month), 0).getDate();
        return `${year}-${String(month).padStart(2, '0')}-${String(day).padStart(2, '0')}`;
    }

    function parseDisplayDate(value) {
        const match = /^(\d{2})\/(\d{2})\/(\d{4})$/.exec(value.trim());
        if (!match)
            return null;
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
        if (!value)
            return '';
        const date = new Date(value);
        return Number.isNaN(date.getTime())
            ? ''
            : new Intl.DateTimeFormat('en-GB').format(date);
    }

    function disabledAction(label, iconName) {
        const button = document.createElement('button');
        button.className = 'cgl-icon-btn slip';
        button.type = 'button';
        button.disabled = true;
        button.setAttribute('aria-label', label);
        button.title = `${label} is available after the quotation is Ready`;
        appendIcon(button, iconName);
        return button;
    }

    async function handleAction(event) {
        const button = event.target.closest('button[data-action="archive"]');
        if (!button || !await api.confirm(
            'Archive RFQ',
            'Archive this Surety Bond RFQ? It will no longer appear in the active register.',
            'Archive'))
            return;
        api.setLoader(true, 'Archiving quotation...');
        try {
            await api.request(`/api/surety-bond/quotes/${button.dataset.quoteId}/archive`, {
                method: 'POST'
            });
            api.showMessage($('pageMessage'), 'Surety Bond RFQ archived.', 'success');
            api.setLoader(false);
            await loadQuotes();
        } catch (error) {
            api.showMessage($('pageMessage'), error.message, 'error');
        } finally {
            api.setLoader(false);
        }
    }
})();
