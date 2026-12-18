/* =============================================================================
   wwwroot/OfficePackage/officepackage-quotation.js
   Quotation list shared by Office Package and Household.
   Same layout, filters, icons, statuses and paging as CPM/cpm-quotation.js.
   ============================================================================= */
(function () {
    'use strict';

    const P = window.Package;
    if (!P) return;
    const { $, esc, num, product, api } = P;
    const PAGE_SIZE = 50;   // same as CPM: paging appears only above 50 rows
    const MONTHS = ['January', 'February', 'March', 'April', 'May', 'June',
        'July', 'August', 'September', 'October', 'November', 'December'];
    let quotes = [];
    let page = 1;
    let filters = null;     // null = everything

    document.querySelectorAll('.pkg-name').forEach(el => {
        el.textContent = el.id || el.closest('.cgl-list-header') ? product.short.toUpperCase() : product.short;
    });

    // ── Icons (CPM) ────────────────────────────────────────────────────────
    const ICON = {
        edit: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M12 20h9"/><path d="M16.5 3.5a2.12 2.12 0 0 1 3 3L8 18l-4 1 1-4Z"/></svg>',
        slip: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M6 2h9l5 5v15H6z"/><path d="M14 2v6h6M9 13h8M9 17h8"/></svg>',
        del: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M3 6h18M8 6V4h8v2M19 6l-1 14H6L5 6M10 10v6M14 10v6"/></svg>'
    };

    // ── Messages (CPM uses SweetAlert2, banner only as a fallback) ─────────
    function alertMsg(id, msg) {
        const el = $(id);
        if (msg && window.Swal) {
            el.textContent = ''; el.hidden = true;
            const ok = id === 'successMessage';
            window.Swal.fire({ icon: ok ? 'success' : 'error', title: ok ? 'Success' : 'Error', text: msg });
            return;
        }
        el.textContent = msg || ''; el.hidden = !msg;
    }
    async function confirmDelete() {
        const text = 'Do you want to delete this quotation?';
        if (!window.Swal) return window.confirm(text);
        return (await window.Swal.fire({
            icon: 'warning', title: 'Are you sure?', text,
            showCancelButton: true, confirmButtonText: 'Yes, delete', cancelButtonText: 'Cancel', confirmButtonColor: '#d91e1e'
        })).isConfirmed;
    }

    // ── Filters ────────────────────────────────────────────────────────────
    const currentYear = new Date().getFullYear();
    MONTHS.forEach((m, i) => $('month').add(new Option(m, String(i + 1))));
    for (let y = currentYear; y >= 2000; y--) $('year').add(new Option(String(y), String(y)));
    $('month').value = '0';
    $('year').value = String(currentYear);
    $('year-footer').textContent = currentYear;

    const boxes = { Month: ['byMonth', 'monthFilterBox'], Name: ['byName', 'nameFilterBox'], Date: ['byDate', 'dateFilterBox'] };

    function syncBoxes() {
        const combine = $('combineFilters').checked;
        Object.values(boxes).forEach(([cb, box]) => $(box).classList.toggle('selected', combine || $(cb).checked));
    }
    function chooseMode(mode) {
        Object.entries(boxes).forEach(([m, [cb]]) => { $(cb).checked = m === mode; });
        syncBoxes();
    }
    const single = mode => { if (!$('combineFilters').checked) chooseMode(mode); };

    Object.entries(boxes).forEach(([mode, [cb]]) =>
        $(cb).addEventListener('change', () => { if ($(cb).checked) chooseMode(mode); else syncBoxes(); }));
    $('combineFilters').addEventListener('change', syncBoxes);
    ['month', 'year'].forEach(id => $(id).addEventListener('change', () => single('Month')));
    $('insuredName').addEventListener('input', () => single('Name'));
    $('generateDate').addEventListener('input', e => {
        single('Date');
        let v = e.target.value.replace(/\D/g, '').slice(0, 8);
        if (v.length > 4) v = v.slice(0, 2) + '/' + v.slice(2, 4) + '/' + v.slice(4);
        else if (v.length > 2) v = v.slice(0, 2) + '/' + v.slice(2);
        e.target.value = v;
    });

    // dd/mm/yyyy -> yyyy-mm-dd, null when it is not a real date
    function isoDate(text) {
        const m = /^(\d{2})\/(\d{2})\/(\d{4})$/.exec(text);
        if (!m) return null;
        const x = new Date(Number(m[3]), m[2] - 1, Number(m[1]));
        return x.getMonth() === m[2] - 1 && x.getDate() === Number(m[1]) ? `${m[3]}-${m[2]}-${m[1]}` : null;
    }

    async function search() {
        alertMsg('errorMessage', '');
        alertMsg('successMessage', '');
        const combine = $('combineFilters').checked;
        const mode = Object.keys(boxes).find(m => $(boxes[m][0]).checked) || '';
        if (!combine && !mode) return alertMsg('errorMessage', 'Please select a filter option to search.');

        const month = Number($('month').value);
        const name = $('insuredName').value.trim();
        const date = isoDate($('generateDate').value.trim());
        if ((combine || mode === 'Month') && !month) return alertMsg('errorMessage', 'Please select a month.');
        if ((combine || mode === 'Name') && !name) return alertMsg('errorMessage', 'Please enter a name to search.');
        if ((combine || mode === 'Date') && !date) return alertMsg('errorMessage', 'Please enter a valid date (dd/mm/yyyy).');

        filters = { matchAll: combine };
        if (combine || mode === 'Month') Object.assign(filters, { month, year: Number($('year').value) });
        if (combine || mode === 'Name') filters.insuredName = name;
        if (combine || mode === 'Date') filters.generateDate = date;
        page = 1;
        await load();
    }

    // ── List ───────────────────────────────────────────────────────────────
    async function load() {
        $('quotesLoading').hidden = false;
        try {
            if (!P.productId) quotes = [];
            else quotes = await api(`/api/package/quotes?${new URLSearchParams({ productId: P.productId, ...(filters || {}) })}`);
        } catch (err) {
            quotes = [];
            alertMsg('errorMessage', err.message || 'Unable to load quotations.');
        } finally {
            $('quotesLoading').hidden = true;
        }
        render();
    }

    const dateText = v => new Date(v).toLocaleDateString('en-GB');
    const timeText = v => new Date(v).toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit', hour12: false });
    const badge = (on, done) => `<span class="cgl-badge ${on ? 'cgl-status-ok' : 'cgl-status-pending'}">${on ? done : 'Pending'}</span>`;
    const button = (cls, action, id, title, icon) =>
        `<button type="button" class="cgl-icon-btn ${cls}" data-action="${action}" data-id="${id}" title="${title}" aria-label="${title}">${icon}</button>`;

    function render() {
        const pages = Math.max(1, Math.ceil(quotes.length / PAGE_SIZE));
        page = Math.min(page, pages);
        const offset = (page - 1) * PAGE_SIZE;

        $('quotesBody').innerHTML = quotes.slice(offset, offset + PAGE_SIZE).map((q, i) => `<tr>
            <td>${offset + i + 1}</td>
            <td>${esc(q.quoteNumber || '-')}</td>
            <td>${dateText(q.createdOn)}</td>
            <td>${timeText(q.createdOn)}</td>
            <td><div class="iar-name">${esc(q.insuredName)}</div></td>
            <td style="text-align:right">${num(q.premiumPayable).toLocaleString('en-IN')}</td>
            <td>${esc(q.createdBy)}</td>
            <td>${badge(q.slipGenerated, 'Generated')}</td>
            <td>${badge(q.placementGenerated, 'Transferred')}</td>
            <td><div class="cgl-actions">
                ${button('edit', 'edit', q.quoteId, 'View Quotation', ICON.edit)}
                ${button('slip', 'slip', q.quoteId, 'Generate Slip', ICON.slip)}
                ${button('delete', 'delete', q.quoteId, 'Delete quotation', ICON.del)}
            </div></td>
        </tr>`).join('');

        $('countBadge').textContent = `${quotes.length.toLocaleString('en-IN')} ${quotes.length === 1 ? 'Quotation' : 'Quotations'}`;
        $('quotesTableWrap').hidden = !quotes.length;
        $('emptyState').hidden = quotes.length > 0;
        $('paginationBar').hidden = pages <= 1;
        $('pageInfo').textContent = `Page ${page} of ${pages}`;
        $('prevPage').disabled = page <= 1;
        $('nextPage').disabled = page >= pages;
    }

    // ── Row actions ────────────────────────────────────────────────────────
    $('quotesBody').addEventListener('click', async e => {
        const b = e.target.closest('button[data-action]');
        if (!b) return;
        const quote = quotes.find(q => q.quoteId === Number(b.dataset.id));
        if (!quote) return;
        const target = { quoteId: quote.quoteId, quotationId: quote.latestQuotationId };

        if (b.dataset.action === 'edit') location.href = P.page('premium-calc', target);
        else if (b.dataset.action === 'slip') location.href = P.page('generate-slip', target);
        else if (await confirmDelete()) {
            try {
                await api(`/api/package/quotes/${quote.quoteId}`, { method: 'DELETE' });
                await load();
                alertMsg('successMessage', 'Quotation deleted successfully.');
            } catch (err) {
                alertMsg('errorMessage', err.message || 'Delete failed.');
            }
        }
    });

    $('searchQuotes').addEventListener('click', search);
    $('resetSearch').addEventListener('click', () => {
        Object.values(boxes).forEach(([cb]) => { $(cb).checked = false; });
        $('combineFilters').checked = false;
        syncBoxes();
        $('month').value = '0';
        $('year').value = String(currentYear);
        $('insuredName').value = $('generateDate').value = '';
        alertMsg('errorMessage', '');
        alertMsg('successMessage', '');
        filters = null;
        page = 1;
        load();
    });
    $('prevPage').addEventListener('click', () => { if (page > 1) { page--; render(); } });
    $('nextPage').addEventListener('click', () => { page++; render(); });
    $('newQuote').addEventListener('click', () => { location.href = P.page('premium-calc'); });

    load();
})();
