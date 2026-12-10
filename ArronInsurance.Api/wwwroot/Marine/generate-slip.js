// ===================== Send to Insured (same popup as the PEEI slip) =====================
/* ============================================================================
   QI_SendToInsured.js   -  COMMON "Send to Insured" popup (reuse on every quotation page)
   Place in:  Common/QI_SendToInsured.js
   The page supplies a small config object (see QI_SendToInsured.open below):
     apiBase       '/api/qi'                       common backend route
     recipientsUrl '/api/peei/email-recipients'    the page's own e-mail / group search
     headers       function () { return PEEI.headers(); }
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
    if (d.readyState === 'loading') { d.addEventListener('DOMContentLoaded', addStyle); } else { addStyle(); }   // button style before the first click
})(window, document);

(function () {
    'use strict';

    const $ = id => document.getElementById(id);
    const params = new URLSearchParams(window.location.search);
    let marineUploadedDocuments = [];
    const loginId = sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || '';
    const emailSearchStates = new Map();
    const emailRecipientCache = new Map();
    // Tracks To recipients selected through a named group for group-wise privacy.
    const selectedRecipientGroups = new Map();
    let marineQuoteNumber = '';
    let marineInsuredName = '';

    document.addEventListener('DOMContentLoaded', initialize);

    function initialize() {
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

        const quoteId = params.get('quoteId') || params.get('quoteid') || '';
        const quotationId = params.get('quotationId') || '';
        const productId = params.get('productId') || params.get('Info') || '0';
        if (!/^\d+$/.test(quoteId) || Number(quoteId) <= 0 ||
            !/^\d+$/.test(quotationId) || Number(quotationId) <= 0) {
            showNotice('A valid Marine quote and quotation reference is required.');
            return;
        }

        const backQuery = new URLSearchParams();
        if (productId)
            backQuery.set('Info', productId);
        if (quotationId)
            backQuery.set('quotationId', quotationId);
        if (quoteId)
            backQuery.set('quoteid', quoteId);
        const backQueryString = backQuery.toString();
        $('backToQuote').href =
            `/Marine/premium-calc.html${backQueryString ? `?${backQueryString}` : ''}`;
        document.title = `${getProductName(productId)} - Generate Slip`;
        document.querySelector('.slip-heading h1').textContent = 'GENERATE SLIP';
        document.querySelector('.slip-heading span').textContent =
            getProductName(productId);

        bindAccordions();
        bindActions(quoteId, quotationId);
        void loadQuotationAndRecordSlip(quoteId, quotationId);
    }

    async function loadQuotationAndRecordSlip(quoteId, quotationId) {
        setPageProgress(true, 'Loading...');
        try {
            showNotice('Loading Marine quotation slip...');
            const quotationPromise = request(
                `/api/marine/view-marine-quotation/${encodeURIComponent(quoteId)}` +
                `?quotationId=${encodeURIComponent(quotationId)}`);
            const clausePromise = request('/api/marine/lookups/clauses?type=Clause');
            const details = await quotationPromise;
            const policyStartDate = getValue(details.details, 'Marine_policy_period');
            const policyDate = toPolicyDate(policyStartDate);
            const insurerLookupUrl = policyDate
                ? `/api/marine/lookups/insurance-companies?policyStartDate=${encodeURIComponent(policyDate)}`
                : '/api/marine/lookups/insurance-companies';
            const [clauses, insurers] = await Promise.all([
                clausePromise,
                request(insurerLookupUrl)
            ]);
            renderSlip(details, clauses, insurers);
            $('slipActions').hidden = false;
            $('slipNotice').hidden = true;
            setPageProgress(false);
            void recordGeneratedStatus(details, quoteId, quotationId);
        } catch (error) {
            showNotice(`Unable to load the Marine slip: ${error.message}`);
        } finally {
            setPageProgress(false);
        }
    }

    async function recordGeneratedStatus(details, quoteId, quotationId) {
        const generatedStatus = getValue(details.details, 'Generate_Slip_Status');
        if (String(generatedStatus ?? '').trim().toLocaleLowerCase() === 'yes')
            return;

        try {
            await request(
                `/api/marine/slips/${encodeURIComponent(quoteId)}/mark-generated` +
                `?quotationId=${encodeURIComponent(quotationId)}`,
                { method: 'POST' });
        } catch (error) {
            showNotice(`Slip loaded, but its generated status could not be recorded: ${error.message}`);
        }
    }

    function renderSlip(quotation, clauses, insurers) {
        const header = quotation.header || {};
        const details = quotation.details || {};
        marineQuoteNumber = String(getValue(header, 'Marine_QuoteNumber') || '').trim();
        marineInsuredName = String(getValue(header, 'Marine_InsuredName') || '').trim();
        const quoteFileIdentifier = marineQuoteNumber || String(quotation.quoteId || '');
        $('excelAttachmentName').textContent =
            `Marine_GenerateSlip_${quoteFileIdentifier}.xlsx`;
        $('pdfAttachmentName').textContent =
            `Marine_GenerateSlip_${quoteFileIdentifier}.pdf`;
        const insurerId = getValue(details, 'Marine_InsuranceCompany');
        const insurer = insurers.find(item => Number(getValue(item, 'id', 'Id')) === Number(insurerId));
        const startDate = getValue(details, 'Marine_policy_period');
        const endDate = getValue(details, 'Marine_policy_period_too');
        const insuredName = getValue(header, 'Marine_InsuredName') || '-';
        const policyType = getValue(details, 'Marine_Type_of_policy');
        const companyNames = [...new Set((quotation.locations || [])
            .map(location => getValue(location, 'Marine_Company_Name'))
            .filter(Boolean))];
        const subjectName = companyNames.length
            ? companyNames.length === 1
                ? companyNames[0]
                : `${companyNames.slice(0, -1).join(', ')} & ${companyNames.at(-1)}`
            : insuredName;
        // $('mailSubject').value = `Request for Quotation - Marine Insurance Programme` +
        //     (subjectName ? ` for ${subjectName}` : '');
        const baseMailSubject = 'Request for Quotation - Marine Insurance Programme' +
            (subjectName ? ` for ${subjectName}` : '');

        const subjectUniqueNumber = String(marineQuoteNumber || '').trim();

        $('mailSubject').value =
            subjectUniqueNumber &&
                !baseMailSubject.toLowerCase().includes(subjectUniqueNumber.toLowerCase())
                ? `${baseMailSubject} - Quote No: ${subjectUniqueNumber}`
                : baseMailSubject;

        const rfqRows = [
            ['Quote Number', getValue(header, 'Marine_QuoteNumber')],
            ['Insured Name', insuredName],
            ['Address', getValue(header, 'Marine_Address')],
            ['Additional Insured', formatAdditionalInsured(getValue(details, 'Additional_Insured'))],
            ['Email ID', getValue(header, 'Marine_EmailID')],
            ['Insurance Company', getValue(insurer, 'name', 'Name')],
            ['Policy Period', formatPolicyPeriod(startDate, endDate)],
            ['Type of Policy', policyType]
        ];
        if (policyType?.toLowerCase() === 'sales turn over policy' &&
            getValue(details, 'Marine_STOPApply')) {
            rfqRows.push(['STOP Applicability', getValue(details, 'Marine_STOPApply')]);
        }
        rfqRows.push(
            ['Sum Insured', formatMoney(getValue(details, 'Marine_Total_Sum_Insured', 'Marine_Amount'))],
            ['Premium Payable', formatMoney(getValue(details, 'Marine_Premium_Payable'))]
        );
        renderDetailRows('rfqContent', rfqRows);

        const proposalRows = [
            ['Subject Matters', getValue(details, 'Marine_Description_of_Commodity')],
            ['Conveyance', joinTextAndOther(
                getValue(details, 'Marine_Conveyance'),
                getValue(details, 'Marine_Conveyance_Other'))]
        ];
        if (isTrue(getValue(details, 'Chk_Purchase')))
            proposalRows.push(['Inland (Purchase)', getValue(details, 'Domestic_Purchase')]);
        proposalRows.push(
            ['Exports', getValue(details, 'Exports')],
            ['Imports', getValue(details, 'Imports')]
        );
        if (isTrue(getValue(details, 'Chk_Cif')))
            proposalRows.push(['CIF Import', getValue(details, 'CIF_Import')]);
        proposalRows.push(
            ['Stock Transfer', getValue(details, 'Stock_Transfer')],
            ['Carrier', getValue(details, 'Carrier_Info')],
            ['Packing', joinTextAndOther(
                getValue(details, 'Marine_Details_of_Packing'),
                getValue(details, 'Marine_Details_of_Paking_Other'))]
        );
        renderDetailRows('proposalContent', proposalRows);
        const deductible = getFirstNonEmptyValue(
            details,
            'Excess',
            'Marine_Duty1',
            'Marine_Duty') ??
            getFirstNonEmptyValue(header, 'Marine_Duty');
        const deductibleContent = $('deductiblesContent');
        deductibleContent.replaceChildren();
        const deductibleValue = document.createElement('div');
        deductibleValue.className = 'deductible-value';
        deductibleValue.textContent = deductible || 'No deductible recorded for this quotation.';
        deductibleContent.appendChild(deductibleValue);
        renderNotes(getValue(header, 'Marine_Notes'));
        renderLocations(quotation.locations || []);
        renderClaims(quotation.claims || []);
        renderClauses(details, clauses || []);
        renderRequirements(quotation.specialConditions || []);
        renderConditions(
            quotation.specialConditions || [],
            quotation.freeformSpecialConditions || []);
        expandVisibleSections();
    }

    function expandVisibleSections() {
        document.querySelectorAll('.slip-section:not([hidden])').forEach(section => {
            const button = section.querySelector('.section-head');
            const content = $(button.getAttribute('aria-controls'));
            button.setAttribute('aria-expanded', 'true');
            section.classList.remove('collapsed');
            content.hidden = false;
            button.querySelector('.section-arrow').innerHTML = '&#8963;';
        });
    }

    function renderDetailRows(containerId, entries) {
        const root = $(containerId);
        root.replaceChildren();
        entries.filter(([, value]) => value !== null && value !== undefined && String(value).trim() !== '')
            .forEach(([label, value], index) => {
                const row = document.createElement('div');
                row.className = 'detail-row';
                const number = document.createElement('b');
                number.textContent = String(index + 1);
                const heading = document.createElement('strong');
                heading.textContent = label;
                const content = document.createElement('span');
                content.textContent = String(value);
                row.append(number, heading, content);
                root.appendChild(row);
            });
    }

    function renderNotes(notes) {
        const section = $('notesSection');
        const root = $('notesContent');
        root.replaceChildren();
        section.hidden = !notes || !String(notes).trim();
        if (!section.hidden) {
            const content = document.createElement('p');
            content.className = 'notes-content';
            content.textContent = String(notes);
            root.appendChild(content);
        }
    }

    function renderLocations(locations) {
        const body = $('annexContent').querySelector('tbody');
        const footer = $('annexContent').querySelector('tfoot tr');
        body.replaceChildren();
        const totals = [0, 0, 0, 0, 0];
        locations.forEach((location, index) => {
            const amounts = [
                Number(getValue(location, 'Marine_Import')) || 0,
                Number(getValue(location, 'Marine_Domestic')) || 0,
                Number(getValue(location, 'Marine_Exports_sales')) || 0,
                Number(getValue(location, 'Marine_Domestic_sales')) || 0
            ];
            amounts.push(amounts.reduce((sum, amount) => sum + amount, 0));
            amounts.forEach((amount, amountIndex) => totals[amountIndex] += amount);
            const row = document.createElement('tr');
            [
                index + 1,
                getValue(location, 'Marine_Company_Name') || '-',
                getValue(location, 'Marine_Insured_Name') || '-',
                getValue(location, 'Address') || '-',
                ...amounts.map(formatMoney)
            ].forEach(value => {
                const cell = document.createElement('td');
                cell.textContent = String(value);
                row.appendChild(cell);
            });
            body.appendChild(row);
        });
        if (!locations.length) {
            const row = document.createElement('tr');
            const cell = document.createElement('td');
            cell.colSpan = 9;
            cell.className = 'empty-row';
            cell.textContent = 'No insured locations are recorded for this quotation.';
            row.appendChild(cell);
            body.appendChild(row);
        }
        footer.replaceChildren();
        const label = document.createElement('td');
        label.colSpan = 4;
        label.textContent = 'TOTAL';
        footer.appendChild(label);
        totals.forEach(total => {
            const cell = document.createElement('td');
            cell.textContent = formatMoney(total);
            footer.appendChild(cell);
        });
    }

    function renderClaims(claims) {
        const cards = document.querySelector('.claim-cards');
        cards.replaceChildren();
        $('claimSection').hidden = !claims.length;
        const groups = new Map();
        claims.forEach(claim => {
            const company = String(getValue(claim, 'Company_Name') || 'Unknown company');
            if (!groups.has(company))
                groups.set(company, []);
            groups.get(company).push(claim);
        });
        [...groups.entries()].sort(([left], [right]) => left.localeCompare(right))
            .forEach(([company, rows]) => {
                const premium = rows.reduce(
                    (total, claim) => total + (Number(getValue(claim, 'Premium_paid_till')) || 0), 0);
                const incurred = rows.reduce(
                    (total, claim) => total + (Number(getValue(claim, 'Incurred_Claims')) || 0), 0);
                const cardRows = [...rows]
                    .sort((left, right) =>
                        String(getValue(left, 'Year') || '').localeCompare(String(getValue(right, 'Year') || '')))
                    .map(claim => ({
                        Year: getValue(claim, 'Year'),
                        Premium: Number(getValue(claim, 'Premium_paid_till')) || 0,
                        Incurred: Number(getValue(claim, 'Incurred_Claims')) || 0
                    }));
                cardRows.push({ Year: 'TOTAL', Premium: premium, Incurred: incurred, IsTotal: true });
                cards.appendChild(createClaimCard(company || '-', cardRows));
            });
        if (claims.length) {
            const byYear = new Map();
            claims.forEach(claim => {
                const year = String(getValue(claim, 'Year') || '');
                const row = byYear.get(year) || {
                    Year: year,
                    Premium_paid_till: 0,
                    Incurred_Claims: 0
                };
                row.Premium_paid_till += Number(getValue(claim, 'Premium_paid_till')) || 0;
                row.Incurred_Claims += Number(getValue(claim, 'Incurred_Claims')) || 0;
                row.Claim_experience = row.Premium_paid_till
                    ? row.Incurred_Claims / row.Premium_paid_till * 100
                    : 0;
                byYear.set(year, row);
            });
            const totalPremium = claims.reduce(
                (total, claim) => total + (Number(getValue(claim, 'Premium_paid_till')) || 0), 0);
            const totalIncurred = claims.reduce(
                (total, claim) => total + (Number(getValue(claim, 'Incurred_Claims')) || 0), 0);
            const consolidated = [...byYear.values()]
                .sort((left, right) => left.Year.localeCompare(right.Year))
                .map(row => ({
                    Year: row.Year,
                    Premium: row.Premium_paid_till,
                    Incurred: row.Incurred_Claims
                }));
            consolidated.push({
                Year: 'TOTAL',
                Premium: totalPremium,
                Incurred: totalIncurred,
                IsTotal: true
            });
            cards.appendChild(createClaimCard('TOTAL (Consolidated)', consolidated));
        }
    }

    function createClaimCard(title, claims) {
        const card = document.createElement('div');
        card.className = 'claim-card';
        const heading = document.createElement('div');
        heading.className = 'claim-card-title';
        heading.textContent = title;
        card.appendChild(heading);
        const table = document.createElement('table');
        table.className = 'claim-table';
        const header = document.createElement('thead');
        const headerRow = document.createElement('tr');
        [
            ['Year'],
            ['Premium', 'Paid', 'Till (₹)'],
            ['Incurred', 'Claims (₹)'],
            ['Claim', 'Experience']
        ].forEach(lines => {
            const cell = document.createElement('th');
            cell.append(...lines.flatMap((line, index) =>
                index ? [document.createElement('br'), document.createTextNode(line)] : [document.createTextNode(line)]));
            headerRow.appendChild(cell);
        });
        header.appendChild(headerRow);
        table.appendChild(header);
        const body = document.createElement('tbody');
        claims.forEach(claim => {
            const row = document.createElement('tr');
            const premium = Number(getValue(claim, 'Premium', 'Premium_paid_till')) || 0;
            const incurred = Number(getValue(claim, 'Incurred', 'Incurred_Claims')) || 0;
            const ratio = premium > 0 ? incurred / premium * 100 : 0;
            const isTotal = getValue(claim, 'IsTotal') === true;
            if (isTotal)
                row.classList.add('claim-total');
            [
                getValue(claim, 'Year') || '-',
                formatMoney(premium),
                formatMoney(incurred),
                !isTotal && premium === 0 ? '0%' : `${ratio.toFixed(2)}%`
            ].forEach(value => {
                const cell = document.createElement('td');
                cell.textContent = String(value);
                row.appendChild(cell);
            });
            body.appendChild(row);
        });
        table.appendChild(body);
        card.appendChild(table);
        return card;
    }

    function renderClauses(details, clauses) {
        const root = $('clausesContent').querySelector('.clause-grid');
        root.replaceChildren();
        const selectedIds = String(getValue(details, 'Marine_Clauses') || '')
            .split(',').map(value => value.trim()).filter(Boolean);
        const selected = clauses.filter(clause =>
            selectedIds.includes(String(getValue(clause, 'id', 'Id'))));
        $('clausesSection').hidden = !selected.length;
        if (!selected.length) {
            const empty = document.createElement('p');
            empty.className = 'empty-row';
            empty.textContent = 'No clauses are selected for this quotation.';
            root.appendChild(empty);
            return;
        }
        selected.forEach(clause => {
            const item = document.createElement('div');
            item.className = 'clause-item';
            item.textContent = getValue(clause, 'itemText', 'ItemText') || '';
            root.appendChild(item);
        });
    }

    function renderRequirements(conditions) {
        const root = $('requirementsContent');
        root.querySelectorAll('.marine-requirement').forEach(row => row.remove());
        root.querySelectorAll('.empty-row').forEach(row => row.remove());
        const heading = root.querySelector('.requirements-heading');
        if (heading)
            heading.hidden = !conditions.some(condition => getValue(condition, 'Condition'));
        const selected = conditions
            .filter(condition => getValue(condition, 'Condition'))
            .map(condition => ({
                requirement: getValue(condition, 'Condition'),
                condition: getValue(condition, 'Special_Requirements') || '-'
            }));
        if (!selected.length) {
            $('requirementsSection').hidden = true;
            const empty = document.createElement('p');
            empty.className = 'empty-row marine-requirement';
            empty.textContent = 'No special requirements are selected.';
            root.appendChild(empty);
            return;
        }
        selected.forEach(({ requirement, condition }) => {
            const line = document.createElement('div');
            line.className = 'marine-requirement special-condition special-req-row';
            const name = document.createElement('span');
            name.className = 'special-req-text';
            name.textContent = requirement;
            const detail = document.createElement('span');
            detail.className = 'special-req-value';
            detail.textContent = condition;
            line.append(name, detail);
            root.appendChild(line);
        });
    }

    function renderConditions(conditions, freeformConditions) {
        const root = $('conditionsContent');
        root.querySelectorAll('.condition-item').forEach(item => item.remove());
        const checklistCustom = conditions.filter(condition =>
            Number(getValue(condition, 'Policy_Type')) === 0)
            .map(condition => getValue(condition, 'Condition', 'Special_Requirements'))
            .filter(Boolean);
        const freeform = freeformConditions.map(condition => {
            const name = getValue(condition, 'condition');
            const value = getValue(condition, 'value');
            return value ? `${name}: ${value}` : name;
        }).filter(Boolean);
        const custom = [...checklistCustom, ...freeform];
        $('conditionsSection').hidden = !custom.length;
        (custom.length ? custom : ['No special conditions are recorded.']).forEach(text => {
            const item = document.createElement('p');
            item.className = `condition-item${custom.length ? '' : ' empty-row'}`;
            item.textContent = String(text);
            root.appendChild(item);
        });
    }

    function getValue(record, ...keys) {
        if (!record || typeof record !== 'object') return null;
        for (const candidate of keys) {
            const key = Object.keys(record).find(name =>
                name.toLowerCase() === candidate.toLowerCase());
            if (key && record[key] !== null && record[key] !== undefined)
                return record[key];
        }
        return null;
    }

    function getFirstNonEmptyValue(record, ...keys) {
        for (const key of keys) {
            const value = getValue(record, key);
            if (value !== null && value !== undefined && String(value).trim() !== '')
                return value;
        }
        return null;
    }

    function formatMoney(value) {
        const amount = Number(value);
        return Number.isFinite(amount)
            ? new Intl.NumberFormat('en-IN', { maximumFractionDigits: 0 }).format(amount)
            : '-';
    }

    function formatDate(value) {
        if (!value) return '-';
        const date = new Date(value);
        return Number.isNaN(date.getTime())
            ? String(value)
            : new Intl.DateTimeFormat('en-IN', {
                day: '2-digit',
                month: 'short',
                year: 'numeric'
            }).format(date);
    }

    function formatPolicyPeriod(start, end) {
        if (!start) return '';
        const first = formatDate(start);
        const sentinel = new Date(end);
        if (!end || (!Number.isNaN(sentinel.getTime()) && sentinel <= new Date('1800-01-01')))
            return `${first} to Till the end of transit`;
        return `${first} to ${formatDate(end)} (Both Days Inclusive)`;
    }

    function toPolicyDate(value) {
        if (!value) return '';
        const text = String(value);
        if (/^\d{4}-\d{2}-\d{2}/.test(text))
            return text.slice(0, 10);
        const date = new Date(text);
        return Number.isNaN(date.getTime())
            ? ''
            : `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`;
    }

    function joinTextAndOther(text, other) {
        if (!text) return other || '';
        if (!other) return text;
        return `${text} - ${other}`;
    }

    function formatAdditionalInsured(value) {
        if (!value) return '';
        return String(value).split('|').map(name => name.trim()).filter(Boolean).join(', ');
    }

    function isTrue(value) {
        return value === true || String(value).toLowerCase() === 'true' || value === 1 || value === '1';
    }

    function getProductName(id) {
        const names = {
            15: 'Marine Inland Open Policy',
            16: 'Marine Export Open Policy',
            17: 'Marine Import Open Policy',
            18: 'Marine Inland Specific Policy',
            19: 'Marine Export Specific Policy',
            20: 'Marine Import Specific Policy',
            21: 'Marine Sales Turn Over Policy (STOP) Policy'
        };
        return names[Number(id)] || 'Marine';
    }

    function getJwtToken() {
        return sessionStorage.getItem('authToken') ||
            localStorage.getItem('authToken') ||
            '';
    }

    async function request(url, options = {}) {
        const token = getJwtToken();

        if (!token) {
            sessionStorage.clear();
            localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
            throw new Error('Login token is missing. Please log in again.');
        }

        const response = await fetch(url, {
            ...options,
            headers: {
                ...(options.headers || {}),
                'Authorization': `Bearer ${token}`,
                'X-Login-Id': loginId
            }
        });

        if (response.status === 401) {
            sessionStorage.clear();
            localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
            throw new Error('Your session has expired. Please log in again.');
        }

        const body = await response.json().catch(() => null);

        if (!response.ok) {
            throw new Error(
                body?.message ||
                body?.title ||
                `Request failed(${response.status}).`
            );
        }

        return body;
    }

    // async function request(url, options = {}) {
    //     const response = await fetch(url, {
    //         ...options,
    //         headers: {
    //             ...options.headers,
    //             'X-Login-Id': loginId
    //         }
    //     });
    //     const body = await response.json().catch(() => null);
    //     if (!response.ok) {
    //         throw new Error(body?.message || body?.title || `Request failed (${response.status}).`);
    //     }
    //     return body;
    // }

    function bindAccordions() {
        document.querySelectorAll('.section-head').forEach(button => {
            button.addEventListener('click', () => {
                const section = button.closest('.slip-section');
                const content = $(button.getAttribute('aria-controls'));
                const expanded = button.getAttribute('aria-expanded') === 'true';
                button.setAttribute('aria-expanded', String(!expanded));
                section.classList.toggle('collapsed', expanded);
                content.hidden = expanded;
                button.querySelector('.section-arrow').innerHTML = expanded ? '&#8964;' : '&#8963;';
            });
        });
    }


    function ensureConnectMicrosoft365Button() {
        const footer = document.querySelector('.mail-footer');
        const sendButton = $('sendMailButton');
        if (!footer || !sendButton) return;

        let button = $('connectMicrosoft365Button');

        if (!button) {
            button = document.createElement('button');
            button.type = 'button';
            button.id = 'connectMicrosoft365Button';
            button.className = 'send-mail-button';
            button.textContent = 'Connect Microsoft 365';
            footer.insertBefore(button, sendButton);
        }

        if (button.dataset.microsoft365Bound !== 'true') {
            button.addEventListener('click', connectMarineMicrosoft365);
            button.dataset.microsoft365Bound = 'true';
        }
    }

    async function resolveMarineMsalInstance() {
        if (!window.msal?.PublicClientApplication) {
            throw new Error(
                'MSAL Browser library is not loaded. Check the MSAL script in Marine HTML.'
            );
        }

        const config = window.OutlookGraphConfig;

        if (!config?.clientId || !config?.tenantId) {
            throw new Error(
                'Microsoft configuration is missing. Check /js/outlook-graph-config.js.'
            );
        }

        if (window.msalInstance &&
            typeof window.msalInstance.getAllAccounts === 'function') {
            return window.msalInstance;
        }

        const instance = new window.msal.PublicClientApplication({
            auth: {
                clientId: config.clientId,
                authority:
                    `https://login.microsoftonline.com/${encodeURIComponent(config.tenantId)}`,
                redirectUri: window.location.origin
            },
            cache: {
                cacheLocation: 'sessionStorage'
            }
        });

        await instance.initialize();

        window.msalInstance = instance;
        return instance;
    }
    // async function resolveMarineMsalInstance() {
    //     let instance = window.msalInstance || null;

    //     if (window.msalReady) {
    //         try {
    //             const readyInstance = await window.msalReady;
    //             if (readyInstance &&
    //                 typeof readyInstance.getAllAccounts === 'function') {
    //                 instance = readyInstance;
    //             }
    //         } catch (error) {
    //             console.error('Marine MSAL initialization failed:', error);
    //         }
    //     }

    //     if (instance && typeof instance.getAllAccounts === 'function') {
    //         return instance;
    //     }

    //     throw new Error(
    //         'Microsoft authentication is not initialized. ' +
    //         'Please check /js/msal-config.js.'
    //     );
    // }

    async function connectMarineMicrosoft365() {
        const button = $('connectMicrosoft365Button');
        const originalText = button.textContent;

        button.disabled = true;
        button.textContent = 'Connecting...';

        try {
            const msal = await resolveMarineMsalInstance();

            let account = msal.getActiveAccount();
            if (!account) {
                account = msal.getAllAccounts()[0] || null;
            }

            if (!account) {
                const result = await msal.loginPopup({
                    scopes: ['User.Read', 'Mail.Send']
                });
                account = result.account;
                if (account) msal.setActiveAccount(account);
            }

            if (!account) {
                throw new Error('Microsoft 365 sign-in was not completed.');
            }

            let tokenResult;
            try {
                tokenResult = await msal.acquireTokenSilent({
                    account,
                    scopes: ['User.Read', 'Mail.Send']
                });
            } catch {
                tokenResult = await msal.acquireTokenPopup({
                    account,
                    scopes: ['User.Read', 'Mail.Send']
                });
            }

            if (!tokenResult?.accessToken) {
                throw new Error('Unable to obtain Microsoft Graph access token.');
            }

            button.textContent = 'Microsoft 365 Connected';
            if (window.Swal) {
                await Swal.fire({
                    icon: 'success',
                    title: 'Microsoft 365 Connected',
                    text: 'Marine emails can now be sent directly.',
                    confirmButtonColor: '#2a6ab1'
                });
            }
        } catch (error) {
            console.error('Marine Microsoft 365 connection error:', error);
            button.textContent = originalText;

            if (window.Swal) {
                await Swal.fire({
                    icon: 'error',
                    title: 'Connection Failed',
                    text: error.message || 'Unable to connect Microsoft 365.'
                });
            } else {
                alert(error.message || 'Unable to connect Microsoft 365.');
            }
        } finally {
            button.disabled = false;
        }
    }


    // ---------- Send to Insured (same as the PEEI slip) ----------
    // Uses the popup defined at the top of this file (window.QI_SendToInsured) - same call as the PEEI slip.
    // It saves the selected insured e-mail addresses against this quotation (POST /api/Common/send-to-insured/save).
    function openSendToInsured(quoteId, quotationId) {
        if (!window.QI_SendToInsured || typeof window.QI_SendToInsured.open !== 'function') {
            showNotice('Send to Insured popup is not loaded. Press Ctrl+F5 and try again.');
            return;
        }
        const productId = parseInt(params.get('productId') || params.get('Info') || '0', 10) || 0;
        const session = key => sessionStorage.getItem(key) || '';

        window.QI_SendToInsured.open({
            apiBase: '/api/Common',                                   // route of the common QI_SendToInsured controller
            recipientsUrl: '/api/cgl/email-recipients',               // same e-mail / group search the Send Mail popup uses
            headers: () => {
                const headers = {
                    'Authorization': `Bearer ${getJwtToken()}`,
                    'X-Login-Id': loginId,
                    'X-Product-Id': String(productId)
                };
                const locationId = session('locationId') || session('LocationID') || session('TempLocation');
                const loginType = session('loginType') || session('TempLoginType');
                if (locationId) headers['X-Location-Id'] = locationId;
                if (loginType) headers['X-Login-Type'] = loginType;
                return headers;
            },
            context: () => ({
                productId,
                quoteId: Number(quoteId),
                quotationId: Number(quotationId),
                quoteNumber: marineQuoteNumber,
                quotationTitle: marineInsuredName
            })
        });
    }

    // =====================================================================
    //  Send to Insurance Company  (same popup and flow as the PEEI slip)
    //  1. pick the insurance company + recipients   (GET /api/insurance-company-rfq/companies, .../{id}/recipients)
    //  2. mail the Excel + PDF slip from the user's Microsoft 365 mailbox (Microsoft Graph)
    //  3. record the RFQ assignment so it appears in the insurer portal  (POST /api/insurance-company-rfq/assign, MARINE)
    // =====================================================================
    function injectInsuranceCompanyStyles() {
        if ($('marineInsuranceCompanyStyles')) return;
        const style = document.createElement('style');
        style.id = 'marineInsuranceCompanyStyles';
        style.textContent = `
#insuranceCompanyOverlay[hidden], #insuranceCompanyPopup[hidden] { display: none !important; }
#insuranceCompanyPopup {
    position: fixed !important; top: 50% !important; left: 50% !important;
    transform: translate(-50%, -50%) !important;
    display: flex !important; flex-direction: column !important;
    width: min(650px, calc(100vw - 30px)) !important; max-height: calc(100vh - 30px) !important;
    overflow: hidden !important; margin: 0 !important; padding: 0 !important; border: 0 !important;
    border-radius: 10px !important; background: #fff !important; color: #202938 !important;
    box-shadow: 0 14px 38px rgba(0,0,0,.30) !important; font-family: Arial, Helvetica, sans-serif !important;
    z-index: 2000003 !important;
}
#insuranceCompanyPopup .cgl-insurance-modal-header {
    display: flex; flex: 0 0 auto; align-items: center; justify-content: space-between;
    gap: 16px; padding: 16px 22px; background: #2a6ab1; color: #fff;
}
#insuranceCompanyPopup .cgl-insurance-modal-title { display: flex; align-items: center; gap: 12px; }
#insuranceCompanyPopup .cgl-insurance-modal-title h2 { margin: 0; color: #fff; font-size: 19px; }
#insuranceCompanyPopup .cgl-insurance-modal-title p { margin: 4px 0 0; color: #fff; font-size: 12px; }
#insuranceCompanyPopup .cgl-insurance-modal-icon { font-size: 22px; }
#insuranceCompanyPopup .cgl-insurance-close {
    flex: 0 0 auto; padding: 0 4px; border: 0; background: transparent; color: #fff;
    font-size: 28px; line-height: 1; cursor: pointer;
}
#insuranceCompanyPopup .cgl-insurance-modal-body { flex: 1 1 auto; min-height: 0; overflow-y: auto; padding: 22px 24px; }
#insuranceCompanyPopup .cgl-insurance-field { display: flex; flex-direction: column; gap: 7px; margin-bottom: 18px; }
#insuranceCompanyPopup .cgl-insurance-field label,
#insuranceCompanyPopup .cgl-insurance-recipient-heading label { color: #374151; font-size: 13px; font-weight: 700; }
#insuranceCompanyPopup select {
    box-sizing: border-box; width: 100%; min-height: 40px; padding: 9px 11px;
    border: 1px solid #cbd5e1; border-radius: 5px; background: #fff; color: #202938; font: inherit; font-size: 13px;
}
#insuranceCompanyPopup .cgl-insurance-recipient-heading {
    display: flex; align-items: center; justify-content: space-between; gap: 12px; margin-bottom: 10px;
}
#insuranceCompanyPopup .cgl-insurance-recipient-heading p { margin: 4px 0 0; color: #64748b; font-size: 12px; }
#insuranceCompanyPopup #insuranceCompanySelectAll {
    padding: 6px 12px; border: 1px solid #2a6ab1; border-radius: 5px; background: #fff;
    color: #2a6ab1; font-weight: 600; cursor: pointer;
}
#insuranceCompanyPopup .cgl-insurance-recipients {
    min-height: 55px; max-height: 170px; overflow-y: auto; margin-bottom: 16px; padding: 10px;
    border: 1px solid #e2e8f0; border-radius: 5px; background: #f8fafc; font-size: 13px;
}
#insuranceCompanyPopup .cgl-insurance-recipients label { display: flex; align-items: flex-start; gap: 8px; margin: 7px 0; }
#insuranceCompanyPopup .cgl-insurance-status { margin-bottom: 12px; color: #475569; font-size: 12px; }
#insuranceCompanyPopup .cgl-insurance-modal-footer {
    display: flex; flex: 0 0 auto; justify-content: flex-end; gap: 10px;
    padding: 14px 22px; border-top: 1px solid #e5e7eb; background: #f5f6f8;
}
#insuranceCompanyPopup .cgl-insurance-send-btn,
#insuranceCompanyPopup .cgl-insurance-cancel-btn {
    min-height: 38px; padding: 0 20px; border: 0; border-radius: 5px; font-weight: 700; cursor: pointer;
}
#insuranceCompanyPopup .cgl-insurance-send-btn { background: #2a6ab1; color: #fff; }
#insuranceCompanyPopup .cgl-insurance-send-btn:disabled { opacity: .65; cursor: wait; }
#insuranceCompanyPopup .cgl-insurance-cancel-btn { background: #687385; color: #fff; }
@media (max-width: 600px) {
    #insuranceCompanyPopup .cgl-insurance-modal-body { padding: 16px; }
    #insuranceCompanyPopup .cgl-insurance-modal-footer { padding: 12px 16px; }
}`;
        document.head.appendChild(style);
    }

    // camelCase / PascalCase tolerant property reader
    function pickValue(obj, ...names) {
        if (!obj || typeof obj !== 'object') return '';
        for (const name of names) {
            const key = Object.keys(obj).find(k => k.toLowerCase() === String(name).toLowerCase());
            if (key && obj[key] !== null && obj[key] !== undefined) return obj[key];
        }
        return '';
    }

    function asList(result) {
        if (Array.isArray(result)) return result;
        if (!result) return [];
        return result.data || result.items || result.companies || result.recipients || [];
    }

    function blobToBase64(blob) {
        return new Promise((resolve, reject) => {
            const reader = new FileReader();
            reader.onload = () => {
                const result = String(reader.result);
                resolve(result.substring(result.indexOf(',') + 1));
            };
            reader.onerror = () => reject(new Error('Unable to read attachment.'));
            reader.readAsDataURL(blob);
        });
    }

    // Excel / PDF copy of the slip, from the same export endpoint the Export buttons use.
    async function fetchMarineSlipFile(quoteId, quotationId, format) {
        const response = await fetch(
            `/api/marine/slips/${encodeURIComponent(quoteId)}/export` +
            `?quotationId=${encodeURIComponent(quotationId)}&format=${encodeURIComponent(format)}`,
            {
                headers: {
                    'Authorization': `Bearer ${getJwtToken()}`,
                    'X-Login-Id': loginId
                },
                cache: 'no-store'
            });
        if (response.status === 401)
            throw new Error('Login session expired. Please login again.');
        if (!response.ok) {
            const body = await response.json().catch(() => null);
            throw new Error(body?.message || body?.title ||
                `${format.toUpperCase()} export failed (${response.status}).`);
        }
        const blob = await response.blob();
        if (!blob.size)
            throw new Error(`${format.toUpperCase()} file is empty.`);
        const number = marineQuoteNumber || String(quoteId);
        return {
            name: `Marine_GenerateSlip_${number}.${format}`,
            contentType: format === 'xlsx'
                ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
                : 'application/pdf',
            blob
        };
    }

    // Microsoft Graph token for the logged-in user; signs in (popup) when Microsoft 365 is not connected yet.
    async function getMarineMailToken() {
        const msal = await resolveMarineMsalInstance();
        const scopes = ['User.Read', 'Mail.Send'];

        let account = msal.getActiveAccount() || msal.getAllAccounts()[0] || null;
        if (!account) {
            const result = await msal.loginPopup({ scopes });
            account = result.account;
            if (account) msal.setActiveAccount(account);
        }
        if (!account)
            throw new Error('Microsoft 365 sign-in was not completed.');

        let tokenResult;
        try {
            tokenResult = await msal.acquireTokenSilent({ account, scopes });
        } catch {
            tokenResult = await msal.acquireTokenPopup({ account, scopes });
        }
        if (!tokenResult?.accessToken)
            throw new Error('Unable to obtain Microsoft Graph access token.');
        return tokenResult.accessToken;
    }

    function bindInsuranceCompanyDialog(quoteId, quotationId) {
        const openButton = $('openInsuranceCompanyButton');
        const overlay = $('insuranceCompanyOverlay');
        const popup = $('insuranceCompanyPopup');
        if (!openButton || !overlay || !popup) return;

        injectInsuranceCompanyStyles();

        const select = $('insuranceCompanySelect');
        const box = $('insuranceCompanyRecipients');
        const status = $('insuranceCompanyMessage');
        const sendButton = $('sendToInsuranceCompanyButton');
        let companiesLoaded = false;

        const setStatus = text => { status.textContent = text || ''; };

        function openPopup() {
            void loadCompanies();
            overlay.hidden = false;
            overlay.style.display = 'block';
            popup.hidden = false;
            popup.style.display = 'flex';
            popup.setAttribute('aria-hidden', 'false');
        }

        function closePopup() {
            overlay.hidden = true;
            overlay.style.display = 'none';
            popup.setAttribute('aria-hidden', 'true');
        }

        async function loadCompanies() {
            if (companiesLoaded) return;
            select.innerHTML = '<option value="">Loading insurance companies...</option>';
            try {
                const companies = asList(await request('/api/insurance-company-rfq/companies'));
                select.innerHTML = '<option value="">Select Insurance Company</option>';
                companies.forEach(company => {
                    const id = pickValue(company, 'companyId');
                    const name = pickValue(company, 'companyName');
                    if (id === '' || !name) return;
                    const option = document.createElement('option');
                    option.value = String(id);
                    option.textContent = String(name);
                    select.appendChild(option);
                });
                if (select.options.length === 1)
                    select.options[0].textContent = 'No insurance companies found.';
                companiesLoaded = true;
            } catch (error) {
                console.error('Marine insurance company loading error:', error);
                select.innerHTML = '<option value="">Unable to load insurance companies</option>';
                setStatus(error.message);
            }
        }

        async function loadRecipients() {
            const companyId = select.value;
            box.textContent = '';
            setStatus('');
            if (!companyId) {
                box.textContent = 'Select an insurance company first.';
                return;
            }
            box.textContent = 'Loading recipients...';
            try {
                const recipients = asList(await request(
                    `/api/insurance-company-rfq/companies/${encodeURIComponent(companyId)}/recipients`));
                box.replaceChildren();
                if (!recipients.length) {
                    box.textContent = 'No active recipients found for this company.';
                    return;
                }
                recipients.forEach(recipient => {
                    const recipientLoginId = pickValue(recipient, 'loginId');
                    if (recipientLoginId === '' || recipientLoginId == null) return;
                    const email = pickValue(recipient, 'email', 'loginEmail');
                    const userName = pickValue(recipient, 'userName', 'loginName');

                    const label = document.createElement('label');
                    const checkbox = document.createElement('input');
                    checkbox.type = 'checkbox';
                    checkbox.className = 'insurance-company-recipient';
                    checkbox.value = String(recipientLoginId);
                    checkbox.dataset.email = String(email || '');
                    checkbox.dataset.loginPassword = String(pickValue(recipient, 'loginPassword') || '');
                    checkbox.dataset.portalUrl = String(pickValue(recipient, 'portalUrl') || '');
                    checkbox.dataset.loginName = String(userName || '');
                    const text = document.createElement('span');
                    text.textContent = `${userName || recipientLoginId} (${email || 'No email'})`;
                    label.append(checkbox, text);
                    box.appendChild(label);
                });
                if (!box.children.length)
                    box.textContent = 'No valid recipient records found.';
            } catch (error) {
                console.error('Marine recipient loading error:', error);
                box.textContent = 'Unable to load recipients.';
                setStatus(error.message);
            }
        }

        async function sendRfq() {
            const companyId = Number(select.value || 0);
            const selected = Array.from(box.querySelectorAll('.insurance-company-recipient:checked'));
            const recipientLoginIds = selected.map(cb => Number(cb.value));
            const emails = selected.map(cb => String(cb.dataset.email || '').trim());

            if (!companyId) { setStatus('Please select an insurance company.'); return; }
            if (!selected.length || emails.some(email => !email)) {
                setStatus('Please select valid recipients with email addresses.');
                return;
            }
            if (!quoteId || !quotationId) { setStatus('Quote ID or Quotation ID is missing.'); return; }
            if (!loginId || !getJwtToken()) {
                setStatus('Application session expired. Please login again.');
                return;
            }

            sendButton.disabled = true;
            sendButton.firstElementChild.textContent = 'Sending...';
            try {
                const accessToken = await getMarineMailToken();

                const files = [
                    await fetchMarineSlipFile(quoteId, quotationId, 'xlsx'),
                    await fetchMarineSlipFile(quoteId, quotationId, 'pdf')
                ];
                const totalBytes = files.reduce((total, file) => total + file.blob.size, 0);
                if (totalBytes > 2.5 * 1024 * 1024)
                    throw new Error('Excel and PDF attachments exceed 2.5 MB.');
                const attachments = [];
                for (const file of files) {
                    attachments.push({
                        '@odata.type': '#microsoft.graph.fileAttachment',
                        name: file.name,
                        contentType: file.contentType,
                        contentBytes: await blobToBase64(file.blob)
                    });
                }

                const quoteNumber = marineQuoteNumber || String(quoteId);
                const portalUrl = selected[0].dataset.portalUrl || '';
                const names = selected.map(cb => cb.dataset.loginName).filter(Boolean);
                const passwords = selected.map(cb => cb.dataset.loginPassword).filter(Boolean);
                const body =
                    'Dear Insurance Company,\n\n' +
                    'Please find attached the Marine quotation slip for your review.\n\n' +
                    `Quote Number: ${quoteNumber}\n\n` +
                    `Insurance Company Portal: ${portalUrl || 'Please contact Arron Insurance Brokers for the portal link.'}\n` +
                    `Login ID(s): ${names.length ? names.join(', ') : 'Please contact Arron Insurance Brokers.'}\n` +
                    `Login Password(s): ${passwords.length ? passwords.join(', ') : 'Please contact Arron Insurance Brokers.'}\n\n` +
                    'Please log in to the portal to review the RFQ.\n\n' +
                    'Regards,\nAdani Insurance ';

                const graph = await fetch('https://graph.microsoft.com/v1.0/me/sendMail', {
                    method: 'POST',
                    headers: { Authorization: `Bearer ${accessToken}`, 'Content-Type': 'application/json' },
                    body: JSON.stringify({
                        message: {
                            subject: `Marine RFQ - ${quoteNumber}`,
                            body: { contentType: 'Text', content: body },
                            toRecipients: emails.map(address => ({ emailAddress: { address } })),
                            attachments
                        },
                        saveToSentItems: true
                    })
                });
                if (!graph.ok) {
                    const detail = await graph.text();
                    throw new Error(`Microsoft Graph sendMail failed (${graph.status}): ${detail.substring(0, 700)}`);
                }

                const assign = await fetch('/api/insurance-company-rfq/assign', {
                    method: 'POST',
                    headers: {
                        'Content-Type': 'application/json',
                        'Authorization': `Bearer ${getJwtToken()}`,
                        'X-Login-Id': loginId
                    },
                    body: JSON.stringify({
                        quoteId: Number(quoteId),
                        quotationId: Number(quotationId),
                        companyId,
                        productCode: 'MARINE',
                        recipientLoginIds
                    })
                });
                const assignResult = await assign.json().catch(() => ({}));
                if (!assign.ok) {
                    throw new Error(`Email sent, but assignment saving failed: ${assignResult.message || assign.status}`);
                }

                const okText = 'Marine RFQ email sent and assignment saved successfully.';
                setStatus(okText);
                if (window.Swal) {
                    await Swal.fire({
                        icon: 'success',
                        title: 'RFQ Sent Successfully',
                        text: okText,
                        confirmButtonColor: '#2a6ab1'
                    });
                } else {
                    alert(okText);
                }
                closePopup();
            } catch (error) {
                console.error('Marine Send RFQ error:', error);
                setStatus(error.message || 'Unable to send Marine RFQ.');
                alert(error.message || 'Unable to send Marine RFQ.');
            } finally {
                sendButton.disabled = false;
                sendButton.firstElementChild.textContent = 'Send RFQ';
            }
        }

        openButton.addEventListener('click', openPopup);
        $('closeInsuranceCompanyPopup').addEventListener('click', closePopup);
        $('cancelInsuranceCompanyPopup').addEventListener('click', closePopup);
        overlay.addEventListener('click', event => { if (event.target === overlay) closePopup(); });
        document.addEventListener('keydown', event => {
            if (event.key === 'Escape' && !overlay.hidden) closePopup();
        });
        select.addEventListener('change', loadRecipients);
        $('insuranceCompanySelectAll').addEventListener('click', () => {
            const boxes = box.querySelectorAll('.insurance-company-recipient');
            const all = boxes.length > 0 && Array.from(boxes).every(cb => cb.checked);
            boxes.forEach(cb => { cb.checked = !all; });
        });
        sendButton.addEventListener('click', sendRfq);
    }

    function bindActions(quoteId, quotationId) {
        document.querySelectorAll('[data-action^="export-"]').forEach(button => {
            button.addEventListener('click', () => {
                const format = {
                    'export-excel': 'xlsx',
                    'export-word': 'doc',
                    'export-pdf': 'pdf'
                }[button.dataset.action];
                if (format)
                    void downloadExport(button, quoteId, quotationId, format);
            });
        });
        $('printSlip').addEventListener('click', () => window.print());
        const connectButton = $('connectMicrosoft365Button');

        if (connectButton) {
            connectButton.addEventListener('click', connectMarineMicrosoft365);
        }
        $('openMail').addEventListener('click', openMail);
        const insuredButton = $('openSendToInsured');
        if (insuredButton)
            insuredButton.addEventListener('click', () => openSendToInsured(quoteId, quotationId));
        bindInsuranceCompanyDialog(quoteId, quotationId);
        $('closeMail').addEventListener('click', closeMail);
        $('cancelMail').addEventListener('click', closeMail);
        $('mailOverlay').addEventListener('click', closeMail);
        ['mailTo', 'mailCc'].forEach(id => {
            $(id).addEventListener('input', searchEmailRecipients);
        });
        $('mailForm').addEventListener('submit', event => {
            event.preventDefault();
            void sendMail(quoteId, quotationId);
        });
        $('mailMessage').addEventListener('input', resizeMailMessage);
        resizeMailMessage();
        document.querySelectorAll('[data-remove-attachment]').forEach(button => {
            button.addEventListener('click', () => {
                const type = button.dataset.removeAttachment;
                $(`${type}Attachment`).hidden = true;
            });
        });
        document.addEventListener('keydown', event => {
            if (event.key === 'Escape' && !$('mailDialog').hidden)
                closeMail();
        });
    }

    function openMail() {
        ensureMarineUploadUi();
        renderMarineUploadDocuments();
        $('excelAttachment').hidden = false;
        $('pdfAttachment').hidden = false;
        $('mailMessageStatus').hidden = true;
        $('mailMessageStatus').textContent = '';
        $('mailMessageStatus').classList.remove('success');
        $('mailDialog').hidden = false;
        $('mailOverlay').hidden = false;
        resizeMailMessage();
        $('mailTo').focus();
    }

    function closeMail() {
        emailSearchStates.forEach(state => {
            window.clearTimeout(state.timer);
            state.controller?.abort();
        });
        emailSearchStates.clear();
        ['mailTo', 'mailCc'].forEach(id => {
            $(`${id}Suggestions`).hidden = true;
            $(id).setAttribute('aria-expanded', 'false');
        });
        $('mailDialog').hidden = true;
        $('mailOverlay').hidden = true;
    }

    function searchEmailRecipients(event) {
        const input = event.currentTarget;
        const list = $(`${input.id}Suggestions`);
        const state = emailSearchStates.get(input.id) || {};
        window.clearTimeout(state.timer);
        state.controller?.abort();
        state.controller = null;
        emailSearchStates.set(input.id, state);

        const searchTerm = input.value.split(/[;,]/).pop().trim();
        list.replaceChildren();
        list.hidden = true;
        input.setAttribute('aria-expanded', 'false');
        if (searchTerm.length < 2)
            return;

        const cacheKey = searchTerm.toLocaleLowerCase();
        if (emailRecipientCache.has(cacheKey)) {
            renderEmailSuggestions(input, emailRecipientCache.get(cacheKey), searchTerm);
            return;
        }

        state.timer = window.setTimeout(async () => {
            state.controller = new AbortController();
            try {
                const recipients = await request(
                    `/api/cgl/email-recipients?searchTerm=${encodeURIComponent(searchTerm)}`,
                    { signal: state.controller.signal });
                if (input.value.split(/[;,]/).pop().trim().toLocaleLowerCase() !== cacheKey)
                    return;
                emailRecipientCache.set(cacheKey, recipients);
                if (emailRecipientCache.size > 50)
                    emailRecipientCache.delete(emailRecipientCache.keys().next().value);
                renderEmailSuggestions(input, recipients, searchTerm);
            } catch (error) {
                if (error.name !== 'AbortError')
                    renderEmailSuggestionMessage(input, 'Unable to search email recipients.');
            }
        }, 450);
        emailSearchStates.set(input.id, state);
    }

    function renderEmailSuggestions(input, recipients, searchTerm) {
        const list = $(`${input.id}Suggestions`);
        list.replaceChildren();

        // Some recipient APIs return one address per row; others return a
        // comma/semicolon-separated list. Expand both formats into individual
        // addresses so selecting a group adds every member to the To/CC input.
        const normalized = [];
        (Array.isArray(recipients) ? recipients : []).forEach(recipient => {
            const rawAddresses = recipient.emailAddress ?? recipient.EmailAddress ??
                recipient.email ?? recipient.Email ?? '';
            const groupName = String(recipient.groupName ?? recipient.GroupName ?? '').trim();
            const displayName = String(recipient.displayName ?? recipient.DisplayName ?? '').trim();
            String(rawAddresses).split(/[;,]/).map(address => address.trim())
                .filter(Boolean).forEach(emailAddress => {
                    if (/^[^\s@,;]+@[^\s@,;]+\.[^\s@,;]+$/.test(emailAddress)) {
                        normalized.push({ emailAddress, groupName, displayName });
                    }
                });
        });

        const groups = new Map();
        normalized.forEach(recipient => {
            const name = recipient.groupName;
            const key = name.toLocaleLowerCase();
            // Do not require the group name itself to contain the search text:
            // the API may have matched a member's name/email instead.
            if (!key) return;
            if (!groups.has(key))
                groups.set(key, { name, addresses: new Map() });
            groups.get(key).addresses.set(
                recipient.emailAddress.toLocaleLowerCase(), recipient.emailAddress);
        });

        groups.forEach(group => addEmailSuggestion(
            input,
            `Group: ${group.name}`,
            `${group.addresses.size} email recipient(s)`,
            () => addSelectedRecipients(input, [...group.addresses.values()], group.name)));

        const uniqueRecipients = new Map();
        normalized.forEach(recipient => {
            const key = recipient.emailAddress.toLocaleLowerCase();
            if (!uniqueRecipients.has(key)) uniqueRecipients.set(key, recipient);
        });
        uniqueRecipients.forEach(recipient => addEmailSuggestion(
            input,
            recipient.displayName
                ? `${recipient.displayName} <${recipient.emailAddress}>`
                : recipient.emailAddress,
            recipient.groupName,
            () => addSelectedRecipients(input, [recipient.emailAddress], null)));

        if (!list.childElementCount)
            renderEmailSuggestionMessage(input, 'No matching email recipients found.');
        else
            showEmailSuggestions(input, list);
    }

    function addEmailSuggestion(input, label, detail, onSelect) {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = 'mail-suggestion';
        button.setAttribute('role', 'option');
        const title = document.createElement('strong');
        title.textContent = label;
        button.appendChild(title);
        if (detail) {
            const description = document.createElement('small');
            description.textContent = detail;
            button.appendChild(description);
        }
        button.addEventListener('click', onSelect);
        $(`${input.id}Suggestions`).appendChild(button);
        showEmailSuggestions(input, $(`${input.id}Suggestions`));
    }

    function renderEmailSuggestionMessage(input, message) {
        const list = $(`${input.id}Suggestions`);
        list.replaceChildren();
        const text = document.createElement('div');
        text.className = 'mail-suggestion';
        text.textContent = message;
        list.appendChild(text);
        showEmailSuggestions(input, list);
    }

    function showEmailSuggestions(input, list) {
        list.hidden = false;
        input.setAttribute('aria-expanded', 'true');
    }

    function addSelectedRecipients(input, addresses, groupName = null) {
        const value = input.value;
        const separatorIndex = Math.max(value.lastIndexOf(';'), value.lastIndexOf(','));
        const precedingRecipients = separatorIndex < 0
            ? []
            : value.slice(0, separatorIndex)
                .split(/[;,]/)
                .map(address => address.trim())
                .filter(Boolean);
        const recipients = new Map();

        // Preserve recipients already typed/selected and their existing group mapping.
        precedingRecipients.forEach(address => {
            const normalized = String(address || '').trim();
            if (!normalized) return;
            recipients.set(normalized.toLocaleLowerCase(), normalized);
        });

        // Only the newly selected addresses get the selected group mapping.
        (addresses || []).forEach(address => {
            const normalized = String(address || '').trim();
            if (!normalized) return;
            const key = normalized.toLocaleLowerCase();
            recipients.set(key, normalized);

            if (input.id === 'mailTo') {
                if (groupName) {
                    selectedRecipientGroups.set(key, groupName);
                } else {
                    // A single-recipient suggestion is an individual recipient;
                    // do not alter mappings for recipients already in the input.
                    selectedRecipientGroups.delete(key);
                }
            }
        });
        input.value = recipients.size ? `${[...recipients.values()].join('; ')}; ` : '';
        $(`${input.id}Suggestions`).hidden = true;
        input.setAttribute('aria-expanded', 'false');
        input.focus();
    }

    function showNotice(message, isSuccess = false) {
        $('slipNotice').textContent = message;
        $('slipNotice').classList.toggle('success', isSuccess);
        $('slipNotice').hidden = false;
    }

    function setPageProgress(isVisible, text = 'Loading...') {
        $('pageProgress').hidden = !isVisible;
        $('pageProgressText').textContent = text;
        document.querySelector('.marine-slip-page').setAttribute('aria-busy', String(isVisible));
    }

    async function downloadExport(button, quoteId, quotationId, format) {
        const url = `/api/marine/slips/${encodeURIComponent(quoteId)}/export` +
            `?quotationId=${encodeURIComponent(quotationId)}&format=${encodeURIComponent(format)}`;
        button.disabled = true;
        $('slipNotice').hidden = true;
        try {
            // const response = await fetch(url, { headers: { 'X-Login-Id': loginId } });

            const token = getJwtToken();

            if (!token) {
                sessionStorage.clear();
                localStorage.removeItem('authToken');
                window.location.replace('/AdminLogin.html');
                return;
            }

            const response = await fetch(url, {
                headers: {
                    'Authorization': `Bearer ${token}`,
                    'X-Login-Id': loginId
                }
            });

            if (response.status === 401) {
                sessionStorage.clear();
                localStorage.removeItem('authToken');
                window.location.replace('/AdminLogin.html');
                return;
            }

            if (!response.ok) {
                const body = await response.json().catch(() => null);
                throw new Error(body?.message || body?.title || `Export failed (${response.status}).`);
            }

            const blob = await response.blob();
            if (blob.size === 0)
                throw new Error(`The ${format.toUpperCase()} document is empty.`);

            const disposition = response.headers.get('Content-Disposition') || '';
            const fileName = getExportFileName(disposition, quoteId, format);
            const link = document.createElement('a');
            const objectUrl = URL.createObjectURL(blob);
            link.href = objectUrl;
            link.download = fileName;
            document.body.appendChild(link);
            link.click();
            link.remove();
            window.setTimeout(() => URL.revokeObjectURL(objectUrl), 1000);
            const formatName = format === 'xlsx' ? 'Excel workbook' :
                format === 'doc' ? 'Word document' : 'PDF document';
            showNotice(`${formatName} downloaded.`, true);
        } catch (error) {
            showNotice(`Unable to export the Marine slip: ${error.message}`);
        } finally {
            button.disabled = false;
        }
    }

    function getExportFileName(disposition, quoteId, format) {
        const encodedName = /filename\*=UTF-8''([^;]+)/i.exec(disposition)?.[1];
        const plainName = /filename="?([^";]+)"?/i.exec(disposition)?.[1];
        const fileIdentifier = marineQuoteNumber || String(quoteId);
        const fallbackFileName = `Marine_GenerateSlip_${fileIdentifier}.${format}`;
        if (encodedName) {
            try {
                return decodeURIComponent(encodedName);
            } catch {
                return fallbackFileName;
            }
        }
        return plainName || fallbackFileName;
    }

    function resizeMailMessage() {
        const message = $('mailMessage');
        message.style.height = 'auto';
        message.style.height = `${message.scrollHeight}px`;
    }



    function ensureMarineUploadUi() {
        const pdfAttachment = $('pdfAttachment');
        const anchor = pdfAttachment?.parentElement;
        if (!anchor || $('marineUploadDocuments')) return;

        const wrap = document.createElement('div');
        wrap.id = 'marineUploadDocumentsWrap';
        wrap.style.cssText = 'display:inline-flex;align-items:flex-start;flex-wrap:wrap;gap:8px;width:fit-content;max-width:100%;margin:8px 0;padding:8px;border:1px dashed #b8cce5;border-radius:6px;background:#f8fbff;box-sizing:border-box;';
        const button = document.createElement('button');
        button.type = 'button';
        button.id = 'marineUploadDocuments';
        button.textContent = '+ Browse & Upload Document';
        button.style.cssText = 'display:inline-flex;align-items:center;justify-content:center;min-height:38px;padding:7px 12px;border:1px solid #2867b2;border-radius:5px;background:#fff;color:#2867b2;font-size:12px;font-weight:600;line-height:1.25;white-space:normal;cursor:pointer;';
        const input = document.createElement('input');
        input.type = 'file';
        input.id = 'marineUploadDocumentsInput';
        input.multiple = true;
        input.accept = '.pdf,.xls,.xlsx,.doc,.docx,.jpg,.jpeg,.png,.txt,.csv';
        input.hidden = true;
        const list = document.createElement('div');
        list.id = 'marineUploadDocumentsList';
        list.style.cssText = 'display:flex;flex:1 0 100%;flex-direction:column;gap:5px;width:100%;max-width:100%;margin-top:2px;';
        const help = document.createElement('small');
        help.textContent = 'Select documents to attach with the quotation.';
        help.style.cssText = 'display:inline-block;align-self:center;max-width:110px;color:#64748b;font-size:11px;line-height:1.25;';
        wrap.append(button, input, help, list);
        anchor.insertAdjacentElement('afterend', wrap);
        button.addEventListener('click', () => input.click());
        input.addEventListener('change', () => {
            Array.from(input.files || []).forEach(file => {
                const key = `${file.name}:${file.size}:${file.lastModified}`;
                if (!marineUploadedDocuments.some(item => item.key === key))
                    marineUploadedDocuments.push({ key, file });
            });
            input.value = '';
            renderMarineUploadDocuments();
        });
    }

    function renderMarineUploadDocuments() {
        const list = $('marineUploadDocumentsList');
        if (!list) return;
        list.replaceChildren();
        marineUploadedDocuments.forEach(item => {
            const row = document.createElement('div');
            row.style.cssText = 'display:flex;align-items:center;justify-content:space-between;gap:8px;padding:5px 8px;border:1px solid #dbe4ef;border-radius:4px;background:#fff;font-size:12px;';
            const name = document.createElement('span');
            name.textContent = item.file.name;
            name.style.cssText = 'overflow-wrap:anywhere;';
            const remove = document.createElement('button');
            remove.type = 'button'; remove.textContent = '×'; remove.title = 'Remove file';
            remove.style.cssText = 'border:0;background:transparent;color:#b42318;font-size:17px;font-weight:bold;cursor:pointer;';
            remove.addEventListener('click', () => {
                marineUploadedDocuments = marineUploadedDocuments.filter(f => f.key !== item.key);
                renderMarineUploadDocuments();
            });
            row.append(name, remove); list.appendChild(row);
        });
    }

    async function sendMail(quoteId, quotationId) {
        const sendButton = $('sendMailButton');
        const to = $('mailTo').value.trim().replace(/[;,]\s*$/, '');
        const cc = $('mailCc').value.trim().replace(/[;,]\s*$/, '');
        const subject = $('mailSubject').value.trim();
        const body = $('mailMessage').value;

        const attachExcel = !$('excelAttachment').hidden;
        const attachPdf = !$('pdfAttachment').hidden;

        const normalizeEmails = value =>
            value.split(/[;,]/).map(email => email.trim()).filter(Boolean);

        const toEmails = normalizeEmails(to);
        const ccEmails = normalizeEmails(cc);
        const validEmail = /^[^\s@,;]+@[^\s@,;]+\.[^\s@,;]+$/;

        if (!toEmails.length) {
            showMailError('Enter at least one recipient.');
            return;
        }

        if (!subject) {
            showMailError('Subject is required.');
            return;
        }

        if (![...toEmails, ...ccEmails].every(email => validEmail.test(email))) {
            showMailError('Please enter valid email addresses in To and CC.');
            return;
        }

        const toSet = new Set(toEmails.map(email => email.toLowerCase()));
        if (ccEmails.some(email => toSet.has(email.toLowerCase()))) {
            showMailError('The same email address cannot be in both To and CC.');
            return;
        }

        if (!attachExcel && !attachPdf) {
            showMailError('Select at least one attachment.');
            return;
        }

        sendButton.disabled = true;
        sendButton.textContent = 'Sending Mail...';

        try {
            const msal = await resolveMarineMsalInstance();

            let account = msal.getActiveAccount();
            if (!account) account = msal.getAllAccounts()[0] || null;

            if (!account) {
                const result = await msal.loginPopup({
                    scopes: ['User.Read', 'Mail.Send']
                });
                account = result.account;
                if (account) msal.setActiveAccount(account);
            }

            if (!account) {
                throw new Error('Microsoft 365 sign-in was not completed.');
            }

            let tokenResult;
            try {
                tokenResult = await msal.acquireTokenSilent({
                    account,
                    scopes: ['User.Read', 'Mail.Send']
                });
            } catch {
                tokenResult = await msal.acquireTokenPopup({
                    account,
                    scopes: ['User.Read', 'Mail.Send']
                });
            }

            if (!tokenResult?.accessToken) {
                throw new Error('Unable to obtain Microsoft Graph access token.');
            }

            const jwt = getJwtToken();
            if (!jwt || !loginId) {
                throw new Error('Application session expired. Please log in again.');
            }

            const formats = [
                ...(attachExcel ? ['xlsx'] : []),
                ...(attachPdf ? ['pdf'] : [])
            ];

            const attachments = [];

            for (const format of formats) {
                const url =
                    `/api/marine/slips/${encodeURIComponent(quoteId)}/export` +
                    `?quotationId=${encodeURIComponent(quotationId)}` +
                    `&format=${encodeURIComponent(format)}`;

                const response = await fetch(url, {
                    headers: {
                        Authorization: `Bearer ${jwt}`,
                        'X-Login-Id': loginId
                    }
                });

                if (!response.ok) {
                    const result = await response.json().catch(() => null);
                    throw new Error(
                        result?.message || result?.title ||
                        `${format.toUpperCase()} export failed (${response.status}).`
                    );
                }

                const blob = await response.blob();
                if (!blob.size) {
                    throw new Error(`${format.toUpperCase()} attachment is empty.`);
                }

                attachments.push({
                    name: getExportFileName(
                        response.headers.get('Content-Disposition') || '',
                        quoteId,
                        format
                    ),
                    contentType: format === 'xlsx'
                        ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
                        : 'application/pdf',
                    contentBytes: await new Promise((resolve, reject) => {
                        const reader = new FileReader();
                        reader.onload = () =>
                            resolve(reader.result.split(',')[1]);
                        reader.onerror = () =>
                            reject(new Error('Unable to read attachment.'));
                        reader.readAsDataURL(blob);
                    })
                });
            }

            for (const item of marineUploadedDocuments) {
                const file = item.file;
                const contentBytes = await new Promise((resolve, reject) => {
                    const reader = new FileReader();
                    reader.onload = () => resolve(String(reader.result).split(',')[1]);
                    reader.onerror = () => reject(new Error(`Unable to read ${file.name}.`));
                    reader.readAsDataURL(file);
                });
                attachments.push({
                    name: file.name,
                    contentType: file.type || 'application/octet-stream',
                    contentBytes
                });
            }

            // Simple Graph sendMail supports small messages only.
            const totalBytes = attachments.reduce(
                (sum, file) => sum + Math.floor(file.contentBytes.length * 3 / 4),
                0
            );

            if (totalBytes > 2.5 * 1024 * 1024) {
                throw new Error(
                    'Excel, PDF, and uploaded documents exceed 2.5 MB. Please reduce the file sizes before sending.'
                );
            }

            const graphUrl = 'https://graph.microsoft.com/v1.0/me/sendMail';
            const graphAttachments = attachments.map(file => ({
                '@odata.type': '#microsoft.graph.fileAttachment',
                name: file.name,
                contentType: file.contentType,
                contentBytes: file.contentBytes
            }));

            async function sendGraphMessage(message) {
                const response = await fetch(graphUrl, {
                    method: 'POST',
                    headers: {
                        Authorization: `Bearer ${tokenResult.accessToken}`,
                        'Content-Type': 'application/json'
                    },
                    body: JSON.stringify({
                        message: { ...message, attachments: graphAttachments },
                        saveToSentItems: true
                    })
                });
                if (!response.ok) {
                    const detail = (await response.text()).slice(0, 700);
                    throw new Error(`Microsoft Graph sendMail failed (${response.status}): ${detail}`);
                }
            }

            // Send each selected To group separately to keep other groups private.
            // CC recipients are actual CC recipients on every group email.
            const groupBuckets = new Map();
            toEmails.forEach(address => {
                const groupName = selectedRecipientGroups.get(address.toLocaleLowerCase()) ||
                    `Individual:${address.toLocaleLowerCase()}`;
                if (!groupBuckets.has(groupName)) groupBuckets.set(groupName, []);
                groupBuckets.get(groupName).push(address);
            });

            let sentGroupCount = 0;
            for (const [groupName, groupEmails] of groupBuckets.entries()) {
                const groupSet = new Set(groupEmails.map(address => address.toLocaleLowerCase()));
                await sendGraphMessage({
                    subject,
                    body: { contentType: 'Text', content: body },
                    toRecipients: groupEmails.map(address => ({
                        emailAddress: { address }
                    })),
                    ccRecipients: ccEmails
                        .filter(address => !groupSet.has(address.toLocaleLowerCase()))
                        .map(address => ({ emailAddress: { address } })),
                    bccRecipients: []
                });
                sentGroupCount++;
            }

            // Send one additional copy to the CC recipients with the complete To list
            // in the body. This does not expose other groups' addresses to To recipients
            // and avoids sending duplicate messages to the original To recipients.
            if (ccEmails.length) {
                const allToList = toEmails.map(address => `- ${address}`).join('\\n');
                const ccSummaryBody =
                    `${body}\\n\\n------------------------------\\n` +
                    `All To recipients selected for this quotation:\\n${allToList}`;
                await sendGraphMessage({
                    subject: `${subject} — To Recipients Summary`,
                    body: { contentType: 'Text', content: ccSummaryBody },
                    toRecipients: ccEmails.map(address => ({
                        emailAddress: { address }
                    })),
                    ccRecipients: [],
                    bccRecipients: []
                });
            }

            closeMail();

            if (window.Swal) {
                await Swal.fire({
                    icon: 'success',
                    title: 'Mail Sent Successfully',
                    text: `Marine quotation email sent in ${sentGroupCount} group-wise message(s). CC recipients also received a separate To-recipient summary.`,
                    confirmButtonColor: '#2a6ab1'
                });
            } else {
                alert(`Marine quotation email sent in ${sentGroupCount} group-wise message(s). CC recipients also received a To-recipient summary.`);
            }
        } catch (error) {
            console.error('Marine direct email error:', error);
            showMailError(error.message || 'Unable to send the email.');
        } finally {
            sendButton.disabled = false;
            sendButton.textContent = 'Send Mail';
        }
    }


    async function sendMailOld(quoteId, quotationId) {
        const status = $('mailMessageStatus');
        const sendButton = $('sendMailButton');
        const to = $('mailTo').value.trim().replace(/[;,]\s*$/, '');
        const cc = $('mailCc').value.trim().replace(/[;,]\s*$/, '');
        const subject = $('mailSubject').value.trim();
        const attachExcel = !$('excelAttachment').hidden;
        const attachPdf = !$('pdfAttachment').hidden;
        status.hidden = true;

        if (!to) {
            showMailError('Enter at least one recipient or select a group.');
            $('mailTo').focus();
            return;
        }
        if (!subject) {
            showMailError('Subject is required.');
            $('mailSubject').focus();
            return;
        }
        if (!window.OutlookDraft.areValidAddresses(to) ||
            !window.OutlookDraft.areValidAddresses(cc)) {
            showMailError('Please enter valid email addresses in To and CC.');
            return;
        }
        if (!attachExcel && !attachPdf) {
            showMailError('Keep at least one attachment or cancel sending.');
            return;
        }

        status.hidden = false;
        status.classList.remove('success');
        status.textContent = 'Signing in and preparing Outlook draft...';
        sendButton.disabled = true;
        sendButton.textContent = 'Preparing Outlook draft...';
        const attachments = [];
        let draftWindow = null;

        try {
            draftWindow = window.OutlookDraft.openDraftWindow();
            const accessToken = await window.OutlookDraft.acquireGraphAccessToken();
            const formats = [
                ...(attachExcel ? ['xlsx'] : []),
                ...(attachPdf ? ['pdf'] : [])
            ];
            // for (const format of formats) {
            //     const url = `/api/marine/slips/${encodeURIComponent(quoteId)}/export` +
            //         `?quotationId=${encodeURIComponent(quotationId)}&format=${format}`;
            //     const fileIdentifier = marineQuoteNumber || String(quoteId);
            //     const fallbackFileName = `Marine_GenerateSlip_${fileIdentifier}.${format}`;
            //     attachments.push(await window.OutlookDraft.fetchDocument(
            //         url,
            //         loginId,
            //         fallbackFileName));
            // }

            for (const format of formats) {
                const url = `/api/marine/slips/${encodeURIComponent(quoteId)}/export` +
                    `?quotationId=${encodeURIComponent(quotationId)}&format=${format}`;

                const fileIdentifier = marineQuoteNumber || String(quoteId);
                const fallbackFileName = `Marine_GenerateSlip_${fileIdentifier}.${format}`;

                const token = getJwtToken();

                if (!token) {
                    throw new Error('Login token is missing. Please log in again.');
                }

                // attachments.push(await window.OutlookDraft.fetchDocument(
                //     url,
                //     loginId,
                //     fallbackFileName,
                //     token
                // ));

                attachments.push(await window.OutlookDraft.fetchDocument(
                    url,
                    loginId,
                    fallbackFileName,
                    getJwtToken()
                ));
            }

            const draft = await window.OutlookDraft.createOutlookDraft(accessToken, {
                to,
                cc,
                subject,
                body: $('mailMessage').value,
                attachments
            });
            closeMail();
            window.OutlookDraft.showDraftReady(attachments, draft, draftWindow);
        } catch (error) {
            window.OutlookDraft.closeDraftWindow(draftWindow);
            showMailError(error.message || 'Unable to prepare the Outlook draft.');
        } finally {
            sendButton.disabled = false;
            sendButton.textContent = 'Create Outlook Draft';
        }
    }

    function showMailError(message) {
        const status = $('mailMessageStatus');
        status.classList.remove('success');
        status.textContent = message;
        status.hidden = false;
    }
})();