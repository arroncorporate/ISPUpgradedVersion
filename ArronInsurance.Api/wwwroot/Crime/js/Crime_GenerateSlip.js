/* Crime_GenerateSlip.html - loads the slip from GET /api/crime/slip and fills the page.
   Export (Excel / Word / PDF), Send to Insured, Send Mail (Microsoft 365) and Print work exactly like the PEEI slip.
   No premium, claims, add-on or clause sections (not part of the Crime RFQ). */
var SLIP = { quoteId: 0, quotationId: 0, data: null };

// ── accordion toggle ──
function toggle(id) {
    var section = document.getElementById(id);
    if (!section) { return; }
    var arrow = document.getElementById(id + 'Arrow');
    if (section.classList.contains('collapsed')) {
        section.classList.remove('collapsed');
        section.classList.add('expanded');
        if (arrow) { arrow.innerHTML = '&#x2303;'; }
    } else {
        section.classList.remove('expanded');
        section.classList.add('collapsed');
        if (arrow) { arrow.innerHTML = '&#x2304;'; }
    }
}

function byId(id) { return document.getElementById(id); }
function setText(id, v) { var el = byId(id); if (el) { el.textContent = v || ''; } }
function setHtml(id, v) { var el = byId(id); if (el) { el.innerHTML = v || ''; } }
function multiline(v) { return CRIME.esc(v).replace(/\r?\n/g, '<br />'); }
function showError(msg) { byId('lblError').textContent = msg || ''; }

document.addEventListener('DOMContentLoaded', function () {
    ensureConnectMicrosoft365Button();
    SLIP.quoteId = parseInt(CRIME.param('quoteId'), 10) || 0;
    SLIP.quotationId = parseInt(CRIME.param('quotationId'), 10) || 0;
    if (!SLIP.quoteId || !SLIP.quotationId) { showError('Quote id / quotation id is missing in the URL.'); return; }

    loadSlip().then(function () {
        if (CRIME.param('print') === '1') { printSlip(true); }
    });
});

async function loadSlip() {
    try {
        var s = await CRIME.get('/slip?quoteId=' + SLIP.quoteId + '&quotationId=' + SLIP.quotationId, true);
        SLIP.data = s;
        renderSlip(s);
    } catch (e) {
        showError('Error loading slip: ' + e.message);
    }
}

function renderSlip(s) {
    var e = CRIME.esc;

    // 1. RFQ - Crime : rows are written exactly like the Excel sheet "RFQ-CRIME"
    //    (Insured Name / Business Description / Address / Territory are location wise rows)
    var locs = s.locations || [];
    function perLocation(pick) {
        var items = [];
        locs.forEach(function (l, i) {
            var t = String(pick(l) || '').replace(/\r\n?/g, '\n').trim();
            if (t) { items.push({ no: l.srNo > 0 ? l.srNo : i + 1, text: t }); }
        });
        if (!items.length) { return ''; }
        return locs.length === 1 ? items[0].text
            : items.map(function (x) { return 'Location ' + x.no + ': ' + x.text; }).join('\n');
    }
    var rfqRows = [
        ['Quote Number', s.quoteNumber],
        ['Insured Name', perLocation(function (l) { return l.insuredName; }) || s.insuredName],
        ['Policy Type', s.policyType],
        ['Business Description', perLocation(function (l) { return l.businessDescription; })],
        ['Address', perLocation(function (l) { return l.address; })],
        ['Policy Period', s.policyPeriod],
        ['Territory', perLocation(function (l) { return l.territory; })]
    ];
    byId('rptRfq').innerHTML = rfqRows.map(function (r, i) {
        return '<div class="rfq"><b>' + (i + 1) + '</b><strong>' + e(r[0]) + '</strong><span>' + multiline(r[1]) + '</span></div>';
    }).join('');

    // 4. Coverage - shown like the PEEI "Clauses" section (2 column grid)
    var coverage = (s.coverage || []).filter(function (c) { return c && c.text; });
    byId('pnlCoverage').style.display = coverage.length ? '' : 'none';
    byId('rptCoverage').innerHTML = coverage.map(function (c) { return '<div class="clause-item">' + e(c.text) + '</div>'; }).join('');

    // 2. Annexure A - location wise RFQ details
    byId('rptLocations').innerHTML = locs.map(function (l, i) {
        return '<tr><td class="center">' + (l.srNo || i + 1) + '</td>' +
            '<td class="company-name">' + e(l.insuredName) + '</td>' +
            '<td class="center">' + e(l.limitOfIndemnity) + '</td></tr>';
    }).join('');

    // 2. Annexure A (continued) - annexure rows + note of every location, shown inside the same section
    var withExtra = locs.filter(function (l) { return (l.annexure && l.annexure.length) || l.note; });
    byId('pnlAnnexureB').style.display = withExtra.length ? '' : 'none';
    byId('rptAnnexureB').innerHTML = withExtra.map(function (l) {
        var rows = (l.annexure || []).map(function (r, i) {
            return '<tr><td class="center">' + (r.srNo || i + 1) + '</td><td>' + multiline(r.description) + '</td><td>' + multiline(r.remarks) + '</td></tr>';
        }).join('');
        return '<div class="loc-card"><h4>Location ' + e(l.srNo) + ' - ' + e(l.insuredName) + '</h4>' +
            (rows ? '<div class="table-wrap"><table class="annexure-table"><colgroup><col style="width:6%"><col style="width:54%"><col style="width:40%"></colgroup><thead><tr><th>Sr. No.</th><th>Description</th><th>Remarks</th></tr></thead><tbody>' + rows + '</tbody></table></div>' : '') +
            (l.note ? '<div class="loc-note"><b>Note:</b> ' + multiline(l.note) + '</div>' : '') + '</div>';
    }).join('');

    // 4. Notes (quotation level)
    var notes = s.notes || [];
    byId('pnlNotes').style.display = notes.length ? '' : 'none';
    byId('rptNotes').innerHTML = notes.map(function (t) { return '<div class="note-item">&#8226; ' + e(t) + '</div>'; }).join('');
}

// ── Back / Print ──
function goBack() {
    location.href = CRIME_CFG.pages.master + '?Info=' + encodeURIComponent(CRIME.productId()) +
        '&QuotationID=' + SLIP.quotationId + '&QuoteID=' + SLIP.quoteId;
}

function printSlip(fromUrl) {
    document.querySelectorAll('.section').forEach(function (s) { s.classList.remove('collapsed'); });
    window.onafterprint = function () {
        try { history.replaceState(null, '', location.href.replace(/([?&])print=1(&|$)/, '$1').replace(/[?&]$/, '')); } catch (x) { }
    };
    setTimeout(function () { window.print(); }, 250);
}

// ── Excel / Word / PDF download ──
async function exportFile(type) {
    showError('');
    try {
        var res = await CRIME.raw('POST', '/slip/' + type, { quoteId: SLIP.quoteId, quotationId: SLIP.quotationId });
        if (!res.ok) {
            var j = null; try { j = await res.json(); } catch (x) { }
            throw new Error((j && j.message) || ('Request failed (' + res.status + ')'));
        }
        var ext = { excel: 'xlsx', word: 'docx', pdf: 'pdf' }[type];
        var a = document.createElement('a');
        a.href = URL.createObjectURL(await res.blob());
        a.download = 'Crime_GenerateSlip_' + ((SLIP.data && SLIP.data.quoteNumber) || SLIP.quoteId) + '.' + ext;
        document.body.appendChild(a); a.click(); a.remove();
    } catch (e) { showError(e.message); }
}

// ===================== Send to Insured (common popup) =====================
/* ============================================================================
   QI_SendToInsured.js   -  COMMON "Send to Insured" popup (reuse on every quotation page)
   Place in:  Common/QI_SendToInsured.js
   The page supplies a small config object (see QI_SendToInsured.open below):
     apiBase       '/api/qi'                       common backend route
     recipientsUrl '/api/crime/email-recipients'    the page's own e-mail / group search
     headers       function () { return CRIME.headers(); }
     context       function () { return { productId, quoteId, quotationId, quoteNumber, quotationTitle }; }
     onSaved       optional callback(result)
   The popup builds itself - no HTML / CSS has to be added to the page.
   ========================================================================== */
(function (w, d) {
    'use strict';
    if (w.QI_SendToInsured) { return; }   // this file may be loaded twice by the page - run only once

    var EMAIL_RE = /^[^\s@,;]+@[^\s@,;]+\.[^\s@,;]+$/;
    var MAX_EMAILS = 20;
    var S = { cfg: null, emails: [], timer: null, ctrl: null, built: false, busy: false, cache: {} };

    function $(id) { return d.getElementById(id); }

    // ------------------------------------------------------------------ styles
    function addStyle() {
        if ($('qiStyle')) { return; }
        var st = d.createElement('style');
        st.id = 'qiStyle';
        st.textContent =
            '.qi-insured-btn{color:#0b7285!important;border:1px solid #0b7285!important}' +
            '.qi-insured-btn:hover{background:#e3f6f9!important}' +
            '#qiOverlay{display:none;position:fixed;inset:0;background:rgba(0,0,0,.55);z-index:100010}' +
            '#qiPopup{display:none;position:fixed;top:50%;left:50%;transform:translate(-50%,-50%);width:600px;max-width:96vw;max-height:94vh;' +
            'overflow:auto;background:#fff;border-radius:10px;box-shadow:0 12px 32px rgba(0,0,0,.3);z-index:100011;font-family:Arial,sans-serif;box-sizing:border-box}' +
            '#qiPopup *{box-sizing:border-box}' +
            '#qiPopup .qi-head{background:linear-gradient(90deg,#0637b8,#0639c8);color:#fff;padding:16px 20px;border-radius:10px 10px 0 0;display:flex;justify-content:space-between;align-items:center}' +
            '#qiPopup .qi-head b{font-size:18px}' +
            '#qiPopup .qi-close{cursor:pointer;font-size:22px;line-height:1}' +
            '#qiPopup .qi-body{padding:20px 24px}' +
            '#qiPopup .qi-label{font-weight:bold;color:#444;font-size:13px;margin-bottom:6px}' +
            '#qiPopup .qi-box{position:relative;border:1px solid #ccc;border-radius:6px;padding:6px;min-height:84px;display:flex;flex-wrap:wrap;gap:6px;align-content:flex-start;cursor:text}' +
            '#qiPopup .qi-box:focus-within{border-color:#0638bd;box-shadow:0 0 0 2px rgba(6,56,189,.15)}' +
            '#qiPopup .qi-chip{display:inline-flex;align-items:center;background:#eaf0fb;color:#0638bd;border:1px solid #c8d8f0;border-radius:14px;padding:3px 6px 3px 10px;font-size:13px;max-width:100%}' +
            '#qiPopup .qi-chip span{overflow:hidden;text-overflow:ellipsis;white-space:nowrap}' +
            '#qiPopup .qi-chip a{margin-left:6px;cursor:pointer;color:#b00020;font-weight:bold;text-decoration:none;padding:0 4px}' +
            '#qiPopup .qi-input{flex:1;min-width:200px;border:0;outline:none;font-size:14px;padding:6px 4px;background:transparent}' +
            '#qiPopup .qi-suggest{position:absolute;left:0;right:0;top:100%;z-index:5;max-height:220px;overflow-y:auto;background:#fff;border:1px solid #c5cfdd;border-radius:6px;box-shadow:0 6px 18px rgba(0,0,0,.18);margin-top:2px;display:none}' +
            '#qiPopup .qi-sug{display:block;width:100%;text-align:left;border:0;border-bottom:1px solid #eef1f6;background:#fff;padding:8px 12px;cursor:pointer;font:inherit;font-size:13px;color:#111}' +
            '#qiPopup .qi-sug:last-child{border-bottom:0}' +
            '#qiPopup .qi-sug:hover,#qiPopup .qi-sug:focus{background:#eef4ff;outline:none}' +
            '#qiPopup .qi-sug strong{display:block;font-weight:600}' +
            '#qiPopup .qi-sug small{display:block;color:#667085;font-size:12px}' +
            '#qiPopup div.qi-sug{cursor:default;color:#667085}' +
            '#qiPopup .qi-hint{font-size:12px;color:#667085;margin-top:6px;display:flex;justify-content:space-between}' +
            '#qiPopup .qi-error{display:block;margin-top:8px;font-size:13px;color:red;min-height:16px}' +
            '#qiPopup .qi-foot{background:#f5f5f5;border-radius:0 0 10px 10px;padding:14px 22px;text-align:right}' +
            '#qiPopup .qi-save{background:#0638bd;color:#fff;border:0;padding:9px 26px;border-radius:6px;font-weight:bold;cursor:pointer;font-size:14px;margin-right:8px}' +
            '#qiPopup .qi-save:hover{background:#052fa0}#qiPopup .qi-save[disabled]{opacity:.6;cursor:wait}' +
            '#qiPopup .qi-cancel{background:#6c757d;color:#fff;border:0;padding:9px 22px;border-radius:6px;cursor:pointer;font-size:14px}' +
            '@media print{#qiOverlay,#qiPopup{display:none!important}}';
        d.head.appendChild(st);
    }

    // ------------------------------------------------------------------ popup markup
    function build() {
        if (S.built) { return; }
        addStyle();

        var ov = d.createElement('div'); ov.id = 'qiOverlay';
        var pop = d.createElement('div'); pop.id = 'qiPopup';
        pop.setAttribute('role', 'dialog'); pop.setAttribute('aria-modal', 'true');
        pop.innerHTML =
            '<div class="qi-head"><b id="qiTitle">Send to Insured</b><span class="qi-close" id="qiX" title="Close">&times;</span></div>' +
            '<div class="qi-body">' +
            '<div class="qi-label">Insured e-mail addresses *</div>' +
            '<div class="qi-box" id="qiBox"><input type="text" id="qiInput" class="qi-input" autocomplete="off" ' +
            'placeholder="Search name / group or type an e-mail and press Enter" /><div class="qi-suggest" id="qiSuggest" role="listbox"></div></div>' +
            '<div class="qi-hint"><span>Select one or more insured companies. Press Enter, comma or semicolon to add a typed address.</span><span id="qiCount">0 selected</span></div>' +
            '<span class="qi-error" id="qiError"></span>' +
            '</div>' +
            '<div class="qi-foot"><input type="button" class="qi-save" id="qiSave" value="Send to Insured" />' +
            '<input type="button" class="qi-cancel" id="qiCancel" value="Cancel" /></div>';

        d.body.appendChild(ov);
        d.body.appendChild(pop);

        ov.addEventListener('click', close);
        $('qiX').addEventListener('click', close);
        $('qiCancel').addEventListener('click', close);
        $('qiSave').addEventListener('click', save);
        $('qiBox').addEventListener('click', function (e) { if (e.target === $('qiBox')) { $('qiInput').focus(); } });

        var inp = $('qiInput');
        inp.addEventListener('input', onType);
        inp.addEventListener('keydown', onKey);
        inp.addEventListener('paste', function () { setTimeout(commitTyped, 0); });

        d.addEventListener('click', function (e) {
            if (e.target && e.target.closest && !e.target.closest('#qiBox')) { hideSuggest(); }
        });
        d.addEventListener('keydown', function (e) {
            if (e.key === 'Escape' && $('qiPopup') && $('qiPopup').style.display === 'block') {
                if ($('qiSuggest').style.display === 'block') { hideSuggest(); } else { close(); }
            }
        });
        S.built = true;
    }

    // ------------------------------------------------------------------ helpers
    function setError(msg) { $('qiError').textContent = msg || ''; }

    function normalize(v) { return String(v || '').trim().toLowerCase(); }

    // adds addresses (unique, validated) - returns the ones that were rejected
    function addEmails(list) {
        var bad = [];
        (list || []).forEach(function (raw) {
            var e = normalize(raw);
            if (!e) { return; }
            if (!EMAIL_RE.test(e)) { bad.push(raw); return; }
            if (S.emails.indexOf(e) >= 0) { return; }
            if (S.emails.length >= MAX_EMAILS) { bad.push(raw + ' (maximum ' + MAX_EMAILS + ' addresses)'); return; }
            S.emails.push(e);
        });
        renderChips();
        return bad;
    }

    function renderChips() {
        var box = $('qiBox'), input = $('qiInput');
        Array.prototype.slice.call(box.querySelectorAll('.qi-chip')).forEach(function (c) { box.removeChild(c); });
        S.emails.forEach(function (e) {
            var chip = d.createElement('div'); chip.className = 'qi-chip';
            var t = d.createElement('span'); t.textContent = e;
            var x = d.createElement('a'); x.textContent = '\u00D7'; x.title = 'Remove'; x.href = '#';
            x.addEventListener('click', function (ev) {
                ev.preventDefault();
                S.emails = S.emails.filter(function (m) { return m !== e; });
                renderChips();
            });
            chip.appendChild(t); chip.appendChild(x);
            box.insertBefore(chip, input);
        });
        $('qiCount').textContent = S.emails.length + ' selected';
    }

    // typed text -> chips (split by ; , space)
    function commitTyped() {
        var inp = $('qiInput');
        var parts = inp.value.split(/[;,\s]+/).filter(Boolean);
        if (!parts.length) { return; }
        var bad = addEmails(parts);
        inp.value = bad.join('; ');
        setError(bad.length ? 'Not a valid e-mail address: ' + bad.join(', ') : '');
        hideSuggest();
    }

    function onKey(e) {
        var inp = e.currentTarget;
        if (e.key === 'Enter' || e.key === ',' || e.key === ';') {
            e.preventDefault(); commitTyped();
        } else if (e.key === 'Backspace' && !inp.value && S.emails.length) {
            S.emails.pop(); renderChips();
        }
    }

    // ------------------------------------------------------------------ recipient search (page's own endpoint)
    function hideSuggest() { var l = $('qiSuggest'); if (l) { l.style.display = 'none'; l.innerHTML = ''; } }

    function onType() {
        setError('');
        window.clearTimeout(S.timer);
        if (S.ctrl) { S.ctrl.abort(); S.ctrl = null; }
        var term = $('qiInput').value.trim();
        hideSuggest();
        if (term.length < 2 || !S.cfg || !S.cfg.recipientsUrl) { return; }
        var key = term.toLowerCase();
        if (S.cache[key]) { renderSuggest(S.cache[key], term); return; }

        S.timer = window.setTimeout(async function () {
            S.ctrl = new AbortController();
            try {
                var url = S.cfg.recipientsUrl + (S.cfg.recipientsUrl.indexOf('?') >= 0 ? '&' : '?') + 'searchTerm=' + encodeURIComponent(term);
                var res = await fetch(url, { method: 'GET', headers: hdr(false), signal: S.ctrl.signal });
                if (!res.ok) { throw new Error('Search failed (' + res.status + ')'); }
                var rows = await res.json();
                if ($('qiInput').value.trim().toLowerCase() !== key) { return; }   // user kept typing
                S.cache[key] = rows;
                renderSuggest(rows, term);
            } catch (err) {
                if (err && err.name === 'AbortError') { return; }
                suggestMessage('Unable to search e-mail recipients.');
            }
        }, 400);
    }

    function suggestMessage(text) {
        var l = $('qiSuggest'); l.innerHTML = '';
        var m = d.createElement('div'); m.className = 'qi-sug'; m.textContent = text;
        l.appendChild(m); l.style.display = 'block';
    }

    function addSuggestion(list, label, detail, onPick) {
        var b = d.createElement('button'); b.type = 'button'; b.className = 'qi-sug'; b.setAttribute('role', 'option');
        var s = d.createElement('strong'); s.textContent = label; b.appendChild(s);
        if (detail) { var sm = d.createElement('small'); sm.textContent = detail; b.appendChild(sm); }
        b.addEventListener('click', onPick);
        list.appendChild(b);
    }

    function renderSuggest(rows, term) {
        var list = $('qiSuggest'); list.innerHTML = '';
        var t = term.toLowerCase();
        var items = (rows || []).map(function (r) {
            return {
                email: r.emailAddress || r.EmailAddress || '',
                group: r.groupName || r.GroupName || '',
                name: r.displayName || r.DisplayName || ''
            };
        }).filter(function (r) { return r.email; });

        // group whose name matches -> add every address of the group
        var groups = {}, order = [];
        items.forEach(function (r) {
            var g = r.group.trim().toLowerCase();
            if (!g || g.indexOf(t) < 0) { return; }
            if (!groups[g]) { groups[g] = { name: r.group.trim(), emails: [] }; order.push(g); }
            if (groups[g].emails.indexOf(r.email) < 0) { groups[g].emails.push(r.email); }
        });
        order.forEach(function (g) {
            var grp = groups[g];
            addSuggestion(list, 'Group: ' + grp.name, grp.emails.length + ' e-mail(s) - select to add all', function () { pick(grp.emails); });
        });

        var seen = {};
        items.forEach(function (r) {
            var k = r.email.toLowerCase(); if (seen[k]) { return; } seen[k] = true;
            addSuggestion(list, r.name ? r.name + ' <' + r.email + '>' : r.email, r.group, function () { pick([r.email]); });
        });

        if (!list.childElementCount) { suggestMessage('No matching e-mail recipients found.'); return; }
        list.style.display = 'block';
    }

    function pick(emails) {
        var bad = addEmails(emails);
        $('qiInput').value = '';
        setError(bad.length ? 'Not added: ' + bad.join(', ') : '');
        hideSuggest();
        $('qiInput').focus();
    }

    // ------------------------------------------------------------------ http
    function hdr(json) {
        var h = {};
        try { var b = S.cfg && S.cfg.headers ? S.cfg.headers() : null; if (b) { for (var k in b) { if (Object.prototype.hasOwnProperty.call(b, k)) { h[k] = b[k]; } } } } catch (x) { }
        if (json) { h['Content-Type'] = 'application/json'; }
        return h;
    }

    function notify(ok, title, text) {
        if (w.Swal) { w.Swal.fire({ icon: ok ? 'success' : 'error', title: title, text: text, confirmButtonColor: '#0638bd' }); }
        else { w.alert(title + '\n' + text); }
    }

    // ------------------------------------------------------------------ save: comma separated string -> database
    async function save() {
        if (S.busy) { return; }
        commitTyped();
        if ($('qiInput').value.trim()) { return; }                     // an invalid address is still typed
        if (!S.emails.length) { setError('Select at least one insured e-mail address.'); return; }

        var ctx = (S.cfg.context ? S.cfg.context() : {}) || {};
        var csv = S.emails.join(',');                                  // "a@x.com,b@y.com,c@z.com"
        var btn = $('qiSave');
        S.busy = true; btn.disabled = true; btn.value = 'Saving...'; setError('');
        try {
            var res = await fetch(S.cfg.apiBase + '/send-to-insured/save', {
                method: 'POST',
                headers: hdr(true),
                body: JSON.stringify({
                    productId: ctx.productId || 0,
                    quoteId: ctx.quoteId || 0,
                    quotationId: ctx.quotationId || 0,
                    quoteNumber: ctx.quoteNumber || '',
                    quotationTitle: ctx.quotationTitle || '',
                    selectedEmails: csv
                })
            });
            var j = null; try { j = await res.json(); } catch (x) { }
            if (!res.ok || !j || j.success === false) { throw new Error((j && j.message) || ('Request failed (' + res.status + ')')); }

            close();
            notify(true, 'Saved', (j.message || 'Selected e-mail addresses saved.') + '\n' + (j.selectedEmails || csv));
            if (typeof S.cfg.onSaved === 'function') { S.cfg.onSaved(j); }
        } catch (e) {
            setError(e.message || 'Unable to save.');
        } finally {
            S.busy = false; btn.disabled = false; btn.value = 'Send to Insured';
        }
    }

    // ------------------------------------------------------------------ open / close
    function open(cfg) {
        S.cfg = cfg || {};
        build();
        S.emails = []; S.cache = S.cache || {};
        $('qiTitle').textContent = S.cfg.title || 'Send to Insured';
        $('qiInput').value = '';
        setError(''); hideSuggest(); renderChips();
        $('qiOverlay').style.display = 'block';
        $('qiPopup').style.display = 'block';
        setTimeout(function () { $('qiInput').focus(); }, 50);
    }

    function close() {
        window.clearTimeout(S.timer);
        if (S.ctrl) { S.ctrl.abort(); S.ctrl = null; }
        if (!S.built) { return; }
        hideSuggest();
        $('qiOverlay').style.display = 'none';
        $('qiPopup').style.display = 'none';
    }

    w.QI_SendToInsured = { open: open, close: close };
})(window, document);

// ── Send to Insured button ──
function openSendToInsured() {
    showError('');
    try {
        if (!SLIP.quoteId || !SLIP.quotationId) { showError('Quote id / quotation id is missing.'); return false; }

        // common popup (defined by the QI_SendToInsured block above in this file)
        if (typeof window.QI_SendToInsured === 'undefined' || typeof window.QI_SendToInsured.open !== 'function') {
            showError('Send to Insured popup is not loaded. Press Ctrl+F5 and try again.');
            return false;
        }

        window.QI_SendToInsured.open({
            apiBase: '/api/Common',                              // must match [Route(...)] of QI_SendToInsured_Controller
            recipientsUrl: '/api/crime/email-recipients',         // this page's existing e-mail / group search
            headers: function () { return CRIME.headers(); },
            context: function () {
                return {
                    productId: parseInt(CRIME.productId(), 10) || 0,
                    quoteId: SLIP.quoteId,
                    quotationId: SLIP.quotationId,
                    quoteNumber: (SLIP.data && SLIP.data.quoteNumber) || '',
                    quotationTitle: (SLIP.data && SLIP.data.insuredName) || ''
                };
            }
        });
    } catch (e) {
        console.error('Send to Insured error:', e);
        showError('Send to Insured: ' + ((e && e.message) ? e.message : String(e)));
    }
    return false;
}
// ── Mail popup ──
var MAIL = { excel: true, pdf: true };
var CRIME_UPLOADED_DOCUMENTS = [];


function ensureCrimeUploadUi() {
    var popup = byId('mailPopup');
    if (!popup || byId('crimeUploadDocuments')) return;

    var attachmentAnchor = byId('attachRowPdf') || popup.querySelector('.mail-attachments, .attachment-list, .mail-attachment-list') || popup;
    var wrapper = document.createElement('div');
    wrapper.id = 'crimeUploadDocumentsWrap';
    wrapper.style.cssText = 'margin:10px 0;padding:10px;border:1px dashed #b8cce5;border-radius:6px;background:#f8fbff;';

    var button = document.createElement('button');
    button.type = 'button';
    button.id = 'crimeUploadDocuments';
    button.textContent = '+ Browse & Upload Document';
    button.style.cssText = 'padding:8px 12px;border:1px solid #2867b2;border-radius:5px;background:#fff;color:#2867b2;font-weight:600;cursor:pointer;';

    var input = document.createElement('input');
    input.type = 'file';
    input.id = 'crimeUploadDocumentsInput';
    input.multiple = true;
    input.accept = '.pdf,.xls,.xlsx,.doc,.docx,.jpg,.jpeg,.png,.txt,.csv';
    input.hidden = true;

    var list = document.createElement('div');
    list.id = 'crimeUploadDocumentsList';
    list.style.cssText = 'display:flex;flex-direction:column;gap:5px;margin-top:8px;';

    var help = document.createElement('small');
    help.textContent = 'Select one or more documents to attach with the quotation.';
    help.style.cssText = 'display:block;margin-top:6px;color:#64748b;';

    wrapper.append(button, input, help, list);
    if (attachmentAnchor !== popup && attachmentAnchor.parentNode) {
        attachmentAnchor.parentNode.insertBefore(wrapper, attachmentAnchor.nextSibling);
    } else {
        popup.querySelector('.mail-body')?.appendChild(wrapper);
    }

    button.addEventListener('click', function () { input.click(); });
    input.addEventListener('change', function () {
        Array.from(input.files || []).forEach(function (file) {
            var key = file.name + ':' + file.size + ':' + file.lastModified;
            if (!CRIME_UPLOADED_DOCUMENTS.some(function (item) { return item.key === key; })) {
                CRIME_UPLOADED_DOCUMENTS.push({ key: key, file: file });
            }
        });
        input.value = '';
        renderCrimeUploadDocuments();
    });
}

function renderCrimeUploadDocuments() {
    var list = byId('crimeUploadDocumentsList');
    if (!list) return;
    list.replaceChildren();
    CRIME_UPLOADED_DOCUMENTS.forEach(function (item) {
        var row = document.createElement('div');
        row.style.cssText = 'display:flex;align-items:center;justify-content:space-between;gap:8px;padding:5px 8px;border:1px solid #dbe4ef;border-radius:4px;background:#fff;font-size:12px;';
        var name = document.createElement('span');
        name.textContent = item.file.name;
        name.style.cssText = 'overflow-wrap:anywhere;';
        var remove = document.createElement('button');
        remove.type = 'button';
        remove.textContent = '×';
        remove.title = 'Remove file';
        remove.style.cssText = 'border:0;background:transparent;color:#b42318;font-size:17px;font-weight:bold;cursor:pointer;';
        remove.addEventListener('click', function () {
            CRIME_UPLOADED_DOCUMENTS = CRIME_UPLOADED_DOCUMENTS.filter(function (f) { return f.key !== item.key; });
            renderCrimeUploadDocuments();
        });
        row.append(name, remove);
        list.appendChild(row);
    });
}

function openMailPopup() {
    MAIL_SELECTED_GROUPS = [];
    byId('lblMailError').textContent = '';

    var quoteNumber = String(
        (SLIP.data && SLIP.data.quoteNumber) || SLIP.quoteId || ''
    ).trim();

    var baseMailSubject = 'Request for Quotation - Crime Insurance';

    byId('txtMailSubject').value =
        quoteNumber &&
            !baseMailSubject.toLowerCase().includes(quoteNumber.toLowerCase())
            ? baseMailSubject + ' - Quote No: ' + quoteNumber
            : baseMailSubject;


    // attachment names = the same files that are downloaded / sent, e.g. Crime_GenerateSlip_CRIME-2026-000001.xlsx
    var key = String((SLIP.data && SLIP.data.quoteNumber) || SLIP.quoteId).replace(/[^A-Za-z0-9_-]/g, '');
    [['Excel', 'xlsx'], ['Pdf', 'pdf']].forEach(function (t) {
        var sp = document.querySelector('#attachRow' + t[0] + ' span');
        if (sp) { sp.innerHTML = '&#x1F4CE;&nbsp; Crime_GenerateSlip_' + key + '.' + t[1]; }
    });
    byId('mailOverlay').style.display = 'block';
    byId('mailPopup').style.display = 'block';
    ensureCrimeUploadUi();
    renderCrimeUploadDocuments();
    document.body.classList.add('mail-popup-open');
    ensureConnectMicrosoft365Button();
    initMailRecipientSearch();
    setTimeout(function () { byId('txtMailTo').focus(); }, 50);
    return false;
}

function closeMailPopup() {
    resetMailRecipientSearch();
    MAIL_SELECTED_GROUPS = [];
    byId('mailOverlay').style.display = 'none';
    byId('mailPopup').style.display = 'none';
    byId('mailLoadingOverlay').style.display = 'none';
    document.body.classList.remove('mail-popup-open');
}

function removeAttachment(type) {
    byId('attachRow' + type).style.display = 'none';
    MAIL[type.toLowerCase()] = false;
    return false;
}

// async function sendMail() {
//     var to = byId('txtMailTo').value.trim().replace(/[;,]\s*$/, '');
//     var cc = byId('txtMailCC').value.trim().replace(/[;,]\s*$/, '');
//     byId('lblMailError').textContent = '';
//     if (!to) { byId('lblMailError').textContent = 'Recipient email is required. Enter an email address or select a group.'; return; }


function validAddresses(value) {
    if (!value || !value.trim()) return false;

    var emails = value
        .split(/[;,]/)
        .map(function (email) {
            return email.trim();
        })
        .filter(Boolean);

    if (emails.length === 0) return false;

    var emailRegex = /^[^\s@,;]+@[^\s@,;]+\.[^\s@,;]+$/;

    return emails.every(function (email) {
        return emailRegex.test(email);
    });
}


async function getMicrosoft365MailToken(interactive) {
    function loadScriptOnce(src) {
        return new Promise(function (resolve, reject) {
            var absolute = new URL(src, location.href).href;
            var existing = Array.prototype.find.call(document.scripts, function (script) {
                return script.src === absolute;
            });
            if (existing) {
                if (existing.dataset.loaded === 'true' || window.msal) { resolve(); return; }
                existing.addEventListener('load', resolve, { once: true });
                existing.addEventListener('error', function () { reject(new Error('Could not load script: ' + src)); }, { once: true });
                return;
            }
            var script = document.createElement('script');
            script.src = src;
            script.async = true;
            script.onload = function () { script.dataset.loaded = 'true'; resolve(); };
            script.onerror = function () { reject(new Error('Could not load script: ' + src)); };
            document.head.appendChild(script);
        });
    }

    if (!window.msal) {
        await loadScriptOnce('https://cdn.jsdelivr.net/npm/@azure/msal-browser@4.25.0/lib/msal-browser.min.js');
    }
    if (!window.msal) throw new Error('MSAL Browser library did not load. Check the MSAL CDN request.');

    if (!window.msalReady && !window.msalInstance) {
        await loadScriptOnce('/js/msal-config.js?v=20261019-crime-mail');
    }
    if (window.msalReady) await window.msalReady;

    var msal = window.msalInstance;
    if (!msal || typeof msal.getAllAccounts !== 'function') {
        throw new Error('MSAL is not initialized. Check /js/msal-config.js and Azure Entra configuration.');
    }

    var account = msal.getActiveAccount() || msal.getAllAccounts()[0] || null;
    if (!account && interactive) {
        var loginResult = await msal.loginPopup({ scopes: ['User.Read', 'Mail.Send'] });
        account = loginResult && loginResult.account;
        if (account) msal.setActiveAccount(account);
    }
    if (!account) {
        throw new Error('Microsoft 365 is not connected in this browser. Click Connect Microsoft 365 first.');
    }

    try {
        var tokenResult = await msal.acquireTokenSilent({ account: account, scopes: ['User.Read', 'Mail.Send'] });
        if (tokenResult && tokenResult.accessToken) return tokenResult.accessToken;
    } catch (silentError) {
        if (!interactive) throw silentError;
    }

    if (interactive) {
        var popupToken = await msal.acquireTokenPopup({ account: account, scopes: ['User.Read', 'Mail.Send'] });
        if (popupToken && popupToken.accessToken) return popupToken.accessToken;
    }
    throw new Error('Unable to obtain Microsoft Graph access token. Please connect Microsoft 365 again.');
}

function ensureConnectMicrosoft365Button() {
    var popup = byId('mailPopup');
    var button = byId('connectMicrosoft365Button');

    // If the button is already in the page action bar, use it.
    // Otherwise create it inside the mail popup.
    if (!button && popup) {
        var sendControl = popup.querySelector('[data-click*="sendMail("]') ||
            popup.querySelector('[onclick*="sendMail("]') ||
            popup.querySelector('#sendMailBtn, #btnSendMail');

        button = document.createElement('button');
        button.type = 'button';
        button.id = 'connectMicrosoft365Button';
        button.className = 'export-button mail';
        button.textContent = 'Connect Microsoft 365';
        button.style.cssText = 'height:40px;padding:0 16px;border:1px solid #c19bea;border-radius:5px;background:#fff;color:#7224d2;font-weight:600;cursor:pointer;margin-right:8px;';

        if (sendControl && sendControl.parentNode) {
            sendControl.parentNode.insertBefore(button, sendControl);
        } else if (popup) {
            popup.appendChild(button);
        }
    }

    if (!button || button.dataset.microsoft365Bound === 'true') return;
    button.dataset.microsoft365Bound = 'true';

    button.addEventListener('click', async function () {
        var oldText = button.textContent;
        button.disabled = true;
        button.textContent = 'Connecting...';
        var errorLabel = byId('lblMailError');
        if (errorLabel) errorLabel.textContent = '';

        try {
            await getMicrosoft365MailToken(true);
            button.textContent = 'Microsoft 365 Connected';

            if (window.Swal) {
                await Swal.fire({
                    icon: 'success',
                    title: 'Microsoft 365 Connected',
                    text: 'You can now send the email directly from your Microsoft 365 mailbox.',
                    confirmButtonColor: '#0638bd'
                });
            } else {
                alert('Microsoft 365 connected successfully.');
            }
        } catch (err) {
            button.textContent = oldText;
            if (errorLabel) {
                errorLabel.textContent = 'Microsoft 365 connection failed: ' +
                    (err.message || 'Unknown error');
            } else {
                alert('Microsoft 365 connection failed: ' + (err.message || 'Unknown error'));
            }
        } finally {
            button.disabled = false;
        }
    });
}

async function sendMail() {
    var to = byId('txtMailTo').value.trim().replace(/[;,]\s*$/, '');
    var cc = byId('txtMailCC').value.trim().replace(/[;,]\s*$/, '');
    var subject = byId('txtMailSubject').value.trim();
    var body = byId('txtMailBody').value;
    byId('lblMailError').textContent = '';

    if (!to || !validAddresses(to)) {
        byId('lblMailError').textContent = 'Please enter valid To email addresses.';
        return;
    }
    if (cc && !validAddresses(cc)) {
        byId('lblMailError').textContent = 'Please enter valid CC email addresses.';
        return;
    }
    if (!subject) {
        byId('lblMailError').textContent = 'Email subject is required.';
        return;
    }
    if (!MAIL.excel && !MAIL.pdf && CRIME_UPLOADED_DOCUMENTS.length === 0) {
        byId('lblMailError').textContent = 'Please select Excel, PDF, or at least one uploaded document.';
        return;
    }
    if (!SLIP.quoteId || !SLIP.quotationId) {
        byId('lblMailError').textContent = 'Quote ID and Quotation ID are required. Reload the saved quotation.';
        return;
    }

    var btn = document.querySelector('#mailPopup [onclick*="sendMail("]') || byId('sendMailBtn') || byId('btnSendMail');
    var originalText = btn ? btn.textContent : '';
    if (btn) { btn.disabled = true; btn.textContent = 'Sending Email...'; }
    byId('mailLoadingOverlay').style.display = 'flex';

    try {
        // Silent token only: users can connect/sign in using the separate Connect Microsoft 365 button.
        var accessToken = await getMicrosoft365MailToken(false);
        function normalizeEmails(value) {
            return value.split(/[;,]/).map(function (email) { return email.trim(); }).filter(Boolean);
        }
        var toEmails = normalizeEmails(to);
        var ccEmails = normalizeEmails(cc);
        var toSet = new Set(toEmails.map(function (email) { return email.toLowerCase(); }));
        var duplicateCc = ccEmails.filter(function (email) { return toSet.has(email.toLowerCase()); });
        if (duplicateCc.length) {
            throw new Error('These email addresses are already present in To. Please remove them from CC: ' + duplicateCc.join(', '));
        }

        async function getSlipFile(type) {
            var response = await CRIME.raw('POST', '/slip/' + type, { quoteId: SLIP.quoteId, quotationId: SLIP.quotationId });
            if (!response.ok) {
                var errorMessage = '';
                try { var result = await response.json(); errorMessage = result.message || ''; } catch (_) { }
                throw new Error(errorMessage || type.toUpperCase() + ' generation failed (' + response.status + ').');
            }
            var blob = await response.blob();
            if (!blob.size) throw new Error(type.toUpperCase() + ' file is empty.');
            var quoteNumber = (SLIP.data && SLIP.data.quoteNumber) || SLIP.quoteId;
            var isExcel = type === 'excel';
            return {
                name: 'Crime_GenerateSlip_' + quoteNumber + (isExcel ? '.xlsx' : '.pdf'),
                contentType: isExcel ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' : 'application/pdf',
                blob: blob
            };
        }
        function blobToBase64(blob) {
            return new Promise(function (resolve, reject) {
                var reader = new FileReader();
                reader.onload = function () { var result = reader.result; resolve(result.substring(result.indexOf(',') + 1)); };
                reader.onerror = function () { reject(new Error('Unable to read attachment.')); };
                reader.readAsDataURL(blob);
            });
        }

        var files = [];
        if (MAIL.excel) files.push(await getSlipFile('excel'));
        if (MAIL.pdf) files.push(await getSlipFile('pdf'));
        CRIME_UPLOADED_DOCUMENTS.forEach(function (item) {
            files.push({
                name: item.file.name,
                contentType: item.file.type || 'application/octet-stream',
                blob: item.file
            });
        });
        var totalBytes = files.reduce(function (total, file) { return total + file.blob.size; }, 0);
        if (totalBytes > 2.5 * 1024 * 1024) {
            throw new Error('Combined Excel, PDF, and uploaded documents exceed 2.5 MB. Please send fewer/smaller attachments.');
        }

        // Split recipients into separate messages by selected group so one group cannot see another group's addresses.
        var remaining = new Map(toEmails.map(function (email) { return [email.toLowerCase(), email]; }));
        var recipientBatches = [];
        MAIL_SELECTED_GROUPS.forEach(function (group) {
            var members = group.addresses.filter(function (email) {
                var key = email.toLowerCase();
                if (!remaining.has(key)) return false;
                remaining.delete(key);
                return true;
            });
            if (members.length) recipientBatches.push({ name: group.name, emails: members });
        });
        // Addresses typed manually or selected individually are sent separately for privacy.
        remaining.forEach(function (email) {
            recipientBatches.push({ name: email, emails: [email] });
        });
        if (!recipientBatches.length) throw new Error('No valid recipients remain after grouping.');

        var attachmentPayload = [];
        for (var i = 0; i < files.length; i++) {
            attachmentPayload.push({
                '@odata.type': '#microsoft.graph.fileAttachment',
                name: files[i].name,
                contentType: files[i].contentType,
                contentBytes: await blobToBase64(files[i].blob)
            });
        }

        var sentGroups = [];
        for (var batch of recipientBatches) {
            var message = {
                message: {
                    subject: subject,
                    body: { contentType: 'Text', content: body },
                    toRecipients: batch.emails.map(function (email) { return { emailAddress: { address: email } }; }),
                    ccRecipients: ccEmails.map(function (email) { return { emailAddress: { address: email } }; }),
                    attachments: attachmentPayload
                },
                saveToSentItems: true
            };
            var response = await fetch('https://graph.microsoft.com/v1.0/me/sendMail', {
                method: 'POST',
                headers: { Authorization: 'Bearer ' + accessToken, 'Content-Type': 'application/json' },
                body: JSON.stringify(message)
            });
            if (!response.ok) {
                var graphError = await response.text();
                throw new Error('Microsoft Graph send failed for ' + batch.name + ' (' + response.status + '): ' + graphError.substring(0, 500));
            }
            sentGroups.push(batch.name);
        }

        // CC recipients also need visibility of every selected To address. Send a
        // separate summary to CC only, so no To recipient receives a duplicate and
        // no To group can see another group's recipient list in the To header.
        if (ccEmails.length) {
            var summaryBody = (body ? body.replace(/\s+$/, '') + '\n\n' : '') +
                'To recipients for this quotation:\n' + toEmails.join('\n');
            var summaryMessage = {
                message: {
                    subject: subject + ' — To Recipients Summary',
                    body: { contentType: 'Text', content: summaryBody },
                    toRecipients: ccEmails.map(function (email) { return { emailAddress: { address: email } }; }),
                    ccRecipients: [],
                    attachments: attachmentPayload
                },
                saveToSentItems: true
            };
            var summaryResponse = await fetch('https://graph.microsoft.com/v1.0/me/sendMail', {
                method: 'POST',
                headers: { Authorization: 'Bearer ' + accessToken, 'Content-Type': 'application/json' },
                body: JSON.stringify(summaryMessage)
            });
            if (!summaryResponse.ok) {
                var summaryError = await summaryResponse.text();
                throw new Error('Group emails were sent, but the CC To-recipients summary failed (' +
                    summaryResponse.status + '): ' + summaryError.substring(0, 500));
            }
        }

        closeMailPopup();
        var successMessage = 'Crime quotation email sent separately to: ' + sentGroups.join(', ') +
            (ccEmails.length ? '. CC recipients also received a separate To-recipients summary.' : '');
        if (window.Swal) {
            await Swal.fire({ icon: 'success', title: 'Mail Sent!', text: successMessage, confirmButtonColor: '#0638bd' });
        } else {
            alert(successMessage);
        }
    } catch (e) {
        console.error('Crime direct email error:', e);
        byId('lblMailError').textContent = 'Unable to send email: ' + (e.message || 'Unknown error');
    } finally {
        byId('mailLoadingOverlay').style.display = 'none';
        if (btn) { btn.disabled = false; btn.textContent = originalText || 'Send Mail'; }
    }
}


// ── Mail popup: group / recipient search (To + CC) ──
// Same behaviour as the PEEI slip popup. Type 2+ characters of a group name or email;
// pick "Group: X" to add every email of that group, or pick a single person.
// Calls GET /api/crime/email-recipients (stored procedure SP_SEARCH_EMAILMASTER).
var MAIL_SEARCH = { states: {}, cache: {}, cacheKeys: [], ready: false };
var MAIL_SELECTED_GROUPS = [];

function initMailRecipientSearch() {
    if (MAIL_SEARCH.ready) { return; }
    MAIL_SEARCH.ready = true;

    if (!byId('mailSuggestStyle')) {
        var st = document.createElement('style');
        st.id = 'mailSuggestStyle';
        st.textContent =
            '#mailPopup .mail-field{position:relative}' +
            '.mail-suggestions{position:absolute;left:0;right:0;top:100%;z-index:100001;max-height:220px;overflow-y:auto;' +
            'background:#fff;border:1px solid #c5cfdd;border-radius:6px;box-shadow:0 6px 18px rgba(0,0,0,.18);margin-top:2px}' +
            '.mail-suggestion{display:block;width:100%;text-align:left;border:0;border-bottom:1px solid #eef1f6;background:#fff;' +
            'padding:8px 12px;cursor:pointer;font:inherit;font-size:13px;color:#111}' +
            '.mail-suggestion:last-child{border-bottom:0}' +
            '.mail-suggestion:hover,.mail-suggestion:focus{background:#eef4ff;outline:none}' +
            '.mail-suggestion strong{display:block;font-weight:600}' +
            '.mail-suggestion small{display:block;color:#667085;font-size:12px}' +
            'div.mail-suggestion{cursor:default;color:#667085}div.mail-suggestion:hover{background:#fff}';
        document.head.appendChild(st);
    }

    ['txtMailTo', 'txtMailCC'].forEach(function (id) {
        var input = byId(id);
        var list = document.createElement('div');
        list.id = id + 'Suggestions';
        list.className = 'mail-suggestions';
        list.setAttribute('role', 'listbox');
        list.style.display = 'none';
        input.parentNode.appendChild(list);
        input.setAttribute('autocomplete', 'off');
        input.setAttribute('aria-autocomplete', 'list');
        input.setAttribute('aria-expanded', 'false');
        input.addEventListener('input', searchMailRecipients);
    });

    document.addEventListener('click', function (e) {
        if (!e.target.closest || e.target.closest('.mail-field')) { return; }
        hideMailSuggestions('txtMailTo');
        hideMailSuggestions('txtMailCC');
    });
}

function resetMailRecipientSearch() {
    Object.keys(MAIL_SEARCH.states).forEach(function (id) {
        var s = MAIL_SEARCH.states[id];
        window.clearTimeout(s.timer);
        if (s.controller) { s.controller.abort(); }
    });
    MAIL_SEARCH.states = {};
    hideMailSuggestions('txtMailTo');
    hideMailSuggestions('txtMailCC');
}

function hideMailSuggestions(inputId) {
    var list = byId(inputId + 'Suggestions');
    var input = byId(inputId);
    if (list) { list.style.display = 'none'; list.innerHTML = ''; }
    if (input) { input.setAttribute('aria-expanded', 'false'); }
}

function lastMailTerm(input) {
    return input.value.split(/[;,]/).pop().trim();
}



// async function searchMailRecipients(event) {
//     var input = event.currentTarget;
//     var inputId = input.id;

//     var state = MAIL_SEARCH.states[inputId] ||
//         (MAIL_SEARCH.states[inputId] = {});

//     // Cancel the previous debounce and request.
//     window.clearTimeout(state.timer);

//     if (state.controller) {
//         state.controller.abort();
//         state.controller = null;
//     }

//     var term = lastMailTerm(input);

//     hideMailSuggestions(inputId);

//     if (term.length < 2) {
//         return;
//     }

//     var key = term.toLowerCase();


//     state.timer = window.setTimeout(async function () {
//         var controller = new AbortController();
//         state.controller = controller;

//         try {
//             console.log(
//                 '[EmailSearch] Searching:',
//                 term,
//                 'Input:',
//                 inputId
//             );

//             // Prepare the existing PEEI/JWT headers.
//             var requestHeaders;


//                 requestHeaders = CRIME.headers();


//                 renderMailSuggestionMessage(
//                     input,
//                     'Unable to prepare login headers. Check Console.'
//                 );
//                 return;
//             }

//             var apiUrl =
//                 '/api/crime/email-recipients?searchTerm=' +
//                 encodeURIComponent(term);

//             console.log(
//                 '[EmailSearch] Calling API:',
//                 apiUrl
//             );

//             var response = await fetch(apiUrl, {
//                 method: 'GET',
//                 headers: requestHeaders,
//                 signal: controller.signal
//             });

//             console.log(
//                 '[EmailSearch] HTTP status:',
//                 response.status
//             );

//             if (!response.ok) {
//                 var errorText = await response.text();

//                 console.error(
//                     '[EmailSearch] API failed:',
//                     response.status,
//                     errorText
//                 );


//                 return;
//             }

//             var result = await response.json();

//             console.log(
//                 '[EmailSearch] API response:',
//                 result
//             );


//             if (recipients === null) {
//                 console.error(
//                     '[EmailSearch] Unexpected response format:',
//                     result
//                 );

//                 renderMailSuggestionMessage(
//                     input,
//                     'Unexpected email search response format.'
//                 );
//                 return;
//             }

//             // Ignore stale responses if the user kept typing.
//             if (
//                 lastMailTerm(input).toLowerCase() !== key
//             ) {
//                 return;
//             }

//             if (!recipients.length) {
//                 renderMailSuggestionMessage(
//                     input,
//                     'No matching email recipients found.'
//                 );
//                 return;
//             }

//             // Cache the successful response.
//             MAIL_SEARCH.cache[key] = recipients;

//             if (!MAIL_SEARCH.cacheKeys.includes(key)) {
//                 MAIL_SEARCH.cacheKeys.push(key);
//             }

//             while (MAIL_SEARCH.cacheKeys.length > 50) {
//                 var oldKey = MAIL_SEARCH.cacheKeys.shift();
//                 delete MAIL_SEARCH.cache[oldKey];
//             }

//             console.log(
//                 '[EmailSearch] Recipients found:',
//                 recipients.length
//             );

//             renderMailSuggestions(
//                 input,
//                 recipients,
//                 term
//             );

//         } catch (error) {
//             if (error && error.name === 'AbortError') {
//                 return;
//             }

//             console.error(
//                 '[EmailSearch] Request error:',
//                 error
//             );

//             renderMailSuggestionMessage(
//                 input,
//                 'Unable to search email recipients. Check Console.'
//             );

//         } finally {
//             if (state.controller === controller) {
//                 state.controller = null;
//             }
//         }
//     }, 350);
// }


function searchMailRecipients(event) {
    var input = event.currentTarget;
    var state = MAIL_SEARCH.states[input.id] || (MAIL_SEARCH.states[input.id] = {});
    window.clearTimeout(state.timer);
    if (state.controller) { state.controller.abort(); }
    state.controller = null;

    var term = lastMailTerm(input);
    hideMailSuggestions(input.id);
    if (term.length < 2) { return; }

    var key = term.toLowerCase();
    if (MAIL_SEARCH.cache[key]) { renderMailSuggestions(input, MAIL_SEARCH.cache[key], term); return; }

    state.timer = window.setTimeout(async function () {
        state.controller = new AbortController();
        try {
            // var res = await fetch('/api/crime/email-recipients?searchTerm=' + encodeURIComponent(term), {
            //     signal: state.controller.signal
            // });

            var res = await fetch(
                '/api/crime/email-recipients?searchTerm=' + encodeURIComponent(term),
                {
                    method: 'GET',
                    headers: CRIME.headers(),
                    signal: state.controller.signal
                }
            );

            if (!res.ok) {
                var j = null; try { j = await res.json(); } catch (x) { }
                throw new Error((j && j.message) || ('Search failed (' + res.status + ')'));
            }
            var recipients = await res.json();
            if (lastMailTerm(input).toLowerCase() !== key) { return; }   // user kept typing
            MAIL_SEARCH.cache[key] = recipients;
            MAIL_SEARCH.cacheKeys.push(key);
            if (MAIL_SEARCH.cacheKeys.length > 50) { delete MAIL_SEARCH.cache[MAIL_SEARCH.cacheKeys.shift()]; }
            renderMailSuggestions(input, recipients, term);
        } catch (err) {
            if (err && err.name === 'AbortError') { return; }
            renderMailSuggestionMessage(input, 'Unable to search email recipients.');
        }
    }, 450);
}

function renderMailSuggestions(input, recipients, term) {
    var list = byId(input.id + 'Suggestions');
    list.innerHTML = '';
    var termLower = term.toLowerCase();

    var normalized = (recipients || []).map(function (r) {
        return {
            emailAddress: r.emailAddress || r.EmailAddress || '',
            groupName: r.groupName || r.GroupName || '',
            displayName: r.displayName || r.DisplayName || ''
        };
    }).filter(function (r) { return r.emailAddress; });

    // Group suggestions: group name contains the typed text -> add all its emails
    var groups = {}, groupOrder = [];
    normalized.forEach(function (r) {
        var g = r.groupName.trim().toLowerCase();
        if (!g || g.indexOf(termLower) < 0) { return; }
        if (!groups[g]) { groups[g] = { name: r.groupName.trim(), addresses: {}, order: [] }; groupOrder.push(g); }
        var a = r.emailAddress.toLowerCase();
        if (!groups[g].addresses[a]) { groups[g].addresses[a] = r.emailAddress; groups[g].order.push(a); }
    });
    groupOrder.forEach(function (g) {
        var grp = groups[g];
        var emails = grp.order.map(function (a) { return grp.addresses[a]; });
        addMailSuggestion(list, 'Group: ' + grp.name, emails.length + ' email recipient(s) — select to add all',
            function () { addSelectedMailGroup(input, grp.name, emails); });
    });

    // Individual suggestions (unique by email)
    var seen = {};
    normalized.forEach(function (r) {
        var a = r.emailAddress.toLowerCase();
        if (seen[a]) { return; }
        seen[a] = true;
        var label = r.displayName ? r.displayName + ' <' + r.emailAddress + '>' : r.emailAddress;
        addMailSuggestion(list, label, r.groupName,
            function () { addSelectedMailRecipients(input, [r.emailAddress]); });
    });

    if (!list.childElementCount) { renderMailSuggestionMessage(input, 'No matching email recipients found.'); }
    else { list.style.display = 'block'; input.setAttribute('aria-expanded', 'true'); }
}

function addMailSuggestion(list, label, detail, onSelect) {
    var btn = document.createElement('button');
    btn.type = 'button';
    btn.className = 'mail-suggestion';
    btn.setAttribute('role', 'option');
    var title = document.createElement('strong');
    title.textContent = label;
    btn.appendChild(title);
    if (detail) {
        var small = document.createElement('small');
        small.textContent = detail;
        btn.appendChild(small);
    }
    btn.addEventListener('click', onSelect);
    list.appendChild(btn);
}

function renderMailSuggestionMessage(input, message) {
    var list = byId(input.id + 'Suggestions');
    list.innerHTML = '';
    var d = document.createElement('div');
    d.className = 'mail-suggestion';
    d.textContent = message;
    list.appendChild(d);
    list.style.display = 'block';
    input.setAttribute('aria-expanded', 'true');
}

function addSelectedMailGroup(input, groupName, addresses) {
    var clean = (addresses || []).map(function (a) { return String(a || '').trim(); }).filter(Boolean);
    // Only To group selections define the privacy batches. A group selected in CC
    // remains a normal CC list and must not affect To recipient batching.
    if (input && input.id === 'txtMailTo') {
        var key = String(groupName || '').trim().toLowerCase();
        if (key && clean.length) {
            var existing = MAIL_SELECTED_GROUPS.find(function (g) { return g.key === key; });
            if (existing) {
                var seen = new Set(existing.addresses.map(function (a) { return a.toLowerCase(); }));
                clean.forEach(function (a) {
                    if (!seen.has(a.toLowerCase())) {
                        existing.addresses.push(a);
                        seen.add(a.toLowerCase());
                    }
                });
            } else {
                MAIL_SELECTED_GROUPS.push({ key: key, name: groupName, addresses: clean.slice() });
            }
        }
    }
    addSelectedMailRecipients(input, clean);
}

function addSelectedMailRecipients(input, addresses) {
    var value = input.value;
    var sep = Math.max(value.lastIndexOf(';'), value.lastIndexOf(','));
    var preceding = sep < 0 ? [] : value.slice(0, sep).split(/[;,]/).map(function (a) { return a.trim(); }).filter(Boolean);
    var map = {}, order = [];
    preceding.concat(addresses).forEach(function (a) {
        var n = (a || '').trim();
        if (!n) { return; }
        var k = n.toLowerCase();
        if (!map[k]) { map[k] = n; order.push(k); }
    });
    input.value = order.length ? order.map(function (k) { return map[k]; }).join('; ') + '; ' : '';
    hideMailSuggestions(input.id);
    input.focus();
}

document.addEventListener('click', function (e) { if (e.target && e.target.id === 'mailOverlay') closeMailPopup(); });
document.addEventListener('keydown', function (e) {
    if (e.key === 'Escape' && byId('mailPopup').style.display === 'block') {
        var open = ['txtMailTo', 'txtMailCC'].filter(function (id) { var l = byId(id + 'Suggestions'); return l && l.style.display === 'block'; });
        if (open.length) { open.forEach(hideMailSuggestions); } else { closeMailPopup(); }
    }
});