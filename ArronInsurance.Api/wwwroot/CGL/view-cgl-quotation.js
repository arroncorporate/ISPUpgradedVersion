(function () {
    'use strict';

    const $ = id => document.getElementById(id);
    const loginId = sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || '';
    function getAuthHeaders(additionalHeaders = {}) {
        const token = sessionStorage.getItem('authToken') || '';

        return {
            ...additionalHeaders,
            ...(token
                ? { 'Authorization': `Bearer ${token}` }
                : {})
        };
    }
        const months = Array.from({ length: 12 }, (_, index) =>
            new Intl.DateTimeFormat('en', { month: 'long', timeZone: 'UTC' })
                .format(new Date(Date.UTC(2020, index, 1))));
        let allQuotes = [];

        document.addEventListener('DOMContentLoaded', initialize);

        async function initialize() {
            if (!loginId) {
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

            populateDateFilters();
            bindEvents();
            await loadQuotes();
        }

        function populateDateFilters() {
            months.forEach((month, index) => {
                const option = document.createElement('option');
                option.value = String(index + 1);
                option.textContent = month;
                $('filterMonthValue').appendChild(option);
            });

            const currentYear = new Date().getFullYear();
            for (let year = currentYear; year >= 2020; year--) {
                const option = document.createElement('option');
                option.value = String(year);
                option.textContent = String(year);
                $('filterYearValue').appendChild(option);
            }
        }

        function bindEvents() {
            $('searchQuotes').addEventListener('click', searchQuotes);
            $('resetFilters').addEventListener('click', resetFilters);
            $('combineFilters').addEventListener('change', updateSelectedFilter);
            document.querySelectorAll('input[name="searchMode"]').forEach(input => {
                input.addEventListener('change', () => {
                    updateSelectedFilter();
                });
                input.addEventListener('click', () => {
                    if (input.checked)
                        updateSelectedFilter();
                });
            });
            $('quotesBody').addEventListener('click', handleQuoteAction);
        }

        async function loadQuotes() {
            setMessage('', false);
            $('quotesLoading').hidden = false;
            $('quotesTableWrap').hidden = true;
            $('emptyQuotes').hidden = true;

            try {
                // const response = await fetch('/api/cgl/view-cgl-quotation', {
                //     headers: { 'X-Login-Id': loginId }
                // });

                const response = await fetch('/api/cgl/view-cgl-quotation', {
                    headers: getAuthHeaders({
                        'X-Login-Id': loginId
                    })
                });

                console.log('CGL View API Status:', response.status);
                console.log(
                    'CGL View API Authorization:',
                    sessionStorage.getItem('authToken') ? 'JWT PRESENT' : 'JWT MISSING'
                );
                if (!response.ok)
                    throw await createResponseError(response);

                const quotes = await response.json();
                if (!Array.isArray(quotes))
                    throw new Error('The quotations response has an unexpected format.');

                allQuotes = quotes;
                renderQuotes(allQuotes);
            } catch (error) {
                setMessage(error.message, false);
                $('quotationCount').textContent = '0 Quotations';
            } finally {
                $('quotesLoading').hidden = true;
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

            const filtered = allQuotes.filter(quote => {
                const createdOn = parseTimestamp(quote.createdOn ?? quote.CreatedOn);
                if (!createdOn)
                    return false;

                if (modes.includes('month') &&
                    (createdOn.getMonth() + 1 !== month || createdOn.getFullYear() !== year))
                    return false;

                if (modes.includes('name') &&
                    !normalizeForSearch(quote.insuredName ?? quote.InsuredName ?? '').includes(name))
                    return false;

                if (modes.includes('date') && formatDateKey(createdOn) !== formatDateKey(date))
                    return false;

                return true;
            });
            renderQuotes(filtered);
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
            renderQuotes(allQuotes);
        }

        function updateSelectedFilter() {
            document.querySelectorAll('.cgl-filter-option').forEach(option => {
                option.classList.toggle('selected', Boolean(option.querySelector('input[type="radio"]:checked')));
            });
        }

        function renderQuotes(quotes) {
            const body = $('quotesBody');
            body.replaceChildren();
            $('quotationCount').textContent =
                `${quotes.length} ${quotes.length === 1 ? 'Quotation' : 'Quotations'}`;
            $('quotesTableWrap').hidden = quotes.length === 0;
            $('emptyQuotes').hidden = quotes.length !== 0;

            quotes.forEach((quote, index) => body.appendChild(createQuoteRow(quote, index + 1)));
        }

        function createQuoteRow(quote, rowNumber) {
            const row = document.createElement('tr');
            if (rowNumber % 2 === 0)
                row.className = 'cgl-grid-alt-row';

            const generatedAt = parseTimestamp(quote.slipGeneratedOn ?? quote.SlipGeneratedOn);
            const createdAt = parseTimestamp(quote.createdOn ?? quote.CreatedOn);
            const values = [
                { value: rowNumber, center: true },
                { value: quote.quoteNumber ?? quote.QuoteNumber ?? '', center: true },
                { value: formatDate(createdAt), center: true },
                { value: formatDate(generatedAt), center: true },
                { value: formatTime(generatedAt), center: true },
                { value: quote.insuredName ?? quote.InsuredName ?? '', insured: true },
                { value: formatPremium(quote.grossPremiumPayable ?? quote.GrossPremiumPayable) },
                { value: quote.createdByName ?? quote.CreatedByName ?? '', creator: true },
                { status: generatedAt ? 'Generated' : 'Pending', generated: Boolean(generatedAt) },
                { status: 'Pending', generated: false },
                { actions: true }
            ];

            values.forEach((cell, columnIndex) => {
                const td = document.createElement('td');
                if (cell.center)
                    td.className = 'cgl-cell-center';

                if (cell.insured)
                    appendInsuredNames(td, cell.value);
                else if (cell.creator)
                    appendCreator(td, cell.value);
                else if (cell.status)
                    appendStatus(td, cell.status, cell.generated);
                else if (cell.actions)
                    appendActions(td, quote);
                else
                    td.textContent = String(cell.value ?? '');

                if (columnIndex === 10)
                    td.classList.add('cgl-cell-center');
                row.appendChild(td);
            });

            return row;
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

            entities.forEach(entity => {
                const item = document.createElement('div');
                item.className = 'cgl-insured-item';
                item.textContent = entity;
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
            label.textContent = name;
            container.append(avatar, label);
            cell.appendChild(container);
        }

        function appendStatus(cell, status, generated) {
            const badge = document.createElement('span');
            badge.className = `cgl-badge ${generated ? 'cgl-status-ok' : 'cgl-status-pending'}`;
            badge.textContent = status;
            cell.appendChild(badge);
        }

        function appendActions(cell, quote) {
            const quoteId = Number(quote.quoteId ?? quote.QuoteId);
            const quotationId = quote.quotationId ?? quote.QuotationId;
            const slipGenerated = Boolean(parseTimestamp(quote.slipGeneratedOn ?? quote.SlipGeneratedOn));
            const actions = document.createElement('div');
            actions.className = 'cgl-actions';
            actions.append(
                createAction('edit', 'Edit Quotation', quoteId, quotationId, slipGenerated),
                createAction('slip', 'Generate Slip', quoteId, quotationId, slipGenerated),
                createAction('delete', 'Delete Quotation', quoteId)
            );
            cell.appendChild(actions);
        }

        function createAction(action, title, quoteId, quotationId, slipGenerated) {
            const button = document.createElement('button');
            button.type = 'button';
            button.className = `cgl-icon-btn ${action}`;
            button.title = title;
            button.setAttribute('aria-label', title);
            button.dataset.action = action;
            button.dataset.quoteId = String(quoteId);
            if (quotationId != null)
                button.dataset.quotationId = String(quotationId);
            if (slipGenerated != null)
                button.dataset.slipGenerated = String(slipGenerated);
            button.innerHTML = actionIcon(action);
            return button;
        }

        async function handleQuoteAction(event) {
            const button = event.target.closest('button[data-action]');
            if (!button)
                return;

            const quoteId = Number(button.dataset.quoteId);
            if (button.dataset.action === 'edit') {
                const quotationId = Number(button.dataset.quotationId);
                const slipGenerated = button.dataset.slipGenerated === 'true';
                window.location.assign(
                    `/CGL/premium-calc.html?quoteId=${encodeURIComponent(quoteId)}&quotationId=${encodeURIComponent(quotationId)}&slipGenerated=${slipGenerated}`);
                return;
            }
            if (button.dataset.action === 'slip') {
                const quotationId = Number(button.dataset.quotationId);
                if (!Number.isInteger(quotationId) || quotationId <= 0) {
                    setMessage(
                        'This quotation has no saved details yet - open it in Premium Calculation and save first.',
                        false);
                    return;
                }
                window.location.assign(
                    `/CGL/generate-slip.html?quoteId=${encodeURIComponent(quoteId)}&quotationId=${encodeURIComponent(quotationId)}&slipGenerated=${button.dataset.slipGenerated === 'true'}`);
                return;
            }

            if (!window.confirm('Delete this quotation? This cannot be undone.'))
                return;

            button.disabled = true;
            setMessage('', false);
            try {
                // const response = await fetch(
                //     `/api/cgl/quotes/${encodeURIComponent(quoteId)}`, {
                //     method: 'DELETE',
                //     headers: { 'X-Login-Id': loginId }
                // }); HZ

                const response = await fetch(
                    `/api/cgl/quotes/${encodeURIComponent(quoteId)}`, {
                    method: 'DELETE',
                    headers: getAuthHeaders({
                        'X-Login-Id': loginId
                    })
                });
                if (!response.ok)
                    throw await createResponseError(response);

                await loadQuotes();
                if ($('listError').hidden)
                    setMessage('Quotation deleted successfully.', true);
            } catch (error) {
                setMessage(error.message, false);
                button.disabled = false;
            }
        }

        function actionIcon(action) {
            const icons = {
                edit: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 20h9"></path><path d="M16.5 3.5a2.121 2.121 0 0 1 3 3L7 19l-4 1 1-4Z"></path></svg>',
                slip: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z"></path><polyline points="14 2 14 8 20 8"></polyline><line x1="16" y1="13" x2="8" y2="13"></line><line x1="16" y1="17" x2="8" y2="17"></line></svg>',
                delete: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><polyline points="3 6 5 6 21 6"></polyline><path d="M19 6l-1 14a2 2 0 0 1-2 2H8a2 2 0 0 1-2-2L5 6"></path><path d="M10 11v6"></path><path d="M14 11v6"></path><path d="M9 6V4a1 1 0 0 1 1-1h4a1 1 0 0 1 1 1v2"></path></svg>'
            };
            return icons[action];
        }

        function normalizeForSearch(value) {
            return String(value ?? '').replace(/\u00a0/g, ' ').toLowerCase();
        }

        function parseDate(value) {
            const match = /^(\d{2})\/(\d{2})\/(\d{4})$/.exec(value.trim());
            if (!match)
                return null;

            const [, day, month, year] = match.map(Number);
            const date = new Date(year, month - 1, day);
            return date.getFullYear() === year && date.getMonth() === month - 1 && date.getDate() === day
                ? date
                : null;
        }

        function parseTimestamp(value) {
            if (!value)
                return null;
            const date = new Date(value);
            return Number.isNaN(date.getTime()) ? null : date;
        }

        function formatDate(date) {
            if (!date)
                return '-';
            return new Intl.DateTimeFormat('en-GB', {
                day: '2-digit', month: '2-digit', year: 'numeric'
            }).format(date);
        }

        function formatDateKey(date) {
            return `${date.getFullYear()}-${date.getMonth() + 1}-${date.getDate()}`;
        }

        function formatTime(date) {
            if (!date)
                return '-';
            return new Intl.DateTimeFormat('en-GB', {
                hour: '2-digit', minute: '2-digit', hourCycle: 'h23'
            }).format(date);
        }

        function formatPremium(value) {
            if (value === null || value === undefined || value === '')
                return '';
            const amount = Number(value);
            return Number.isFinite(amount)
                ? new Intl.NumberFormat('en-IN', { maximumFractionDigits: 0 }).format(amount)
                : '-';
        }

        function getInitials(name) {
            const parts = name.split(/\s+/).filter(Boolean);
            if (!parts.length)
                return '?';
            return (parts.length === 1
                ? parts[0][0]
                : parts[0][0] + parts[parts.length - 1][0]).toUpperCase();
        }

        async function createResponseError(response) {
            const body = await response.json().catch(() => null);
            return new Error(body?.message || body?.title || `Request failed (${response.status}).`);
        }

        function setMessage(text, success) {
            const error = $('listError');
            const message = $('listSuccess');
            error.hidden = true;
            message.hidden = true;
            if (!text)
                return;

            const target = success ? message : error;
            target.textContent = text;
            target.hidden = false;
        }
    
})();
