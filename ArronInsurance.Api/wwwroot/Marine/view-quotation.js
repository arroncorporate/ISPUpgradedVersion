(function () {
    'use strict';

    const $ = id => document.getElementById(id);
    const loginId = sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || '';
    function getJwtToken() {
        return sessionStorage.getItem('authToken') ||
            localStorage.getItem('authToken') ||
            '';
    }

    function getJwtHeaders() {
        const token = getJwtToken();

        if (!token) {
            throw new Error('Login token is missing. Please log in again.');
        }

        return {
            'Authorization': `Bearer ${token}`,
            'X-Login-Id': loginId
        };
    }
    const pageSize = 20;
    const months = Array.from({ length: 12 }, (_, index) =>
        new Intl.DateTimeFormat('en', { month: 'long', timeZone: 'UTC' })
            .format(new Date(Date.UTC(2020, index, 1))));
    const marineProducts = {
        15: 'Marine Inland Open Policy',
        16: 'Marine Export Open Policy',
        17: 'Marine Import Open Policy',
        18: 'Marine Inland Specific Policy',
        19: 'Marine Export Specific Policy',
        20: 'Marine Import Specific Policy',
        21: 'Marine Sales Turn Over Policy (STOP) Policy'
    };
    let productId = null;
    let allQuotes = [];
    let filteredQuotes = [];
    let currentPage = 1;
    let totalCount = 0;
    let activeSearch = null;

    document.addEventListener('DOMContentLoaded', initialize);
    window.addEventListener('pageshow', event => {
        if (event.persisted && loginId)
            void loadQuotes(currentPage);
    });

    async function initialize() {
        if (!configureProduct()) return;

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
            localStorage.removeItem('authToken');

            window.location.replace('/AdminLogin.html');
        });

        populateDateFilters();
        $('locationFilterRow').hidden =
            (sessionStorage.getItem('LocationID') || sessionStorage.getItem('TempLocation')) !== '1';
        bindEvents();
        await loadLocations();
        await loadQuotes();
    }

    function configureProduct() {
        const params = new URLSearchParams(window.location.search.replace(/^\?+/, ''));
        const infoKey = [...params.keys()].find(key => key.toLowerCase() === 'info');
        if (!infoKey) return true;

        const requestedProductId = Number(params.get(infoKey));
        const productName = marineProducts[requestedProductId];
        if (!productName) {
            setMessage('Select a valid Marine product (15-21) in the URL.', false);
            $('quotesLoading').hidden = true;
            return false;
        }

        productId = requestedProductId;
        document.title = `View ${productName} Quotations`;
        document.querySelector('.marine-title').textContent =
            `View ${productName} Quotations`;
        document.querySelector('.marine-subtitle').textContent =
            `Search, review and manage saved ${productName} quotations`;
        $('quotationTitle').textContent = `${productName} Quotations`;
        $('emptyQuotesMessage').textContent = `No ${productName} quotations found.`;
        const newQuoteLink = document.querySelector('.marine-title-row .marine-button');
        newQuoteLink.href = `/Marine/premium-calc.html?Info=${productId}`;
        return true;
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
        $('filterYearValue').value = String(currentYear);
    }

    function bindEvents() {
        $('searchQuotes').addEventListener('click', searchQuotes);
        $('resetFilters').addEventListener('click', resetFilters);
        $('locationFilter').addEventListener('change', () => void loadQuotes(1));
        $('combineFilters').addEventListener('change', updateSelectedFilter);
        document.querySelectorAll('input[name="searchMode"]').forEach(input => {
            input.addEventListener('change', updateSelectedFilter);
        });
        $('quotesBody').addEventListener('click', handleQuoteAction);
        $('previousPage').addEventListener('click', () => void loadQuotes(currentPage - 1));
        $('nextPage').addEventListener('click', () => void loadQuotes(currentPage + 1));
    }

    async function loadQuotes(requestedPage = 1) {
        setMessage('', false);
        setPageProgress(true, 'Loading quotations...');
        $('quotesLoading').hidden = false;
        $('quotesTableWrap').hidden = true;
        $('emptyQuotes').hidden = true;
        $('pagination').hidden = true;

        try {
            const loginType = sessionStorage.getItem('loginType') ||
                sessionStorage.getItem('TempLoginType') || '';
            const sessionLocationId = sessionStorage.getItem('LocationID') ||
                sessionStorage.getItem('TempLocation') || '';
            const locationId = $('locationFilterRow').hidden
                ? sessionLocationId
                : $('locationFilter').value;
            const query = new URLSearchParams();
            if (productId !== null)
                query.set('Info', String(productId));
            query.set('page', String(requestedPage));
            if (activeSearch) {
                query.set('searchMode', activeSearch.mode);
                if (activeSearch.month !== null)
                    query.set('month', String(activeSearch.month));
                if (activeSearch.year !== null)
                    query.set('year', String(activeSearch.year));
                if (activeSearch.insuredName)
                    query.set('insuredName', activeSearch.insuredName);
                if (activeSearch.generateDate)
                    query.set('generateDate', activeSearch.generateDate);
            }
            const queryString = query.toString();
            // const response = await fetch(
            //     `/api/marine/view-quotation${queryString ? `?${queryString}` : ''}`, {
            //     headers: {
            //         'X-Login-Id': loginId,
            //         'X-Login-Type': loginType,
            //         'X-Location-Id': locationId
            //     }
            // });

            const response = await fetch(
                `/api/marine/view-quotation${queryString ? `?${queryString}` : ''}`, {
                headers: {
                    ...getJwtHeaders(),
                    'X-Login-Type': loginType,
                    'X-Location-Id': locationId
                }
            });

            if (response.status === 401) {
                sessionStorage.clear();
                localStorage.removeItem('authToken');
                window.location.replace('/AdminLogin.html');
                return;
            }

            if (!response.ok)
                throw await createResponseError(response);

            const result = await response.json();
            const quotes = getValue(result, 'quotations', 'Quotations');
            if (!Array.isArray(quotes))
                throw new Error('The Marine quotations response has an unexpected format.');

            const responsePage = Number(getValue(result, 'page', 'Page'));
            const responseTotalCount = Number(getValue(result, 'totalCount', 'TotalCount'));
            const responsePageSize = Number(getValue(result, 'pageSize', 'PageSize'));
            if (!Number.isInteger(responsePage) || responsePage < 1 ||
                !Number.isInteger(responseTotalCount) || responseTotalCount < 0 ||
                responsePageSize !== pageSize || quotes.length > pageSize)
                throw new Error('The Marine quotations response has invalid pagination data.');

            currentPage = responsePage;
            totalCount = responseTotalCount;
            allQuotes = quotes;
            filteredQuotes = allQuotes;
            renderPage(currentPage);
        } catch (error) {
            allQuotes = [];
            filteredQuotes = [];
            totalCount = 0;
            renderPage(1);
            setMessage(error.message, false);
        } finally {
            $('quotesLoading').hidden = true;
            setPageProgress(false);
        }
    }

    function setPageProgress(isVisible, text = 'Loading quotations...') {
        $('pageProgress').hidden = !isVisible;
        $('pageProgressText').textContent = text;
        $('marineListPage').setAttribute('aria-busy', String(isVisible));
    }

    async function loadLocations() {
        if ($('locationFilterRow').hidden) return;

        const select = $('locationFilter');
        const sessionLocationId = sessionStorage.getItem('LocationID') ||
            sessionStorage.getItem('TempLocation') || '';
        try {
            // const response = await fetch('/api/master/user/locations', {
            //     headers: { 'X-Login-Id': loginId }
            // });
            const response = await fetch('/api/master/user/locations', {
                headers: getJwtHeaders()
            });

            if (response.status === 401) {
                sessionStorage.clear();
                localStorage.removeItem('authToken');
                window.location.replace('/AdminLogin.html');
                return;
            }
            if (!response.ok)
                throw await createResponseError(response);

            const locations = await response.json();
            select.replaceChildren(new Option('All Location', '0'));
            locations.forEach(location => select.add(new Option(
                getValue(location, 'locationName', 'LocationName'),
                String(getValue(location, 'locationId', 'LocationId')))));
            if ([...select.options].some(option => option.value === sessionLocationId))
                select.value = sessionLocationId;
        } catch (error) {
            // Fall back to the logged-in user's own location, as before.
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
        const name = normalize($('insuredNameFilter').value.trim());
        const date = parseDate($('generateDateFilter').value);
        if (modes.includes('month') && month === 0) {
            setMessage('Please select a month and year.', false);
            return;
        }
        if (modes.includes('name') && !name) {
            setMessage('Please enter an insured name to search.', false);
            return;
        }
        if (modes.includes('date') && !date) {
            setMessage('Enter a valid generate date in dd/mm/yyyy format.', false);
            return;
        }

        activeSearch = {
            mode: combine ? 'all' : selectedMode,
            month: modes.includes('month') ? month : null,
            year: modes.includes('month') ? year : null,
            insuredName: modes.includes('name') ? $('insuredNameFilter').value.trim() : '',
            generateDate: modes.includes('date') ? formatDateForQuery(date) : ''
        };
        void loadQuotes(1);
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
        activeSearch = null;
        void loadQuotes(1);
    }

    function updateSelectedFilter() {
        document.querySelectorAll('.marine-filter-option').forEach(option => {
            option.classList.toggle(
                'selected',
                Boolean(option.querySelector('input[type="radio"]:checked')));
        });
    }

    function renderPage(page) {
        const start = (page - 1) * pageSize;
        const body = $('quotesBody');
        body.replaceChildren();
        $('quotationCount').textContent =
            `${totalCount} ${totalCount === 1 ? 'Quotation' : 'Quotations'}`;
        $('quotesTableWrap').hidden = filteredQuotes.length === 0;
        $('emptyQuotes').hidden = filteredQuotes.length !== 0;
        filteredQuotes.forEach((quote, index) =>
            body.appendChild(createQuoteRow(quote, start + index + 1)));

        const pageCount = Math.ceil(totalCount / pageSize);
        const hasPages = pageCount > 1;
        $('pagination').hidden = !hasPages;
        $('pageSummary').textContent = filteredQuotes.length
            ? `Showing ${start + 1}-${start + filteredQuotes.length} of ${totalCount}`
            : 'No quotations found.';
        $('previousPage').disabled = currentPage <= 1;
        $('nextPage').disabled = currentPage >= pageCount;
    }

    function formatDateForQuery(date) {
        const year = date.getFullYear();
        const month = String(date.getMonth() + 1).padStart(2, '0');
        const day = String(date.getDate()).padStart(2, '0');
        return `${year}-${month}-${day}`;
    }

    function createQuoteRow(quote, rowNumber) {
        const row = document.createElement('tr');
        if (rowNumber % 2 === 0)
            row.className = 'marine-grid-alt-row';
        const generatedOn = parseTimestamp(getValue(quote, 'createdOn', 'CreatedOn', 'Marine_Cdate'));
        const placementOn = parseTimestamp(getValue(quote, 'placementDate', 'PlacementDate', 'ps_Cdate'));
        const insuredName = getValue(quote, 'insuredName', 'InsuredName', 'Marine_InsuredName') || '';
        const creator = getValue(quote, 'createdByName', 'CreatedByName', 'login_FirstName') || '';
        const generateStatus = Boolean(getValue(quote, 'slipGenerated', 'SlipGenerated', 'ps_isPrint'));
        const placementStatus = Boolean(getValue(quote, 'isTransferred', 'IsTransferred', 'ps_isTransfer'));
        const values = [
            rowNumber,
            getValue(quote, 'quoteNumber', 'QuoteNumber') || '',
            formatDate(generatedOn),
            formatDate(placementOn),
            formatTime(placementOn),
            insuredName,
            formatPremium(getValue(quote, 'premiumPayable', 'PremiumPayable', 'Marine_Premium_Payable')),
            creator,
            generateStatus ? 'Generated' : 'Pending',
            placementStatus ? 'Transferred' : 'Pending'
        ];

        values.forEach((value, index) => {
            const cell = document.createElement('td');
            if ([0, 2, 3, 4].includes(index))
                cell.className = 'marine-cell-center';
            if (index === 5)
                cell.classList.add('insured-cell');
            if (index === 1)
                cell.classList.add('marine-quote-number');
            if (index === 7) {
                const user = document.createElement('span');
                user.className = 'marine-created-by';
                const avatar = document.createElement('span');
                avatar.className = 'marine-avatar';
                avatar.textContent = initials(String(value));
                const name = document.createElement('span');
                name.textContent = value || '-';
                user.append(avatar, name);
                cell.appendChild(user);
            } else if (index === 5) {
                appendInsuredNames(cell, value);
            } else if (index === 8 || index === 9) {
                const badge = document.createElement('span');
                const isDone = index === 8 ? generateStatus : placementStatus;
                badge.className = `marine-badge ${isDone ? 'marine-status-ok' : 'marine-status-pending'}`;
                badge.textContent = value;
                cell.appendChild(badge);
            } else {
                cell.textContent = value == null || value === '' ? '-' : String(value);
            }
            row.appendChild(cell);
        });

        const actionCell = document.createElement('td');
        actionCell.appendChild(createActions(quote));
        row.appendChild(actionCell);
        return row;
    }

    function appendInsuredNames(cell, rawName) {
        const list = document.createElement('div');
        list.className = 'marine-insured-list';
        const entities = [];

        String(rawName ?? '').split(',').map(part => part.trim()).filter(Boolean).forEach(part => {
            if (part.startsWith('(') && entities.length)
                entities[entities.length - 1] += `, ${part}`;
            else
                entities.push(part);
        });

        entities.forEach(entity => {
            const item = document.createElement('div');
            item.className = 'marine-insured-item';
            item.textContent = entity;
            list.appendChild(item);
        });
        cell.appendChild(list);
    }

    function createActions(quote) {
        const actions = document.createElement('div');
        actions.className = 'marine-actions';
        const quoteId = getValue(quote, 'quoteId', 'QuoteId', 'Marine_QuoteId');
        const quotationId = getValue(quote, 'quotationId', 'QuotationId', 'Marine_QuotationId');
        const rowProductId = getValue(quote, 'productId', 'ProductId', 'ProductID') ?? 0;
        actions.append(
            createAction('edit', 'View or edit quotation', quoteId, quotationId, rowProductId),
            createAction('slip', 'Generate placement slip', quoteId, quotationId, rowProductId),
            createAction('clone', 'Clone quotation', quoteId, quotationId, rowProductId),
            createAction('delete', 'Delete quotation', quoteId)
        );
        return actions;
    }

    function createAction(type, label, quoteId, quotationId, productId) {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = `marine-icon-btn ${type}`;
        button.dataset.action = type;
        button.dataset.quoteId = String(quoteId ?? '');
        button.title = label;
        button.setAttribute('aria-label', label);
        if (quotationId != null)
            button.dataset.quotationId = String(quotationId);
        if (productId != null)
            button.dataset.productId = String(productId);
        button.innerHTML = actionIcon(type);
        return button;
    }

    async function handleQuoteAction(event) {
        const button = event.target.closest('button[data-action]');
        if (!button)
            return;

        const quoteId = Number(button.dataset.quoteId);
        const quotationId = Number(button.dataset.quotationId);
        const productId = Number(button.dataset.productId || 0);
        if (!Number.isInteger(quoteId) || quoteId <= 0) {
            setMessage('This quotation is missing its identifier.', false);
            return;
        }

        if (button.dataset.action === 'edit') {
            const query = new URLSearchParams({
                Info: String(productId),
                quoteid: String(quoteId)
            });
            if (Number.isInteger(quotationId) && quotationId > 0)
                query.set('quotationId', String(quotationId));
            window.location.assign(`/Marine/premium-calc.html?${query}`);
            return;
        }
        if (button.dataset.action === 'clone') {
            // CLONE: open the same premium-calc page with clone=1 so it loads the values as a NEW quotation
            let resolvedQuotationId = quotationId;
            if (!Number.isInteger(resolvedQuotationId) || resolvedQuotationId <= 0) {
                try {
                    setPageProgress(true, 'Loading quotation...');
                    const loginType = sessionStorage.getItem('loginType') ||
                        sessionStorage.getItem('TempLoginType') || '';
                    const response = await fetch(
                        `/api/marine/view-marine-quotation/${encodeURIComponent(quoteId)}`,
                        {
                            headers: {
                                ...getJwtHeaders(),
                                'X-Login-Type': loginType
                            }
                        });
                    if (response.status === 401) {
                        sessionStorage.clear();
                        localStorage.removeItem('authToken');
                        window.location.replace('/AdminLogin.html');
                        return;
                    }
                    if (!response.ok)
                        throw await createResponseError(response);
                    const quotation = await response.json();
                    resolvedQuotationId = Number(quotation.quotationId);
                } catch (error) {
                    setMessage(error.message, false);
                    return;
                } finally {
                    setPageProgress(false);
                }
            }
            if (!Number.isInteger(resolvedQuotationId) || resolvedQuotationId <= 0) {
                setMessage('This quotation has no detail record available to clone.', false);
                return;
            }
            const query = new URLSearchParams({
                Info: String(productId),
                quoteid: String(quoteId),
                quotationId: String(resolvedQuotationId),
                clone: '1'
            });
            window.location.assign(`/Marine/premium-calc.html?${query}`);
            return;
        }
        if (button.dataset.action === 'slip') {
            let resolvedQuotationId = quotationId;
            if (!Number.isInteger(resolvedQuotationId) || resolvedQuotationId <= 0) {
                try {
                    setPageProgress(true, 'Loading quotation...');
                    const loginType = sessionStorage.getItem('loginType') ||
                        sessionStorage.getItem('TempLoginType') || '';
                    // const response = await fetch(
                    //     `/api/marine/view-marine-quotation/${encodeURIComponent(quoteId)}`,
                    //     {
                    //         headers: {
                    //             'X-Login-Id': loginId,
                    //             'X-Login-Type': loginType
                    //         }
                    //     });
                    const response = await fetch(
                        `/api/marine/view-marine-quotation/${encodeURIComponent(quoteId)}`,
                        {
                            headers: {
                                ...getJwtHeaders(),
                                'X-Login-Type': loginType
                            }
                        });

                    if (response.status === 401) {
                        sessionStorage.clear();
                        localStorage.removeItem('authToken');
                        window.location.replace('/AdminLogin.html');
                        return;
                    }
                    if (!response.ok)
                        throw await createResponseError(response);
                    const quotation = await response.json();
                    resolvedQuotationId = Number(quotation.quotationId);
                } catch (error) {
                    setMessage(error.message, false);
                    return;
                } finally {
                    setPageProgress(false);
                }
            }
            if (!Number.isInteger(resolvedQuotationId) || resolvedQuotationId <= 0) {
                setMessage('This quotation has no detail record available for slip generation.', false);
                return;
            }
            const query = new URLSearchParams({
                Info: String(productId),
                quotationId: String(resolvedQuotationId),
                quoteid: String(quoteId)
            });
            window.location.assign(`/Marine/generate-slip.html?${query}`);
            return;
        }

        if (!window.confirm('Delete this Marine quotation? This cannot be undone.'))
            return;
        button.disabled = true;
        setPageProgress(true, 'Deleting quotation...');
        try {
            // const response = await fetch(`/api/marine/quotes/${encodeURIComponent(quoteId)}`, {
            //     method: 'DELETE',
            //     headers: { 'X-Login-Id': loginId }
            // });
            const response = await fetch(`/api/marine/quotes/${encodeURIComponent(quoteId)}`, {
                method: 'DELETE',
                headers: getJwtHeaders()
            });

            if (response.status === 401) {
                sessionStorage.clear();
                localStorage.removeItem('authToken');
                window.location.replace('/AdminLogin.html');
                return;
            }
            if (!response.ok)
                throw await createResponseError(response);
            await loadQuotes();
            if ($('listError').hidden)
                setMessage('Marine quotation deleted successfully.', true);
        } catch (error) {
            setMessage(error.message, false);
            button.disabled = false;
        } finally {
            setPageProgress(false);
        }
    }

    function actionIcon(type) {
        const icons = {
            edit: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 20h9"></path><path d="M16.5 3.5a2.121 2.121 0 0 1 3 3L7 19l-4 1 1-4Z"></path></svg>',
            slip: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z"></path><polyline points="14 2 14 8 20 8"></polyline><line x1="16" y1="13" x2="8" y2="13"></line><line x1="16" y1="17" x2="8" y2="17"></line></svg>',
            clone: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><rect x="9" y="9" width="13" height="13" rx="2"></rect><path d="M5 15H4a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h9a2 2 0 0 1 2 2v1"></path></svg>',
            delete: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><polyline points="3 6 5 6 21 6"></polyline><path d="M19 6l-1 14a2 2 0 0 1-2 2H8a2 2 0 0 1-2-2L5 6"></path><path d="M10 11v6"></path><path d="M14 11v6"></path><path d="M9 6V4a1 1 0 0 1 1-1h4a1 1 0 0 1 1 1v2"></path></svg>'
        };
        return icons[type];
    }

    function getValue(item, ...keys) {
        for (const key of keys) {
            if (item?.[key] !== undefined && item[key] !== null)
                return item[key];
        }
        return null;
    }

    function normalize(value) {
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
        if (value instanceof Date)
            return Number.isNaN(value.getTime()) ? null : value;
        const date = new Date(value);
        return Number.isNaN(date.getTime()) ? null : date;
    }

    function formatDate(date) {
        return date
            ? new Intl.DateTimeFormat('en-GB', { day: '2-digit', month: '2-digit', year: 'numeric' }).format(date)
            : '-';
    }

    function formatTime(date) {
        return date
            ? new Intl.DateTimeFormat('en-GB', { hour: '2-digit', minute: '2-digit', hourCycle: 'h23' }).format(date)
            : '-';
    }

    function dateKey(date) {
        return `${date.getFullYear()}-${date.getMonth() + 1}-${date.getDate()}`;
    }

    function formatPremium(value) {
        if (value === null || value === undefined || value === '')
            return '-';
        const amount = Number(value);
        return Number.isFinite(amount) ? new Intl.NumberFormat('en-IN', { maximumFractionDigits: 0 }).format(amount) : '-';
    }

    function initials(name) {
        const parts = name.trim().split(/\s+/).filter(Boolean);
        if (!parts.length)
            return '?';
        return (parts.length === 1 ? parts[0][0] : parts[0][0] + parts[parts.length - 1][0]).toUpperCase();
    }

    function setMessage(message, success) {
        $('listError').hidden = Boolean(success) || !message;
        $('listSuccess').hidden = !success || !message;
        if (success)
            $('listSuccess').textContent = message;
        else
            $('listError').textContent = message;
    }

    async function createResponseError(response) {
        let message = `The Marine quotation request failed (HTTP ${response.status}).`;
        try {
            const body = await response.json();
            message = body?.message || body?.title || message;
        } catch {
            // Keep the explicit HTTP status message for non-JSON error responses.
        }
        return new Error(message);
    }
})();