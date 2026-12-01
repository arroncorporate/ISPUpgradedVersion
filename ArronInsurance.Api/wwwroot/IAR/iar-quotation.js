// IAR quotation list: quote/quotation ID enrichment fix 2026-10-08
(function () {
    'use strict';

    const qs = new URLSearchParams(location.search);
    const loginId = Number(sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || 0);
    const loginType = Number(sessionStorage.getItem('loginType') || sessionStorage.getItem('TempLoginType') || 0);
    const sessionLocationId = Number(sessionStorage.getItem('LocationID') || sessionStorage.getItem('TempLocation') || 0);

    function getIarAuthHeaders(extraHeaders = {}) {
        const token =
            sessionStorage.getItem("authToken") ||
            localStorage.getItem("authToken") ||
            "";

        const requestHeaders = { ...extraHeaders };

        if (token) {
            requestHeaders["Authorization"] = `Bearer ${token}`;
        }

        const loginId =
            sessionStorage.getItem("loginId") ||
            sessionStorage.getItem("OTPUserID");

        const loginType =
            sessionStorage.getItem("loginType") ||
            sessionStorage.getItem("TempLoginType");

        if (loginId) requestHeaders["X-Login-Id"] = String(loginId);
        if (loginType) requestHeaders["X-Login-Type"] = String(loginType);

        return requestHeaders;
    }


    // const headers = {};
    // if (loginId > 0) headers['X-Login-Id'] = String(loginId);
    // if (loginType > 0) headers['X-Login-Type'] = String(loginType);hz

    const esc = v => String(v ?? '').replace(/[&<>"']/g, x => ({
        '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;'
    }[x]));
    const n = v => Number(String(v ?? 0).replace(/,/g, '')) || 0;
    const prop = (o, ...names) => {
        if (!o) return undefined;
        for (const name of names) {
            if (o[name] !== undefined && o[name] !== null) return o[name];
            const found = Object.keys(o).find(k => k.toLowerCase() === name.toLowerCase());
            if (found) return o[found];
        }
        return undefined;
    };
    const arr = (o, ...names) => {
        const v = prop(o, ...names);
        return Array.isArray(v) ? v : [];
    };
    const date = v => {
        if (!v) return '-';
        const d = new Date(v);
        return isNaN(d) ? String(v) : d.toLocaleDateString('en-GB');
    };

    let state = {
        productId: Number(qs.get('productId') || 0),
        locationId: Number(qs.get('locationId') || sessionLocationId || 0),
        startRow: Number(qs.get('startRow') || 1),
        endRow: Number(qs.get('endRow') || 50)
    };
    let model = null;
    let firstLoad = true;

    function setMessage(msg, ok = false) {
        const e = document.getElementById('message');
        if (!e) return;
        e.className = ok ? 'cgl-alert cgl-alert-success' : 'cgl-alert cgl-alert-error';
        e.textContent = msg || '';
        e.hidden = !msg;
    }

    function fillFilters(m) {
        const loc = document.getElementById('LocationId');
        const locations = arr(m, 'Locations', 'locations');
        loc.innerHTML = '<option value="0">All Locations</option>' + locations.map(x =>
            `<option value="${esc(prop(x, 'Value', 'value'))}">${esc(prop(x, 'Text', 'text'))}</option>`
        ).join('');
        loc.value = String(state.locationId || 0);
        if (![...loc.options].some(o => o.value === loc.value)) loc.value = '0';

        const month = Number(prop(m, 'Month', 'month') || 0);
        const year = Number(prop(m, 'Year', 'year') || new Date().getFullYear());
        const mon = document.getElementById('Month');
        mon.innerHTML = '<option value="0">Select</option>' + Array.from({ length: 12 }, (_, i) =>
            `<option value="${i + 1}">${new Date(2000, i, 1).toLocaleString('en', { month: 'long' })}</option>`
        ).join('');
        mon.value = String(firstLoad ? 0 : month);

        const yr = document.getElementById('Year');
        yr.innerHTML = Array.from({ length: new Date().getFullYear() - 1999 }, (_, i) => new Date().getFullYear() - i)
            .map(y => `<option value="${y}">${y}</option>`).join('');
        yr.value = String(year);

        // The quotation list must always open with the legacy/default "All" state.
        // Search state is restored only after the user has actually searched.
        const defaultAll = firstLoad;
        document.getElementById('CombineFilters').checked = defaultAll ? false : !!prop(m, 'CombineFilters', 'combineFilters');
        document.getElementById('ByMonth').checked = defaultAll ? false : !!prop(m, 'ByMonth', 'byMonth');
        document.getElementById('ByName').checked = defaultAll ? false : !!prop(m, 'ByName', 'byName');
        document.getElementById('ByDate').checked = defaultAll ? false : !!prop(m, 'ByDate', 'byDate');

        document.getElementById('Name').value = defaultAll ? '' : (prop(m, 'Name', 'name') || '');
        document.getElementById('GenerateDate').value = defaultAll ? '' : (prop(m, 'GenerateDate', 'generateDate') || '');
    }

    function render(m) {
        model = m || {};
        fillFilters(model);

        const body = document.getElementById('quotationBody');
        const rows = arr(model, 'Quotations', 'quotations');
        const count = document.getElementById('quotationCount');
        if (count) count.textContent = `${rows.length} Quotations`;
        const empty = document.getElementById('emptyQuotes');
        const tableWrap = document.getElementById('quotesTableWrap');
        if (empty) empty.hidden = rows.length !== 0;
        if (tableWrap) tableWrap.hidden = rows.length === 0;

        body.innerHTML = rows.length ? rows.map((x, i) => {
            const qid = Number(prop(x, 'IAR_QuoteId', 'iar_QuoteId', 'QuoteId', 'quoteId') || 0);
            const quotationId = Number(prop(x, 'IAR_QuotationID', 'iar_QuotationID', 'Iar_QuotationID', 'QuotationID', 'quotationId') || 0);
            const rowNo = prop(x, 'Row', 'row') ?? (state.startRow + i);
            const print = prop(x, 'ps_isPrint', 'ps_IsPrint', 'isPrint');
            const transfer = prop(x, 'ps_isTransfer', 'ps_IsTransfer', 'isTransfer');
            const ok = print === true || print === 1 || String(print).toLowerCase() === 'true';
            const tr = transfer === true || transfer === 1 || String(transfer).toLowerCase() === 'true';
            const insured = prop(x, 'IAR_InsuredName', 'iar_InsuredName', 'InsuredName', 'insuredName') || '';
            const occupancy = prop(x, 'IAR_Occupancy', 'iar_Occupancy', 'Occupancy', 'occupancy') || '';
            const premium = prop(x, 'IAR_PayablePremium', 'iar_PayablePremium', 'PayablePremium', 'payablePremium');
            const createdBy = prop(x, 'login_FirstName', 'login_firstName', 'Login_FirstName', 'createdBy') || '';
            const generated = prop(x, 'IAR_Cdate', 'iar_Cdate', 'Cdate', 'generateDate');
            const uniqueNumber = prop(
                x,
                'UniqueNumber',
                'uniqueNumber',
                'IAR_UniqueNumber',
                'iar_UniqueNumber'
            ) || '-';
            const placement = prop(x, 'ps_Cdate', 'ps_cdate', 'PlacementDate', 'placementDate');

            const editHref = qid > 0 && quotationId > 0
                ? `/IAR/PremiumCalc.html?quoteId=${encodeURIComponent(qid)}&quotationId=${encodeURIComponent(quotationId)}&productId=${encodeURIComponent(state.productId)}`
                : `#`;
            const cloneHref = qid > 0 && quotationId > 0
                ? `/IAR/PremiumCalc.html?quoteId=${encodeURIComponent(qid)}&quotationId=${encodeURIComponent(quotationId)}&productId=${encodeURIComponent(state.productId)}&clone=1`
                : `#`;
            const slipHref = qid > 0 && quotationId > 0
                ? `/IAR/GenerateSlip.html?quoteId=${encodeURIComponent(qid)}&quotationId=${encodeURIComponent(quotationId)}&productId=${encodeURIComponent(state.productId)}`
                : `#`;

            return `<tr>
                <td>${esc(rowNo)}</td>
                    <td>${esc(uniqueNumber)}</td>
                <td>${date(generated)}</td>
             
                <td><div class="iar-name">${esc(insured)}</div></td>
                <td>${esc(occupancy)}</td>
                <td style="text-align:right">${n(premium).toLocaleString('en-IN')}</td>
                <td>${esc(createdBy)}</td>
                <td><span class="cgl-badge ${ok ? 'cgl-status-ok' : 'cgl-status-pending'}">${ok ? 'Generated' : 'Pending'}</span></td>
                <td><span class="cgl-badge ${tr ? 'cgl-status-ok' : 'cgl-status-pending'}">${tr ? 'Transferred' : 'Pending'}</span></td>
                <td>
                    <div class="cgl-actions">
                        <a class="cgl-icon-btn edit" href="${editHref}" data-edit-quote="${esc(qid)}" data-edit-quotation="${esc(quotationId)}" title="Edit quotation" aria-label="Edit quotation"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M12 20h9"/><path d="M16.5 3.5a2.12 2.12 0 0 1 3 3L8 18l-4 1 1-4Z"/></svg></a>
                        <a class="cgl-icon-btn slip" href="${slipHref}" data-slip-quote="${esc(qid)}" data-slip-quotation="${esc(quotationId)}" title="Generate Slip" aria-label="Generate slip"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M6 2h9l5 5v15H6z"/><path d="M14 2v6h6M9 13h8M9 17h8"/></svg></a>
                        <a class="cgl-icon-btn clone" href="${cloneHref}" data-clone-quote="${esc(qid)}" data-clone-quotation="${esc(quotationId)}" title="Clone quotation" aria-label="Clone quotation"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="9" y="9" width="13" height="13" rx="2"/><path d="M5 15H4a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h9a2 2 0 0 1 2 2v1"/></svg></a>
                        <button type="button" class="cgl-icon-btn delete" data-delete="${esc(qid)}" title="Delete quotation" aria-label="Delete quotation"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M3 6h18M8 6V4h8v2M19 6l-1 14H6L5 6M10 10v6M14 10v6"/></svg></button>
                    </div>
                </td>
            </tr>`;
        }).join('') : '<tr><td colspan="11" style="text-align:center;padding:24px">No quotations found.</td></tr>';

        // const pages = arr(model, 'Pages', 'pages');
        // const ps = document.getElementById('pageSelect');
        // ps.innerHTML = pages.map(x =>
        //     `<option value="${esc(prop(x, 'Value', 'value'))}">${esc(prop(x, 'Text', 'text'))}</option>`
        // ).join('');
        // if (!pages.length) ps.innerHTML = `<option value="${state.startRow}-${state.endRow}">${state.startRow}-${state.endRow}</option>`;

        // const selectedPage = prop(model, 'SelectedPage', 'selectedPage');
        // if (selectedPage) ps.value = selectedPage; hz


        const pages = arr(model, 'Pages', 'pages');
        const pageTabs = document.getElementById('pageTabs');

        const selectedPage = String(
            prop(model, 'SelectedPage', 'selectedPage') ||
            `${state.startRow}-${state.endRow}`
        );

        const pageList = pages.length
            ? pages
            : [{
                Value: `${state.startRow}-${state.endRow}`,
                Text: `${state.startRow}-${state.endRow}`
            }];

        const currentIndex = Math.max(
            0,
            pageList.findIndex(x =>
                String(prop(x, 'Value', 'value')) === selectedPage
            )
        );

        pageTabs.innerHTML = `
    <button type="button" class="page-tab"
        data-page-index="${currentIndex - 1}"
        ${currentIndex === 0 ? 'disabled' : ''}>
        <
    </button>
    ${pageList.map((x, i) => `
        <button type="button"
            class="page-tab ${i === currentIndex ? 'active' : ''}"
            data-page-index="${i}">
             ${i + 1}
        </button>
    `).join('')}
    <button type="button" class="page-tab"
        data-page-index="${currentIndex + 1}"
        ${currentIndex >= pageList.length - 1 ? 'disabled' : ''}>
        >
    </button>
`;

        firstLoad = false;
    }

    async function json(response) {
        const text = await response.text();
        const contentType = (response.headers.get('content-type') || '').toLowerCase();
        let data = null;

        if (text) {
            try {
                data = JSON.parse(text);
            } catch (_) {
                const clean = String(text)
                    .replace(/<script[\s\S]*?<\/script>/gi, ' ')
                    .replace(/<style[\s\S]*?<\/style>/gi, ' ')
                    .replace(/<[^>]*>/g, ' ')
                    .replace(/\s+/g, ' ')
                    .trim();
                const prefix = response.status ? `HTTP ${response.status}` : 'Request failed';
                // Never expose a JSON.parse "Unexpected token" error to the user.
                // ASP.NET can return plain-text exception output when endpoint
                // selection fails. Surface that response as the real API error.
                throw new Error(`${prefix}: ${clean || `Server returned ${contentType || 'non-JSON'} content.`}`);
            }
        } else {
            data = {};
        }

        if (!response.ok) {
            const message = prop(data, 'message', 'Message') || `Request failed (${response.status}).`;
            const detail = prop(data, 'detail', 'Detail');
            throw new Error(detail ? `${message} ${detail}` : message);
        }
        return data;
    }

    async function load() {
        // IMPORTANT: default page load uses the same unfiltered API contract as
        // the legacy quotation page. This avoids depending on a separate GET
        // endpoint and guarantees the default grid is populated.
        const payload = {
            ProductId: state.productId,
            LocationId: Number(state.locationId || 0),
            CombineFilters: false,
            ByMonth: false,
            Month: 0,
            Year: new Date().getFullYear(),
            ByName: false,
            Name: '',
            ByDate: false,
            GenerateDate: '',
            StartRow: state.startRow,
            EndRow: state.endRow
        };

        try {
            const data = await json(await fetch('/api/iar-quotation-list/search', {
                method: 'POST',
                // headers: { 'Content-Type': 'application/json', 'Accept': 'application/json', ...headers },
                headers: getIarAuthHeaders({
                    'Content-Type': 'application/json',
                    'Accept': 'application/json'
                }),
                body: JSON.stringify(payload),
                cache: 'no-store'
            }));
            render(data);
        } catch (postError) {
            // Fallback for deployments where the GET endpoint is still exposed.
            const u = `/api/iar-quotations?productId=${encodeURIComponent(state.productId)}&locationId=${encodeURIComponent(state.locationId)}&startRow=${encodeURIComponent(state.startRow)}&endRow=${encodeURIComponent(state.endRow)}`;
            try {
                const data = await json(await fetch(u, {
                    // headers: { 'Accept': 'application/json', ...headers },
                    headers: getIarAuthHeaders({
                        'Content-Type': 'application/json'
                    }),
                    cache: 'no-store'
                }));
                render(data);
            } catch (getError) {
                throw new Error(getError.message || postError.message || 'Unable to load quotations.');
            }
        }
    }

    async function search() {
        const payload = {
            ProductId: state.productId,
            LocationId: Number(document.getElementById('LocationId').value || 0),
            CombineFilters: document.getElementById('CombineFilters').checked,
            ByMonth: document.getElementById('ByMonth').checked,
            Month: Number(document.getElementById('Month').value || 0),
            Year: Number(document.getElementById('Year').value || 0),
            ByName: document.getElementById('ByName').checked,
            Name: document.getElementById('Name').value.trim(),
            ByDate: document.getElementById('ByDate').checked,
            GenerateDate: document.getElementById('GenerateDate').value.trim(),
            StartRow: 1,
            EndRow: 50
        };

        state.locationId = payload.LocationId;
        const data = await json(await fetch('/api/iar-quotation-list/search', {
            method: 'POST',
            // headers: { 'Content-Type': 'application/json', ...headers },
            headers: getIarAuthHeaders({
                'Content-Type': 'application/json'
            }),
            body: JSON.stringify(payload),
            cache: 'no-store'
        }));
        render(data);
    }

    document.getElementById('btnSearch').onclick = () => search().catch(e => setMessage(e.message));
    ['ByMonth', 'ByName', 'ByDate'].forEach((id, i) => { const el = document.getElementById(id); const box = document.getElementById(['monthFilterBox', 'nameFilterBox', 'dateFilterBox'][i]); const sync = () => box && box.classList.toggle('selected', el.checked); el.addEventListener('change', sync); sync(); });
    document.getElementById('CombineFilters').addEventListener('change', () => { ['monthFilterBox', 'nameFilterBox', 'dateFilterBox'].forEach(id => document.getElementById(id)?.classList.toggle('selected', document.getElementById('CombineFilters').checked)); });
    document.getElementById('btnAll').onclick = () => {
        state.startRow = 1;
        state.endRow = 50;
        document.getElementById('CombineFilters').checked = false;
        document.getElementById('ByMonth').checked = false;
        document.getElementById('ByName').checked = false;
        document.getElementById('ByDate').checked = false;
        document.getElementById('Name').value = '';
        document.getElementById('GenerateDate').value = '';
        document.getElementById('Month').value = '0';
        load().catch(e => setMessage(e.message));
    };
    document.getElementById('btnNew').onclick = () => location.href = `/IAR/PremiumCalc.html?productId=${encodeURIComponent(state.productId)}`;
    document.getElementById('LocationId').onchange = () => {
        state.locationId = Number(document.getElementById('LocationId').value || 0);
        state.startRow = 1;
        state.endRow = 50;
        load().catch(e => setMessage(e.message));
    };
    // document.getElementById('pageSelect').onchange = e => {
    //     const p = String(e.target.value || '').split('-');
    //     state.startRow = Number(p[0]) || 1;
    //     state.endRow = Number(p[1]) || 50;
    //     load().catch(err => setMessage(err.message));
    // };


    document.getElementById('pageTabs').onclick = e => {
        const button = e.target.closest('[data-page-index]');
        if (!button || button.disabled) return;

        const pages = arr(model, 'Pages', 'pages');
        const index = Number(button.dataset.pageIndex);

        if (index < 0 || index >= pages.length) return;

        const range = String(
            prop(pages[index], 'Value', 'value') || ''
        ).split('-');

        state.startRow = Number(range[0]) || 1;
        state.endRow = Number(range[1]) || 50;

        load().catch(err => setMessage(err.message));
    };


    document.getElementById('quotationBody').onclick = async e => {
        const edit = e.target.closest('[data-edit-quote]');
        const slip = e.target.closest('[data-slip-quote]');
        const clone = e.target.closest('[data-clone-quote]');
        const action = edit || slip || clone;
        if (action) {
            e.preventDefault();
            const quoteId = Number(action.dataset.editQuote || action.dataset.slipQuote || action.dataset.cloneQuote || 0);
            let quotationId = Number(action.dataset.editQuotation || action.dataset.slipQuotation || action.dataset.cloneQuotation || 0);
            if (!quoteId) {
                setMessage('Invalid quotation ID.');
                return;
            }
            try {
                if (!quotationId) {
                    const resolved = await json(await fetch(`/api/iar-quotations/${encodeURIComponent(quoteId)}`, { headers: getIarAuthHeaders(), cache: 'no-store' }));
                    quotationId = Number(prop(resolved, 'quotationId', 'QuotationId') || 0);
                }
                if (!quotationId) throw new Error('Quotation detail ID was not found for this quotation.');
                const target = clone
                    ? `/IAR/PremiumCalc.html?quoteId=${encodeURIComponent(quoteId)}&quotationId=${encodeURIComponent(quotationId)}&productId=${encodeURIComponent(state.productId)}&clone=1`
                    : edit
                        ? `/IAR/PremiumCalc.html?quoteId=${encodeURIComponent(quoteId)}&quotationId=${encodeURIComponent(quotationId)}&productId=${encodeURIComponent(state.productId)}`
                        : `/IAR/GenerateSlip.html?quoteId=${encodeURIComponent(quoteId)}&quotationId=${encodeURIComponent(quotationId)}&productId=${encodeURIComponent(state.productId)}`;
                location.href = target;
            } catch (err) {
                setMessage(err.message || 'Unable to open quotation.');
            }
            return;
        }
        const b = e.target.closest('[data-delete]');
        if (!b) return;
        const quoteId = Number(b.dataset.delete || 0);
        if (!quoteId) {
            setMessage('Invalid quotation ID.');
            return;
        }
        if (!confirm('Delete this quotation? This cannot be undone.')) return;
        try {
            const data = await json(await fetch('/api/iar-quotations/' + encodeURIComponent(quoteId), {
                method: 'DELETE', headers: getIarAuthHeaders(), cache: 'no-store'
            }));
            setMessage(prop(data, 'message', 'Message') || 'Quotation deleted successfully.', true);
            await load();
        } catch (err) {
            setMessage(err.message);
        }
    };

    load().catch(e => setMessage(e.message));


})();