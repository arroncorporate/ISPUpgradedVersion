/* Engineering (Above) - Insurance Company Comparison (AddToCompare.html).
   Same page as the PEEI / Marine comparison (same layout, same CSS, same code flow); only the data is EAR.
   Opened by "Add to Compare" on the Premium Calculation page: AddToCompare.html?Info=..&quoteId=..&quotationId=..
   Data (all existing EAR endpoints - nothing new in the database):
          GET /EngineeringAboveGenerateSlip/RfqComparison   (insurer responses - same JSON contract as /api/peei/rfq-comparison)
          GET /EngineeringAboveGenerateSlip/CompareData     (what the quotation asks for: premium, add-ons, clauses, deductibles ...)
          GET /api/insurance-company-rfq/companies          (insurance company names) */
(function () {
    'use strict';

    var params = new URLSearchParams(window.location.search);
    var quotationId = Number(params.get('quotationId') || 0);
    var quoteId = Number(params.get('quoteId') || params.get('quoteid') || 0);
    var productId = Number(params.get('productId') || params.get('Info') || params.get('info') || 0);
    var BASE = '/EngineeringAboveGenerateSlip/';

    var content = document.getElementById('comparisonContent');
    var previousResponseIds = new Set();
    var firstLoad = true;
    var notice = '';

    // ---------- helpers ----------
    function loginId() { return Number(sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || 0); }
    function authHeaders() {
        var token = (sessionStorage.getItem('authToken') || sessionStorage.getItem('token') ||
            localStorage.getItem('authToken') || localStorage.getItem('token') || '').replace(/^Bearer\s+/i, '').trim();
        var h = { 'Content-Type': 'application/json' };
        if (loginId() > 0) { h['X-Login-Id'] = String(loginId()); }
        if (token) { h['Authorization'] = 'Bearer ' + token; }
        return h;
    }
    function esc(v) {
        return String(v == null ? '' : v).replace(/[&<>"']/g, function (c) {
            return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
        });
    }
    function pick(obj) {
        if (!obj || typeof obj !== 'object') { return undefined; }
        for (var i = 1; i < arguments.length; i++) {
            var n = String(arguments[i]).toLowerCase();
            var k = Object.keys(obj).find(function (x) { return x.toLowerCase() === n; });
            if (k && obj[k] !== null && obj[k] !== undefined) { return obj[k]; }
        }
        return undefined;
    }
    function norm(t) { return String(t == null ? '' : t).toLowerCase().replace(/\s+/g, ' ').trim(); }
    function fmtDate(v) {
        if (!v) { return ''; }
        var d = new Date(v);
        if (isNaN(d.getTime())) { return ''; }
        var p = function (n) { return (n < 10 ? '0' : '') + n; };
        return p(d.getDate()) + '/' + p(d.getMonth() + 1) + '/' + d.getFullYear() + ' ' + p(d.getHours()) + ':' + p(d.getMinutes());
    }

    async function getJson(url) {
        var res = await fetch(url, { method: 'GET', headers: authHeaders(), cache: 'no-store', credentials: 'same-origin' });
        if (res.status === 401) {
            sessionStorage.removeItem('authToken'); localStorage.removeItem('authToken');
            window.location.replace('/AdminLogin.html');
            throw new Error('Login session expired. Please login again.');
        }
        var body = await res.json().catch(function () { return {}; });
        if (!res.ok) { var err = new Error(body.message || body.title || ('Request failed (' + res.status + ').')); err.status = res.status; throw err; }
        return body;
    }

    // the section codes come from the insurer portal (EAR_ADDON / EAR_CLAUSE / EAR_DEDUCTIBLE / EAR_SPECIAL_CONDITION ...): group by meaning
    function classOf(sectionCode) {
        var s = String(sectionCode || '').toUpperCase();
        if (s.indexOf('ADDON') >= 0 || s.indexOf('ADD_ON') >= 0) { return 'addon'; }
        if (s.indexOf('CLAUSE') >= 0) { return 'clause'; }
        if (s.indexOf('DEDUCT') >= 0) { return 'deductible'; }
        if (s.indexOf('EXCLUS') >= 0) { return 'exclusion'; }
        if (s.indexOf('SPECIAL') >= 0 || s.indexOf('CONDITION') >= 0) { return 'special'; }
        return 'other';
    }
    var SECTIONS = [
        { cls: 'addon', title: 'Add-on Covers' },
        { cls: 'clause', title: 'Clauses' },
        { cls: 'deductible', title: 'Deductibles' },
        { cls: 'special', title: 'Special Conditions' },
        { cls: 'exclusion', title: 'Exclusions' },
        { cls: 'other', title: 'Other Terms' }
    ];
    var KEY_PREFIX = { addon: 'ADDON_', clause: 'CLAUSE_', deductible: 'DEDUCTIBLE_', special: 'SPECIAL_', exclusion: 'EXCLUSION_' };

    // ---------- rows = what the broker asked (from the quotation) + any extra item an insurer answered ----------
    function buildRows(slip, companies) {
        var rows = [];
        function add(cls, key, desc, value) { rows.push({ cls: cls, key: key, desc: desc, value: value || '' }); }

        (slip.addons || []).forEach(function (a, i) { add('addon', KEY_PREFIX.addon + (i + 1), pick(a, 'name') || ('Add-on ' + (i + 1)), pick(a, 'value')); });
        (slip.clauses || []).forEach(function (c, i) { add('clause', KEY_PREFIX.clause + (i + 1), pick(c, 'name') || ('Clause ' + (i + 1)), pick(c, 'value')); });
        (slip.deductibles || []).forEach(function (d, i) { add('deductible', KEY_PREFIX.deductible + (i + 1), pick(d, 'description') || ('Deductible ' + (i + 1)), pick(d, 'value')); });
        (slip.specialConditions || []).forEach(function (c, i) { add('special', KEY_PREFIX.special + (i + 1), c); });
        (slip.exclusions || []).forEach(function (c, i) { add('exclusion', KEY_PREFIX.exclusion + (i + 1), c); });

        function known(cls, d) {
            var key = norm(d.itemKey), desc = norm(d.itemDescription);
            return rows.some(function (r) {
                return r.cls === cls && (norm(r.key) === key || (desc && norm(r.desc) === desc));
            });
        }
        companies.forEach(function (co) {
            (co.details || []).forEach(function (d) {
                var cls = classOf(d.sectionCode);
                if (!d.itemKey && !d.itemDescription) { return; }
                if (!known(cls, d)) { add(cls, d.itemKey || '', d.itemDescription || d.itemKey); }
            });
        });
        return rows;
    }

    function findDetail(co, row) {
        var list = co.details || [];
        var key = norm(row.key), desc = norm(row.desc);
        return list.find(function (d) { return classOf(d.sectionCode) === row.cls && key && norm(d.itemKey) === key; }) ||
            list.find(function (d) { return classOf(d.sectionCode) === row.cls && desc && norm(d.itemDescription) === desc; });
    }

    // ---------- rendering ----------
    function statusOf(d) { return d.agreed === true ? ['Agreed', 'status-agreed'] : d.agreed === false ? ['Not Agreed', 'status-not-agreed'] : ['Pending', 'status-pending']; }

    function cell(co, row, isNew) {
        if (!co.responseId) { return '<td><span class="status status-pending">Awaiting Response</span></td>'; }
        var d = findDetail(co, row);
        if (!d) {
            return '<td class="response-cell"><span class="status status-pending">Not Responded</span>' +
                '<div class="remark-text">No item-wise response submitted.</div></td>';
        }
        var st = statusOf(d);
        var cls = isNew ? 'response-cell new-response'
            : d.agreed === true ? 'response-cell agreed-cell'
                : d.agreed === false ? 'response-cell not-agreed-cell' : 'response-cell';
        return '<td class="' + cls + '"><div class="response-inline"><span class="status ' + st[1] + '">' + st[0] + '</span>' +
            '<div class="remark-text"><strong>Remark:</strong> ' + esc(d.remark || '\u2014') + '</div></div></td>';
    }

    // The Particulars column keeps 30% of the visible width and exactly 3 company columns fit in the
    // remaining 70%. Any further company sits beyond the edge and appears on horizontal scroll.
    var VISIBLE_COMPANIES = 3;

    function tableShell(title, companies, headLabel, bodyHtml) {
        var n = Math.max(companies.length, 1);
        var colPct = 70 / Math.max(Math.min(n, VISIBLE_COMPANIES), 1);
        var totalPct = 30 + colPct * n;
        var firstCol = (30 / totalPct * 100).toFixed(4);
        var otherCol = (colPct / totalPct * 100).toFixed(4);
        var tableWidth = n > VISIBLE_COMPANIES ? 'width:' + totalPct.toFixed(4) + '%;' : '';

        return '<div class="section-title">' + esc(title) + '</div><div class="compare-scroll">' +
            '<table class="compare-table" style="' + tableWidth + 'min-width:' + (260 + n * 220) + 'px">' +
            '<colgroup><col style="width:' + firstCol + '%">' + companies.map(function () { return '<col style="width:' + otherCol + '%">'; }).join('') + '</colgroup>' +
            '<thead><tr><th>' + esc(headLabel) + '</th>' + companies.map(function (c) { return '<th>' + esc(c.companyName) + '</th>'; }).join('') + '</tr></thead>' +
            '<tbody>' + bodyHtml + '</tbody></table></div>';
    }

    function renderSummary(companies) {
        function row(label, fn) {
            return '<tr><td><strong>' + label + '</strong></td>' + companies.map(function (c) {
                return '<td class="response-cell">' + (c.responseId ? fn(c) : 'Awaiting Response') + '</td>';
            }).join('') + '</tr>';
        }
        var body =
            row('Premium incl. GST', function (c) { return '<div class="summary-value">' + esc(c.premiumInclGst || '\u2014') + '</div>'; }) +
            row('Capacity', function (c) { return '<div class="summary-value">' + esc(c.capacity || '\u2014') + '</div>'; }) +
            row('Overall Remark', function (c) { return '<div class="overall-remark">' + esc(c.overallRemark || '\u2014') + '</div>'; }) +
            row('Responded On', function (c) { return '<div class="summary-value">' + esc(fmtDate(c.responseDate) || '\u2014') + '</div>'; });
        return tableShell('Premium & Capacity Comparison', companies, 'Particulars', body);
    }

    function renderSection(sec, rows, companies, newIds) {
        var mine = rows.filter(function (r) { return r.cls === sec.cls; });
        if (!mine.length) { return ''; }
        var body = mine.map(function (r) {
            var value = r.value ? '<div class="item-key">' + esc(r.value) + '</div>' : '';
            return '<tr><td><div class="item-name">' + esc(r.desc || r.key) + '</div>' + value + '</td>' +
                companies.map(function (c) { return cell(c, r, newIds.has(Number(c.responseId))); }).join('') + '</tr>';
        }).join('');
        return tableShell(sec.title, companies, 'Cover / Clause / Condition', body);
    }

    function render(companies, slip) {
        var newIds = new Set();
        companies.forEach(function (c) {
            var id = Number(c.responseId || 0);
            if (id > 0 && !previousResponseIds.has(id) && !firstLoad) { newIds.add(id); }
        });

        if (!companies.length) {
            content.className = '';
            content.innerHTML = (notice ? '<div class="empty-message" style="padding:10px 0">' + esc(notice) + '</div>' : '') +
                '<div class="empty-message">This quotation has not been sent to any insurance company yet.<br>' +
                'Send the RFQ to the insurance companies first.</div>';
            document.getElementById('responseSummary').textContent = '';
            firstLoad = false;
            return;
        }

        var rows = buildRows(slip, companies);
        var html = renderSummary(companies) + renderPremiumSummary(companies, premiumModel);
        SECTIONS.forEach(function (sec) { html += renderSection(sec, rows, companies, newIds); });
        content.className = '';
        content.innerHTML = (notice ? '<div class="empty-message" style="padding:10px 0">' + esc(notice) + '</div>' : '') + html;

        var received = companies.filter(function (c) { return Number(c.responseId || 0) > 0; }).length;
        document.getElementById('responseSummary').textContent = received + ' Responses Received | ' + (companies.length - received) + ' Pending';
        previousResponseIds = new Set(companies.filter(function (c) { return Number(c.responseId || 0) > 0; }).map(function (c) { return Number(c.responseId); }));
        firstLoad = false;
    }

    // ---------- Premium Summary (one column per insurance company) ----------
    var premiumModel = null;   // the quotation's own premium - same for every insurer, changed only by what the insurer entered

    function num(v) {
        if (v === null || v === undefined || v === '') { return 0; }
        var n = Number(String(v).replace(/,/g, ''));
        return isFinite(n) ? n : 0;
    }
    function money(v) { return num(v).toLocaleString('en-IN', { maximumFractionDigits: 2 }); }
    function r2(v) { return Math.round((v + Number.EPSILON) * 100) / 100; }

    function buildPremiumModel(slip) {
        var net = num(pick(slip, 'totalPremiumBeforeGST'));
        var gst = num(pick(slip, 'totalGST'));
        var payable = num(pick(slip, 'totalFinalPremium'));
        return {
            totalSI: num(pick(slip, 'totalSI')),
            locations: (slip.locations || []).length,
            basic: num(pick(slip, 'totalBasicPremium')),
            stfi: num(pick(slip, 'totalSTFI')),
            eq: num(pick(slip, 'totalEQ')),
            terrorism: num(pick(slip, 'totalTerrorism')),
            net: net,                                          // premium of the quotation before GST
            gst: gst,
            gstRate: net > 0 ? r2(gst / net * 100) : 18,
            payable: payable
        };
    }

    // insurer-entered amounts come back as an object { NET_PREMIUM: "..", GST_AMOUNT: "..", ... }
    function fieldNum(co, codes) {
        var f = co.fields || co.Fields || {};
        for (var i = 0; i < codes.length; i++) {
            var k = Object.keys(f).find(function (x) { return x.toUpperCase() === codes[i]; });
            if (k !== undefined && String(f[k]).trim() !== '') { return num(f[k]); }
        }
        return null;
    }

    // Premium Summary (same idea as PEEI / Marine): the figures come from the QUOTATION's premium; the insurer only changes
    // them through what it entered (a discount %, or its own NET_PREMIUM / GST_AMOUNT / PREMIUM_PAYABLE amounts).
    // "Premium incl. GST" typed by the insurer is shown in the Premium & Capacity table above, not re-split here.
    function discountOf(co) { return fieldNum(co, ['DISCOUNT', 'EAR_DISCOUNT', 'DISCOUNT_PERCENT', 'DISCOUNT_PERCENTAGE']); }

    function calcPremium(m, co) {
        var disc = discountOf(co);
        var net = fieldNum(co, ['NET_PREMIUM']);
        var gst = fieldNum(co, ['GST_AMOUNT', 'GST', 'GST_VALUE']);
        var payable = fieldNum(co, ['PREMIUM_PAYABLE']);

        if (net === null) { net = disc ? r2(m.net * (1 - disc / 100)) : m.net; }
        if (!(net > 0)) {                                  // quotation has no premium saved: fall back to what the insurer quoted
            var p = payable !== null ? payable : num(co.premiumInclGst);
            if (!(p > 0)) { return null; }
            net = r2(p / (1 + m.gstRate / 100));
        }
        if (gst === null) { gst = (disc || net !== m.net) ? r2(net * m.gstRate / 100) : m.gst; }
        if (payable === null) { payable = r2(net + gst); }
        return { net: net, gst: gst, gross: m.net, disc: disc, payable: payable };
    }

    function renderPremiumSummary(companies, m) {
        if (!m || !(m.totalSI > 0 || m.net > 0)) {
            return '<div class="section-title">Premium Summary Comparison</div>' +
                '<div class="empty-message">Premium details of the quotation could not be loaded.</div>';
        }
        var calcs = companies.map(function (c) { return c.responseId ? calcPremium(m, c) : null; });

        function cells(fn, strong, always) {
            return companies.map(function (c, i) {
                var r = calcs[i], text;
                if (always) { text = fn(r); }
                else if (!c.responseId) { text = '<span class="status status-pending">Awaiting Response</span>'; }
                else if (!r) { text = '\u2014'; }
                else { text = fn(r); }
                return '<td class="premium-cell' + (strong ? ' premium-strong' : '') + '"><div class="premium-val" style="max-width:none;width:100%;text-align:' + (!c.responseId ? 'left' : 'right') + '">' + text + '</div></td>';
            }).join('');
        }
        function row(label, fn, cls, strong, always) {
            return '<tr class="' + (cls || '') + '"><td><div class="item-name">' + label + '</div></td>' + cells(fn, strong, always) + '</tr>';
        }
        // the quotation's own premium components - the same for every insurer
        function part(label, value) {
            return value > 0 ? row(label, function () { return money(value); }, '', false, true) : '';
        }

        var body =
            row('Total Sum Insured<div class="item-key">Locations: ' + m.locations + '</div>',
                function () { return money(m.totalSI); }, 'premium-head', false, true) +
            part('Basic Premium (EAR)', m.basic) +
            part('STFI', m.stfi) +
            part('Earthquake', m.eq) +
            part('Terrorism', m.terrorism) +
            (calcs.some(function (r) { return r && r.disc; })
                ? row('Discount (%)', function (r) {
                    return r.disc ? '<div class="premium-line"><span class="premium-disc">Discount ' + r.disc + '%</span><span class="premium-amt">' + money(r.gross - r.net) + '</span></div>' : '0';
                }) : '') +
            row('Net Premium', function (r) { return money(r.net); }, 'premium-total', true) +
            row('+ GST ' + m.gstRate.toFixed(2) + '%', function (r) { return money(r.gst); }) +
            row('Premium Payable', function (r) { return money(r.payable); }, 'premium-grand', true);

        return tableShell('Premium Summary Comparison', companies, 'Particulars', body);
    }

    // ---------- insurer responses ----------
    async function loadInsurers() {
        try {
            var result = await getJson(BASE + 'RfqComparison?quoteId=' + encodeURIComponent(quoteId) + '&quotationId=' + encodeURIComponent(quotationId));
            if (result.success !== true) { throw new Error(result.message || 'Unable to load comparison.'); }
            var companies = (result.data || []).map(function (c) { return Object.assign({}, c); });
            var names = {};
            try {
                var list = await getJson('/api/insurance-company-rfq/companies');
                (Array.isArray(list) ? list : (list.data || list.items || list.companies || [])).forEach(function (c) {
                    var id = pick(c, 'companyId'), nm = pick(c, 'companyName');
                    if (id !== undefined && nm) { names[String(id)] = String(nm); }
                });
            } catch (e) { console.warn('Insurance company names not loaded:', e); }
            companies.forEach(function (c) { c.companyName = names[String(c.companyId)] || c.companyName || ('Insurance Company ' + c.companyId); });
            notice = '';
            return companies;
        } catch (e) {
            console.error('EAR insurer responses not loaded:', e);
            notice = 'Insurer responses could not be loaded: ' + e.message;
            return [];
        }
    }

    // ---------- load ----------
    async function loadComparison() {
        if (quotationId <= 0) { content.textContent = 'Invalid QuotationId.'; return; }
        try {
            if (firstLoad) { content.textContent = 'Loading comparison...'; }

            var slip = await getJson(BASE + 'CompareData?quoteId=' + encodeURIComponent(quoteId) +
                '&quotationId=' + encodeURIComponent(quotationId) + '&productId=' + encodeURIComponent(productId));
            premiumModel = buildPremiumModel(slip);

            var companies = await loadInsurers();

            var number = pick(slip, 'uniqueNumber') || String(quotationId);
            var insured = pick(slip, 'insuredName');
            document.getElementById('quoteInfo').textContent =
                'RFQ Number: ' + number + (insured ? '  |  Insured: ' + insured : '');
            render(companies, slip);
        } catch (error) {
            console.error('EAR comparison error:', error);
            content.className = '';
            content.innerHTML = '<div class="empty-message">' + esc(error.message) + '</div>';
        }
    }
    window.loadComparison = loadComparison;

    document.getElementById('btnCompareBack').addEventListener('click', function () { window.history.back(); });
    document.getElementById('btnCompareRefresh').addEventListener('click', function () { loadComparison(); });
    document.getElementById('logoutBtn').addEventListener('click', function () {
        sessionStorage.clear();
        window.location.replace('/AdminLogin.html');
    });

    loadComparison();
    window.setInterval(loadComparison, 30000);     // pick up new insurer responses while the page is open
})();