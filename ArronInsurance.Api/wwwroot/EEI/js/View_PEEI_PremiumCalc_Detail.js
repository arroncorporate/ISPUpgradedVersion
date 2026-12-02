/* View_PEEI_PremiumCalc_Detail.html - quotation list: search / edit / slip / delete. */
var ROWS = [];
function byId(id) { return document.getElementById(id); }
function setAlert(id, msg) { byId(id).textContent = msg || ''; }

document.addEventListener('DOMContentLoaded', function () {
    //if (!PEEI.requireLogin()) return;
    fillMonths(); fillYears();
    byId('btnNewQuote').onclick = function () { location.href = PEEI_CFG.pages.master + '?Info=' + PEEI.productId(); };
    byId('btnSearch').onclick = search;
    byId('btnAll').onclick = resetAll;
    loadAll();
});

function fillMonths() {
    var names = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];
    byId('ddlMonth').innerHTML = '<option value="0">Select</option>' +
        names.map(function (n, i) { return '<option value="' + (i + 1) + '">' + n + '</option>'; }).join('');
}

function fillYears() {
    var h = '';
    for (var y = new Date().getFullYear(); y >= 2020; y--) h += '<option value="' + y + '">' + y + '</option>';
    byId('ddlYear').innerHTML = h;
}

async function loadAll() {
    try { ROWS = await PEEI.get('/quotations'); bind(ROWS); }
    catch (e) { setAlert('lblError', e.message); }
}

function bind(rows) {
    byId('grdQuotes').style.display = rows.length ? '' : 'none';
    byId('pnlEmpty').style.display = rows.length ? 'none' : '';
    byId('lblCount').textContent = rows.length + (rows.length === 1 ? ' Quotation' : ' Quotations');
    byId('grdBody').innerHTML = rows.map(rowHtml).join('');
}

// ── formatting helpers (ports of FormatInsuredNames / GetInitials / date formats) ──
function pad(n) { return (n < 10 ? '0' : '') + n; }
function fmtDate(v) { if (!v) return ''; var d = new Date(v); return pad(d.getDate()) + '/' + pad(d.getMonth() + 1) + '/' + d.getFullYear(); }
function fmtTime(v) { if (!v) return ''; var d = new Date(v); return pad(d.getHours()) + ':' + pad(d.getMinutes()); }

function insuredNames(raw) {
    var parts = String(raw || '').split(',').map(function (p) { return p.trim(); }).filter(Boolean), list = [];
    parts.forEach(function (p) {                      // a "(...)" fragment belongs to the previous entity
        if (p.charAt(0) === '(' && list.length) list[list.length - 1] += ', ' + p; else list.push(p);
    });
    return list.map(function (n) { return '<div class="cgl-insured-item">' + PEEI.esc(n) + '</div>'; }).join('');
}

function initials(name) {
    var p = String(name || '').trim().split(/\s+/).filter(Boolean);
    if (!p.length) return '?';
    return (p.length === 1 ? p[0][0] : p[0][0] + p[p.length - 1][0]).toUpperCase();
}

var ICON = {
    edit: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M12 20h9"></path><path d="M16.5 3.5a2.121 2.121 0 0 1 3 3L7 19l-4 1 1-4Z"></path></svg>',
    slip: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z"></path><polyline points="14 2 14 8 20 8"></polyline><line x1="16" y1="13" x2="8" y2="13"></line><line x1="16" y1="17" x2="8" y2="17"></line></svg>',
    clone: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="9" y="9" width="13" height="13" rx="2"></rect><path d="M5 15H4a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h9a2 2 0 0 1 2 2v1"></path></svg>',
    del: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="3 6 5 6 21 6"></polyline><path d="M19 6l-1 14a2 2 0 0 1-2 2H8a2 2 0 0 1-2-2L5 6"></path><path d="M10 11v6"></path><path d="M14 11v6"></path><path d="M9 6V4a1 1 0 0 1 1-1h4a1 1 0 0 1 1 1v2"></path></svg>'
};

function rowHtml(r, i) {
    var e = PEEI.esc;
    return '<tr class="' + (i % 2 ? 'cgl-grid-alt-row' : '') + '">' +
        '<td>' + (i + 1) + '</td>' +
        '<td>' + e(r.quoteNumber || r.QuoteNumber || '') + '</td>' +   // blank when there is no quote number
        '<td>' + fmtDate(r.createdDate) + '</td>' +
        '<td>' + fmtDate(r.inceptionDate) + '</td>' +
        '<td>' + fmtTime(r.createdDate) + '</td>' +
        '<td><div class="cgl-insured-list">' + insuredNames(r.insuredName) + '</div></td>' +
        '<td>' + Math.round(r.payablePremium || 0).toLocaleString('en-IN') + '</td>' +
        '<td><div class="cgl-created-by"><span class="cgl-avatar">' + e(initials(r.createdByName)) + '</span><span>' + e(r.createdByName) + '</span></div></td>' +
        '<td><span class="cgl-badge ' + (r.slipGenerated ? 'cgl-status-ok">Generated' : 'cgl-status-pending">Pending') + '</span></td>' +
        '<td><span class="cgl-badge cgl-status-pending">Pending</span></td>' +
        '<td><div class="cgl-actions">' +
        '<a href="#" class="cgl-icon-btn edit" title="Edit Quotation" onclick="return openQuote(' + r.quoteId + ',\'edit\')">' + ICON.edit + '</a>' +
        '<a href="#" class="cgl-icon-btn slip" title="Generate Slip" onclick="return openQuote(' + r.quoteId + ',\'slip\')">' + ICON.slip + '</a>' +
        '<a href="#" class="cgl-icon-btn clone" title="Clone Quotation" onclick="return openQuote(' + r.quoteId + ',\'clone\')">' + ICON.clone + '</a>' +
        '<a href="#" class="cgl-icon-btn delete" title="Delete Quotation" onclick="return deleteQuote(' + r.quoteId + ')">' + ICON.del + '</a>' +
        '</div></td></tr>';
}

// ── search (same rules as btnSearch_Click) ──
function normalize(t) { return String(t || '').replace(/\u00A0/g, ' '); }

function parseDate(t) {
    var m = /^(\d{2})\/(\d{2})\/(\d{4})$/.exec((t || '').trim());
    if (!m) return null;
    var d = new Date(+m[3], +m[2] - 1, +m[1]);
    return d.getDate() === +m[1] && d.getMonth() === +m[2] - 1 ? d : null;
}

function search() {
    setAlert('lblError', ''); setAlert('lblMsg', '');
    var combine = byId('chkCombine').checked;
    var useMonth = combine || byId('rbMonth').checked, useName = combine || byId('rbName').checked, useDate = combine || byId('rbDate').checked;
    if (!useMonth && !useName && !useDate) { setAlert('lblError', 'Please select a filter option to search.'); return; }

    var rows = ROWS.slice();
    if (useMonth) {
        if (byId('ddlMonth').value === '0') { setAlert('lblError', 'Please select a month.'); return; }
        var mo = +byId('ddlMonth').value, yr = +byId('ddlYear').value;
        rows = rows.filter(function (x) { var d = new Date(x.createdDate); return d.getMonth() + 1 === mo && d.getFullYear() === yr; });
    }
    if (useName) {
        var name = normalize(byId('txtName').value.trim()).toLowerCase();
        if (!name) { setAlert('lblError', 'Please enter a name to search.'); return; }
        rows = rows.filter(function (x) { return normalize(x.insuredName).toLowerCase().indexOf(name) >= 0; });
    }
    if (useDate) {
        var dt = parseDate(byId('txtDate').value);
        if (!dt) { setAlert('lblError', 'Please enter a valid date (dd/mm/yyyy).'); return; }
        rows = rows.filter(function (x) { return fmtDate(x.createdDate) === fmtDate(dt); });
    }
    bind(rows);
}

function resetAll() {
    setAlert('lblError', ''); setAlert('lblMsg', '');
    ['chkCombine', 'rbMonth', 'rbName', 'rbDate'].forEach(function (id) { byId(id).checked = false; });
    byId('ddlMonth').value = '0'; byId('txtName').value = ''; byId('txtDate').value = '';
    bind(ROWS);
}

// ── row actions ──
async function openQuote(quoteId, mode) {
    setAlert('lblError', '');
    try {
        var r = await PEEI.get('/quotation-id?quoteId=' + quoteId);
        if (!r.quotationId) {
            setAlert('lblError', 'This quotation has no saved details yet - open it in Premium Calculation and save first.');
            return false;
        }
        var page = (mode === 'edit' || mode === 'clone') ? PEEI_CFG.pages.master : PEEI_CFG.pages.slip;
        // clone = same master page, but &clone=1 makes it load the values as a NEW quotation
        location.href = page + '?Info=' + PEEI.productId() + '&QuotationID=' + r.quotationId + '&QuoteID=' + quoteId + (mode === 'clone' ? '&clone=1' : '');
    } catch (e) { setAlert('lblError', e.message); }
    return false;
}

async function deleteQuote(quoteId) {
    if (!confirm('Delete this quotation? This cannot be undone.')) return false;
    setAlert('lblError', '');
    try {
        var r = await PEEI.post('/quotation/delete', { id: quoteId });
        setAlert('lblMsg', r.message || 'Quotation deleted successfully.');
        await loadAll();
    } catch (e) { setAlert('lblError', e.message); }
    return false;
}