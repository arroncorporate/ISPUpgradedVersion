/* PEEI - Insurance Company Comparison (AddToCompare.html).
   Opened by "Add To Compare" on the PEEI calculation page: AddToCompare.html?quoteId=..&quotationId=..
   Shows, side by side, what every insurance company answered for the PEEI RFQ sent with "Send to Insurance Company".
   Data:  GET /api/peei/rfq-comparison   (insurer responses, incl. saved premium fields)
          GET /api/peei/quotation + /locations + /rates  (quotation side of the Premium Summary)
          GET /api/peei/slip             (add-ons / clauses / special conditions of the quotation = the rows)
          GET /api/insurance-company-rfq/companies  (company names) */
(function () {
    'use strict';

    var params = new URLSearchParams(window.location.search);
    var quoteId = Number(params.get('quoteId') || 0);
    var quotationId = Number(params.get('quotationId') || 0);

    var content = document.getElementById('comparisonContent');
    var previousResponseIds = new Set();
    var firstLoad = true;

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
        var res = await fetch(url, { method: 'GET', headers: authHeaders(), cache: 'no-store' });
        if (res.status === 401) { throw new Error('Login session expired. Please login again.'); }
        var body = await res.json().catch(function () { return {}; });
        if (!res.ok) { throw new Error(body.message || body.title || ('Request failed (' + res.status + ').')); }
        return body;
    }

    // the section codes come from the insurer portal (PEEI_ADDON / PEEI_CLAUSE / PEEI_SPECIAL_CONDITION ...): group by meaning
    function classOf(sectionCode) {
        var s = String(sectionCode || '').toUpperCase();
        if (s.indexOf('ADDON') >= 0) { return 'addon'; }
        if (s.indexOf('CLAUSE') >= 0) { return 'clause'; }
        if (s.indexOf('SPECIAL') >= 0) { return 'special'; }
        return 'other';
    }
    var SECTIONS = [
        { cls: 'addon', title: 'Add-on Covers' },
        { cls: 'clause', title: 'Clauses' },
        { cls: 'special', title: 'Special Conditions' },
        { cls: 'other', title: 'Other Terms' }
    ];

    // ---------- rows = what the broker asked (from the slip) + any extra item an insurer answered ----------
    function buildRows(slip, companies) {
        var rows = [];
        function add(cls, key, desc, value) { rows.push({ cls: cls, key: key, desc: desc, value: value || '' }); }

        (slip.addons || []).forEach(function (a, i) {
            add('addon', 'ADDON_' + (i + 1), pick(a, 'addonName') || ('Add-on ' + (i + 1)), pick(a, 'addonValue'));
        });
        (slip.clauses || []).forEach(function (c, i) { add('clause', 'CLAUSE_' + (i + 1), c); });
        (slip.specialConditions || []).forEach(function (c, i) { add('special', 'SPECIAL_' + (i + 1), c); });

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

    // Every column keeps a fixed minimum width, so with many insurance companies
    // the table scrolls sideways (the first column stays pinned) instead of squeezing.
    // The Particulars column keeps 30% of the visible width and exactly 3 company columns fit in the
    // remaining 70%. Any further company (4th, 5th ...) sits beyond the edge and appears on horizontal scroll.
    var VISIBLE_COMPANIES = 3;

    function tableShell(title, companies, headLabel, bodyHtml) {
        var n = Math.max(companies.length, 1);
        var colPct = 70 / Math.max(Math.min(n, VISIBLE_COMPANIES), 1);        // one company column, as % of the visible width
        var totalPct = 30 + colPct * n;                                       // whole table, as % of the visible width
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
            var value = sec.cls === 'addon' && r.value ? '<div class="item-key">' + esc(r.value) + '</div>' : '';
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
            content.innerHTML = '<div class="empty-message">This quotation has not been sent to any insurance company yet.<br>' +
                'Use <strong>Send to Insurance Company</strong> on the Generate Slip page first.</div>';
            document.getElementById('responseSummary').textContent = '';
            firstLoad = false;
            return;
        }

        var rows = buildRows(slip, companies);
        var html = renderSummary(companies) + renderPremiumSummary(companies, premiumModel);
        SECTIONS.forEach(function (sec) { html += renderSection(sec, rows, companies, newIds); });
        if (!rows.length) { html += '<div class="empty-message">No item-wise insurer response details available.</div>'; }
        content.className = '';
        content.innerHTML = html;

        var received = companies.filter(function (c) { return Number(c.responseId || 0) > 0; }).length;
        document.getElementById('responseSummary').textContent = received + ' Responses Received | ' + (companies.length - received) + ' Pending';
        previousResponseIds = new Set(companies.filter(function (c) { return Number(c.responseId || 0) > 0; }).map(function (c) { return Number(c.responseId); }));
        firstLoad = false;
    }

    // ---------- Premium Summary (one column per insurance company) ----------
    var premiumModel = null;   // quotation side of the premium (sum insured, rates, covers) - same for every insurer

    function num(v) {
        if (v === null || v === undefined || v === '') { return 0; }
        var n = Number(String(v).replace(/,/g, ''));
        return isFinite(n) ? n : 0;
    }
    function money(v) { return num(v).toLocaleString('en-IN', { maximumFractionDigits: 2 }); }
    function r2(v) { return Math.round((v + Number.EPSILON) * 100) / 100; }

    // insurer-entered fields: the API returns them as an object { OD_DISCOUNT: "5", ... } (an array of {fieldCode, fieldValue} also works)
    function fieldOf(co, code) {
        var f = co.fields || co.Fields;
        if (!f) { return undefined; }
        if (Array.isArray(f)) {
            var hit = f.find(function (x) { return String(pick(x, 'fieldCode') || '').toUpperCase() === code; });
            return hit ? pick(hit, 'fieldValue') : undefined;
        }
        var k = Object.keys(f).find(function (x) { return x.toUpperCase() === code; });
        return k ? f[k] : undefined;
    }

    // Same quotation data the insurer portal uses for its Premium Summary.
    async function loadPremiumModel() {
        if (premiumModel) { return premiumModel; }
        try {
            var unwrap = function (x) { return (x && x.data !== undefined) ? x.data : x; };
            var q = unwrap(await getJson('/api/peei/quotation?quotationId=' + encodeURIComponent(quotationId))) || {};
            var locs = unwrap(await getJson('/api/peei/locations?quotationId=' + encodeURIComponent(quotationId))) || [];
            var rates = {};
            var asOn = q.inceptionDate || q.InceptionDate;
            if (asOn) {
                try { rates = unwrap(await getJson('/api/peei/rates?asOn=' + encodeURIComponent(asOn))) || {}; }
                catch (e) { console.warn('PEEI rates not loaded:', e); }
            }

            var totalSI = locs.reduce(function (t, l) { return t + num(pick(l, 'totalSumInsured')); }, 0);
            if (!(totalSI > 0)) { return null; }

            var prem = function (l) { return pick(l, 'premium') || {}; };
            var first = function (arr) { return arr.map(num).find(function (v) { return v > 0; }) || 0; };
            var fireByTerm = function () {
                var s = q.inceptionDate, e = q.expiryDate;
                if (!s || !e || e < s) { return 0; }
                var a = new Date(s), b = new Date(e), yrs = b.getFullYear() - a.getFullYear();
                var anniv = new Date(a); anniv.setFullYear(a.getFullYear() + yrs);
                if (b < anniv) { yrs--; }
                return yrs > 10 ? 2.5 : yrs > 5 ? 2.25 : yrs > 2 ? 2.0 : 1.75;
            };

            premiumModel = {
                totalSI: totalSI,
                gstRate: num(rates.gst || rates.gstPer || rates.gstRate) || 18,
                rates: {
                    fire: first(locs.map(function (l) { return prem(l).fireRate; }).concat([fireByTerm()])),
                    eq: first([Math.max.apply(null, [0].concat(locs.map(function (l) { return num(pick(l, 'eqRate')); })))]
                        .concat(locs.map(function (l) { return prem(l).eqRate; }), [rates.eq])),
                    stfi: first(locs.map(function (l) { return prem(l).stfiRate; }).concat([rates.stfi])),
                    terror: first(locs.map(function (l) { return prem(l).terrorRate; }).concat([rates.terror]))
                },
                covers: { eq: !!pick(q, 'eq'), stfi: !!pick(q, 'stfi'), terror: !!pick(q, 'terror') }
            };
        } catch (e) {
            console.warn('PEEI premium model not loaded:', e);
            premiumModel = null;
        }
        return premiumModel;
    }

    // Same formulas as the PEEI premium calculation page.
    function calcPremium(m, co) {
        var hasDisc = ['OD_DISCOUNT', 'EQ_DISCOUNT', 'STFI_DISCOUNT', 'TERROR_DISCOUNT'].some(function (c) { return fieldOf(co, c) !== undefined; });
        if (!hasDisc) { return null; }
        var d = function (code) { return Math.min(100, Math.max(0, num(fieldOf(co, code)))); };
        var perMille = function (si, rate, disc) { return r2(si * rate * (1 - disc / 100) / 1000); };
        var terror = function (si, rate, disc) { return r2(Math.round(si * rate * (1 - disc / 100)) / 100); };

        var r = { d: { fire: d('OD_DISCOUNT'), eq: d('EQ_DISCOUNT'), stfi: d('STFI_DISCOUNT'), terror: d('TERROR_DISCOUNT') } };
        r.fireBase = r2(m.totalSI * m.rates.fire / 1000);
        r.fire = perMille(m.totalSI, m.rates.fire, r.d.fire);
        r.eq = m.covers.eq ? perMille(m.totalSI, m.rates.eq, r.d.eq) : 0;
        r.stfi = m.covers.stfi ? perMille(m.totalSI, m.rates.stfi, r.d.stfi) : 0;
        r.terror = m.covers.terror ? terror(m.totalSI, m.rates.terror, r.d.terror) : 0;
        r.net = r2(r.fire + r.eq + r.stfi + r.terror);
        r.gst = r2(r.net * m.gstRate / 100);
        r.payable = r2(r.net + r.gst);
        return r;
    }

    function renderPremiumSummary(companies, m) {
        if (!m) {
            return '<div class="section-title">Premium Summary Comparison</div>' +
                '<div class="empty-message">Premium details of the quotation could not be loaded.</div>';
        }
        var calcs = companies.map(function (c) { return c.responseId ? calcPremium(m, c) : null; });

        function cells(fn, strong) {
            return companies.map(function (c, i) {
                var r = calcs[i], text;
                if (!c.responseId) { text = '<span class="status status-pending">Awaiting Response</span>'; }
                else if (!r) { text = '\u2014'; }
                else { text = fn(r); }
                return '<td class="premium-cell' + (strong ? ' premium-strong' : '') + '"><div class="premium-val">' + text + '</div></td>';
            }).join('');
        }
        function row(label, fn, cls, strong) {
            return '<tr class="' + (cls || '') + '"><td><div class="item-name">' + label + '</div></td>' + cells(fn, strong) + '</tr>';
        }
        function rateText(rate) { return '<div class="item-key">Rate / Per Mille: ' + num(rate).toFixed(6) + '</div>'; }
        function coverRow(name, on, rate, key) {
            var label = esc(name) + (on ? '' : ' <span class="item-key">(not opted)</span>') +
                '<div class="item-key">Sum Insured: ' + money(on ? m.totalSI : 0) + ' | Rate: ' + num(rate).toFixed(6) + '</div>';
            return row(label, function (r) {
                return on ? '<div class="premium-line"><span class="premium-disc">Discount ' + r.d[key] + '%</span><span class="premium-amt">' + money(r[key]) + '</span></div>' : '0';
            });
        }

        var body =
            row('Total Sum Insured<div class="item-key">Sum Insured: ' + money(m.totalSI) + ' | Rate: ' + num(m.rates.fire).toFixed(6) + '</div>',
                function (r) { return money(r.fireBase); }, 'premium-head') +
            row('Discount (%)', function (r) {
                return '<div class="premium-line"><span class="premium-disc">' + r.d.fire + '%</span><span class="premium-amt">' + money(r2(r.fireBase - r.fire)) + '</span></div>';
            }) +
            row('Premium after Discount', function (r) { return money(r.fire); }, 'premium-head') +
            coverRow('Earthquake', m.covers.eq, m.rates.eq, 'eq') +
            coverRow('Storm Tempest Flood and Inundation', m.covers.stfi, m.rates.stfi, 'stfi') +
            coverRow('Terrorism', m.covers.terror, m.rates.terror, 'terror') +
            row('Net Premium', function (r) { return money(r.net); }, 'premium-total', true) +
            row('+ GST ' + num(m.gstRate).toFixed(2) + '%', function (r) { return money(r.gst); }) +
            row('Premium Payable', function (r) { return money(r.payable); }, 'premium-grand', true);

        return tableShell('Premium Summary Comparison', companies, 'Particulars', body);
    }

    // ---------- load ----------
    async function loadComparison() {
        if (quoteId <= 0 || quotationId <= 0) { content.textContent = 'Invalid QuoteId or QuotationId.'; return; }
        try {
            if (firstLoad) { content.textContent = 'Loading comparison...'; }
            var q = 'quoteId=' + encodeURIComponent(quoteId) + '&quotationId=' + encodeURIComponent(quotationId);

            var result = await getJson('/api/peei/rfq-comparison?' + q);
            if (result.success !== true) { throw new Error(result.message || 'Unable to load comparison.'); }
            var companies = (result.data || []).map(function (c) { return Object.assign({}, c); });

            // quotation (rows of the comparison) - a failure here must not hide the insurer answers
            var slip = {};
            try { slip = await getJson('/api/peei/slip?' + q); } catch (e) { console.warn('PEEI slip not loaded:', e); }

            // quotation premium (sum insured / rates / covers) for the Premium Summary comparison
            await loadPremiumModel();

            // insurance company names
            var names = {};
            try {
                var list = await getJson('/api/insurance-company-rfq/companies');
                (Array.isArray(list) ? list : (list.data || list.items || list.companies || [])).forEach(function (c) {
                    var id = pick(c, 'companyId'), nm = pick(c, 'companyName');
                    if (id !== undefined && nm) { names[String(id)] = String(nm); }
                });
            } catch (e) { console.warn('Insurance company names not loaded:', e); }
            companies.forEach(function (c) { c.companyName = names[String(c.companyId)] || c.companyName || ('Insurance Company ' + c.companyId); });

            var number = slip.quoteNumber || String(quoteId);
            document.getElementById('quoteInfo').textContent =
                'RFQ Number: ' + number + (slip.insuredName ? '  |  Insured: ' + slip.insuredName : '');
            render(companies, slip);
        } catch (error) {
            console.error('PEEI comparison error:', error);
            content.className = '';
            content.innerHTML = '<div class="empty-message">' + esc(error.message) + '</div>';
        }
    }
    window.loadComparison = loadComparison;

    document.getElementById('btnCompareBack').addEventListener('click', function () { window.history.back(); });
    document.getElementById('btnCompareRefresh').addEventListener('click', loadComparison);
    document.getElementById('logoutBtn').addEventListener('click', function () {
        sessionStorage.clear();
        window.location.replace('/AdminLogin.html');
    });

    loadComparison();
    window.setInterval(loadComparison, 30000);     // pick up new insurer responses while the page is open
})();