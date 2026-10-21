// IAR quotation list: quote/quotation ID enrichment fix 2026-10-08
(function () {
    'use strict';

    const qs = new URLSearchParams(location.search);
    const loginId = Number(sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || 0);
    const loginType = Number(sessionStorage.getItem('loginType') || sessionStorage.getItem('TempLoginType') || 0);
    const sessionLocationId = Number(sessionStorage.getItem('LocationID') || sessionStorage.getItem('TempLocation') || 0);
    const headers = {};
    if (loginId > 0) headers['X-Login-Id'] = String(loginId);
    if (loginType > 0) headers['X-Login-Type'] = String(loginType);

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
        e.className = ok ? 'iar-success' : 'iar-alert';
        e.textContent = msg || '';
        e.style.display = msg ? 'block' : 'none';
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
            const placement = prop(x, 'ps_Cdate', 'ps_cdate', 'PlacementDate', 'placementDate');

            const editHref = qid > 0 && quotationId > 0
                ? `/IAR/PremiumCalc.html?quoteId=${encodeURIComponent(qid)}&quotationId=${encodeURIComponent(quotationId)}&productId=${encodeURIComponent(state.productId)}`
                : `#`;
            const slipHref = qid > 0 && quotationId > 0
                ? `/GenerateSlip/Index.html?quoteId=${encodeURIComponent(qid)}&quotationId=${encodeURIComponent(quotationId)}&productId=${encodeURIComponent(state.productId)}`
                : `#`;

            return `<tr>
                <td>${esc(rowNo)}</td>
                <td>${date(generated)}</td>
                <td>${date(placement)}</td>
                <td>${placement ? new Date(placement).toLocaleTimeString('en-IN', { hour: '2-digit', minute: '2-digit', hour12: false }) : '-'}</td>
                <td><div class="iar-name">${esc(insured)}</div></td>
                <td>${esc(occupancy)}</td>
                <td style="text-align:right">${n(premium).toLocaleString('en-IN')}</td>
                <td>${esc(createdBy)}</td>
                <td><span class="iar-badge ${ok ? 'iar-ok' : 'iar-pending'}">${ok ? 'Generated' : 'Pending'}</span></td>
                <td><span class="iar-badge ${tr ? 'iar-ok' : 'iar-pending'}">${tr ? 'Transferred' : 'Pending'}</span></td>
                <td>
                    <div class="iar-actions">
                        <a class="iar-icon-btn edit" href="${editHref}" data-edit-quote="${esc(qid)}" data-edit-quotation="${esc(quotationId)}" title="Edit quotation">✎</a>
                        <a class="iar-icon-btn slip" href="${slipHref}" data-slip-quote="${esc(qid)}" data-slip-quotation="${esc(quotationId)}" title="Generate Slip">▣</a>
                        <button type="button" class="iar-icon-btn delete" data-delete="${esc(qid)}" title="Delete quotation">×</button>
                    </div>
                </td>
            </tr>`;
        }).join('') : '<tr><td colspan="11" style="text-align:center;padding:24px">No quotations found.</td></tr>';

        const pages = arr(model, 'Pages', 'pages');
        const ps = document.getElementById('pageSelect');
        ps.innerHTML = pages.map(x =>
            `<option value="${esc(prop(x, 'Value', 'value'))}">${esc(prop(x, 'Text', 'text'))}</option>`
        ).join('');
        if (!pages.length) ps.innerHTML = `<option value="${state.startRow}-${state.endRow}">${state.startRow}-${state.endRow}</option>`;

        const selectedPage = prop(model, 'SelectedPage', 'selectedPage');
        if (selectedPage) ps.value = selectedPage;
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
                headers: { 'Content-Type': 'application/json', 'Accept': 'application/json', ...headers },
                body: JSON.stringify(payload),
                cache: 'no-store'
            }));
            render(data);
        } catch (postError) {
            // Fallback for deployments where the GET endpoint is still exposed.
            const u = `/api/iar-quotations?productId=${encodeURIComponent(state.productId)}&locationId=${encodeURIComponent(state.locationId)}&startRow=${encodeURIComponent(state.startRow)}&endRow=${encodeURIComponent(state.endRow)}`;
            try {
                const data = await json(await fetch(u, {
                    headers: { 'Accept': 'application/json', ...headers },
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
            headers: { 'Content-Type': 'application/json', ...headers },
            body: JSON.stringify(payload),
            cache: 'no-store'
        }));
        render(data);
    }

    document.getElementById('btnSearch').onclick = () => search().catch(e => setMessage(e.message));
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
    document.getElementById('pageSelect').onchange = e => {
        const p = String(e.target.value || '').split('-');
        state.startRow = Number(p[0]) || 1;
        state.endRow = Number(p[1]) || 50;
        load().catch(err => setMessage(err.message));
    };

    document.getElementById('quotationBody').onclick = async e => {
        const edit = e.target.closest('[data-edit-quote]');
        const slip = e.target.closest('[data-slip-quote]');
        const action = edit || slip;
        if (action) {
            e.preventDefault();
            const quoteId = Number(action.dataset.editQuote || action.dataset.slipQuote || 0);
            let quotationId = Number(action.dataset.editQuotation || action.dataset.slipQuotation || 0);
            if (!quoteId) {
                setMessage('Invalid quotation ID.');
                return;
            }
            try {
                if (!quotationId) {
                    const resolved = await json(await fetch(`/api/iar-quotations/${encodeURIComponent(quoteId)}`, { headers, cache: 'no-store' }));
                    quotationId = Number(prop(resolved, 'quotationId', 'QuotationId') || 0);
                }
                if (!quotationId) throw new Error('Quotation detail ID was not found for this quotation.');
                const target = edit
                    ? `/IAR/PremiumCalc.html?quoteId=${encodeURIComponent(quoteId)}&quotationId=${encodeURIComponent(quotationId)}&productId=${encodeURIComponent(state.productId)}`
                    : `/GenerateSlip/Index.html?quoteId=${encodeURIComponent(quoteId)}&quotationId=${encodeURIComponent(quotationId)}&productId=${encodeURIComponent(state.productId)}`;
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
                method: 'DELETE', headers, cache: 'no-store'
            }));
            setMessage(prop(data, 'message', 'Message') || 'Quotation deleted successfully.', true);
            await load();
        } catch (err) {
            setMessage(err.message);
        }
    };

    load().catch(e => setMessage(e.message));
})();
