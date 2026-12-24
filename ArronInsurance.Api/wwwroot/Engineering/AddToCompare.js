/* Engineering (Above) - Insurance Company Comparison (AddToCompare.html).
   Same page design as the IAR comparison (Premium & Capacity, Premium Summary - Insurance Company Wise,
   Add-on Covers, Deductibles, Clauses, Special Conditions); only the data is EAR.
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
    if (!productId) { productId = 70; }

    var content = document.getElementById('comparisonContent');
    var previousResponseIds = new Set();
    var firstLoad = true;
    var notice = '';
    var loadGeneration = 0;
    var autoRefreshTimer = 0;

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
    function listOf(obj, key) {
        var value = pick(obj, key);
        return Array.isArray(value) ? value : [];
    }
    function normalizeCompany(company) {
        var fields = pick(company, 'fields', 'responseFields') || {};
        function isOverallRemarkCode(code) {
            var normalized = String(code || '').replace(/[^a-z0-9]/gi, '').toUpperCase();
            return normalized.indexOf('OVERALL') >= 0 && normalized.indexOf('REMARK') >= 0;
        }
        var remarkField = Array.isArray(fields)
            ? fields.find(function (field) { return isOverallRemarkCode(pick(field, 'fieldCode', 'code')); })
            : null;
        var remarkFieldValue = remarkField && pick(remarkField, 'fieldValue', 'value');
        if (!Array.isArray(fields)) {
            var remarkCode = Object.keys(fields).find(isOverallRemarkCode);
            remarkFieldValue = remarkCode ? fields[remarkCode] : '';
        }
        var overallRemark = pick(company, 'overallRemark') || remarkFieldValue || '';

        return {
            companyId: Number(pick(company, 'companyId', 'ins_CompanyId') || 0),
            companyName: pick(company, 'companyName') || '',
            assignmentId: Number(pick(company, 'assignmentId') || 0),
            responseId: Number(pick(company, 'responseId') || 0),
            responseStatus: pick(company, 'responseStatus') || '',
            sentDate: pick(company, 'sentDate'),
            responseDate: pick(company, 'responseDate'),
            premiumInclGst: pick(company, 'premiumInclGst') || '',
            capacity: pick(company, 'capacity') || '',
            overallRemark: overallRemark,
            fields: fields,
            details: listOf(company, 'details').map(function (detail) {
                return {
                    sectionCode: pick(detail, 'sectionCode') || '',
                    itemKey: pick(detail, 'itemKey') || '',
                    itemDescription: pick(detail, 'itemDescription') || '',
                    agreed: pick(detail, 'agreed'),
                    remark: pick(detail, 'remark') || ''
                };
            })
        };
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
        { cls: 'deductible', title: 'Deductibles' },
        { cls: 'clause', title: 'Clauses' },
        { cls: 'special', title: 'Special Conditions' },
        { cls: 'exclusion', title: 'Exclusions' },
        { cls: 'other', title: 'Other Terms' }
    ];
    var KEY_PREFIX = { addon: 'ADDON_', clause: 'CLAUSE_', deductible: 'DEDUCTIBLE_', special: 'SPECIAL_', exclusion: 'EXCLUSION_' };

    // ---------- rows = what the broker asked (from the quotation) + any extra item an insurer answered ----------
    function buildRows(slip, companies) {
        var rows = [];
        function add(cls, key, desc, value) { rows.push({ cls: cls, key: key, desc: desc, value: value || '' }); }

        listOf(slip, 'addons').forEach(function (a, i) { add('addon', KEY_PREFIX.addon + (i + 1), pick(a, 'name') || ('Add-on ' + (i + 1)), pick(a, 'value')); });
        listOf(slip, 'clauses').forEach(function (c, i) { add('clause', KEY_PREFIX.clause + (i + 1), pick(c, 'name') || ('Clause ' + (i + 1)), pick(c, 'value')); });
        listOf(slip, 'deductibles').forEach(function (d, i) { add('deductible', KEY_PREFIX.deductible + (i + 1), pick(d, 'description') || ('Deductible ' + (i + 1)), pick(d, 'value')); });
        listOf(slip, 'specialConditions').forEach(function (c, i) { add('special', KEY_PREFIX.special + (i + 1), c); });
        listOf(slip, 'exclusions').forEach(function (c, i) { add('exclusion', KEY_PREFIX.exclusion + (i + 1), c); });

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

    // ---------- rendering (same layout as the IAR comparison page) ----------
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

    // IAR table frame: Particulars column 30%, the insurer columns share the other 70%.
    function tableShell(title, companies, headLabel, bodyHtml, withColgroup) {
        var n = Math.max(companies.length, 1);
        var colgroup = withColgroup === false ? '' :
            '<colgroup><col style="width:30%">' +
            companies.map(function () { return '<col style="width:' + (70 / n) + '%">'; }).join('') + '</colgroup>';
        return '<div class="section-title">' + esc(title) + '</div><div class="compare-scroll">' +
            '<table class="compare-table" style="min-width:' + (260 + n * 240) + 'px">' + colgroup +
            '<thead><tr><th>' + esc(headLabel) + '</th>' + companies.map(function (c) { return '<th>' + esc(c.companyName) + '</th>'; }).join('') + '</tr></thead>' +
            '<tbody>' + bodyHtml + '</tbody></table></div>';
    }

    // Premium & Capacity Comparison (IAR: Premium incl. GST, Capacity, Overall Remark)
    function renderSummary(companies) {
        function row(label, fn) {
            return '<tr><td><strong>' + label + '</strong></td>' + companies.map(function (c) {
                return '<td class="response-cell">' + (c.responseId ? fn(c) : 'Awaiting Response') + '</td>';
            }).join('') + '</tr>';
        }
        var body =
            row('Premium incl. GST', function (c) { return '<div class="summary-value">' + esc(c.premiumInclGst || '\u2014') + '</div>'; }) +
            row('Capacity', function (c) { return '<div class="summary-value">' + esc(c.capacity || '\u2014') + '</div>'; }) +
            row('Overall Remark', function (c) { return '<div class="overall-remark">' + esc(c.overallRemark || '\u2014') + '</div>'; });
        return tableShell('Premium & Capacity Comparison', companies, 'Particulars', body);
    }

    // ---------- Premium Summary - Insurance Company Wise (what each insurer entered, as in IAR) ----------
    var totalSumInsured = 0;
    var savedOccupancyNames = [];      // Total Sum Insured of the quotation (EAR: sum of all locations)

    function fieldCodeKey(code) { return String(code || '').replace(/[^a-z0-9]/gi, '').toUpperCase(); }

    // the EAR portal saves: EAR_DISCOUNT, NET_PREMIUM, GST_AMOUNT, PREMIUM_PAYABLE, PREMIUM_INCL_GST, BAGIC_CAPACITY
    var FIELD_LABELS = {
        TOTALSUMINSURED: 'Total Sum Insured',
        EARDISCOUNT: 'Discount (%)',
        DISCOUNT: 'Discount (%)',
        NETPREMIUM: 'Net Premium',
        GSTAMOUNT: 'GST Amount',
        GST: 'GST Amount',
        PREMIUMPAYABLE: 'Premium Payable',
        PREMIUMINCLGST: 'Premium Including GST',
        BAGICCAPACITY: 'Capacity'
    };
    var FIELD_ORDER = ['TOTALSUMINSURED', 'EARDISCOUNT', 'DISCOUNT', 'NETPREMIUM', 'GSTAMOUNT', 'GST', 'PREMIUMPAYABLE', 'PREMIUMINCLGST', 'BAGICCAPACITY'];

    function humanizeFieldCode(code) {
        var key = fieldCodeKey(code);
        if (FIELD_LABELS[key]) { return FIELD_LABELS[key]; }
        // the occupancy the insurer selected for a location (EAR_OCCUPANCY_NAME_n)
        var occ = /^EAROCCUPANCYNAME(\d+)$/.exec(key);
        if (occ) {
            var idx = Number(occ[1]) - 1;
            var savedOcc = savedOccupancyNames[idx] || savedOccupancyNames[0] || '';
            return savedOcc ? 'Occupancy(' + savedOcc + ')' : 'Selected Occupancy';
        }
        return String(code || '').replace(/([a-z])([A-Z])/g, '$1 $2').replace(/[_-]+/g, ' ').replace(/\b\w/g, function (c) { return c.toUpperCase(); });
    }

    function companyFields(co) {
        var f = co.fields || co.Fields || {};
        var list = [];
        if (Array.isArray(f)) {
            f.forEach(function (x) { list.push([String(pick(x, 'fieldCode', 'code') || ''), pick(x, 'fieldValue', 'value')]); });
        } else {
            Object.keys(f).forEach(function (k) { list.push([k, f[k]]); });
        }
        return list;
    }

    function renderPremiumSummary(companies) {
        var rows = {};
        var order = [];
        function put(code, company, value) {
            if (value === null || value === undefined || String(value).trim() === '') { return; }
            if (!rows[code]) { rows[code] = { label: humanizeFieldCode(code), values: new Map() }; order.push(code); }
            if (!rows[code].values.has(company)) { rows[code].values.set(company, String(value)); }
        }

        companies.forEach(function (co) {
            if (!co.responseId) { return; }
            if (totalSumInsured > 0) { put('TOTALSUMINSURED', co, money(totalSumInsured)); }
            companyFields(co).forEach(function (pair) {
                var code = fieldCodeKey(pair[0]);
                if (!code || /OCCUPANCYID\d*$/.test(code)) { return; }     // the id is only for the portal; the name is shown
                put(code, co, pair[1]);
            });
        });
        if (!order.length) { return ''; }

        order.sort(function (a, b) {
            var ai = FIELD_ORDER.indexOf(a), bi = FIELD_ORDER.indexOf(b);
            var diff = (ai < 0 ? 999 : ai) - (bi < 0 ? 999 : bi);
            return diff !== 0 ? diff : (a < b ? -1 : a > b ? 1 : 0);
        });

        var body = order.map(function (code) {
            return '<tr><td><strong>' + esc(rows[code].label) + '</strong></td>' + companies.map(function (co) {
                if (!co.responseId) { return '<td><span class="status status-pending">Awaiting Response</span></td>'; }
                var v = rows[code].values.get(co);
                return '<td>' + esc(v === undefined ? '\u2014' : v) + '</td>';
            }).join('') + '</tr>';
        }).join('');
        return tableShell('Premium Summary \u2013 Insurance Company Wise', companies, 'Particulars', body, false);
    }

    function num(v) {
        if (v === null || v === undefined || v === '') { return 0; }
        var n = Number(String(v).replace(/,/g, ''));
        return isFinite(n) ? n : 0;
    }
    function money(v) { return num(v).toLocaleString('en-IN', { maximumFractionDigits: 2 }); }

    // ---------- item sections (IAR order: Add-on Covers, Deductibles, Clauses, Special Conditions) ----------
    function renderSection(sec, rows, companies, newIds) {
        var mine = rows.filter(function (r) { return r.cls === sec.cls; });
        if (!mine.length) {
            return sec.cls === 'deductible'
                ? '<div class="section-title">' + esc(sec.title) + '</div><div class="empty-message">No Deductibles were returned for this quotation.</div>'
                : '';
        }
        var body = mine.map(function (r) {
            var value = r.value ? '<div class="item-key">' + esc(r.value) + '</div>' : '';
            return '<tr><td><div class="item-name">' + esc(r.desc || r.key) + '</div>' + value + '</td>' +
                companies.map(function (c) { return cell(c, r, newIds.has(Number(c.responseId))); }).join('') + '</tr>';
        }).join('');
        return tableShell(sec.title, companies, 'Cover / Clause / Condition', body);
    }

    // One comparison column per insurer: prefer a submitted response over a pending assignment (as in IAR).
    function deduplicateCompanies(companies) {
        var grouped = new Map();
        (companies || []).forEach(function (c) {
            var key = String(c.companyName || c.companyId || '').replace(/\s+/g, ' ').toUpperCase();
            if (!key) { return; }
            var cur = grouped.get(key);
            var curHas = cur && Number(cur.responseId || 0) > 0, candHas = Number(c.responseId || 0) > 0;
            if (!cur || (candHas && !curHas) ||
                (candHas === curHas && Number(c.responseId || 0) > Number(cur.responseId || 0)) ||
                (candHas === curHas && Number(c.responseId || 0) === Number(cur.responseId || 0) && Number(c.assignmentId || 0) > Number(cur.assignmentId || 0))) {
                grouped.set(key, c);
            }
        });
        return Array.from(grouped.values());
    }

    function render(companies, slip) {
        companies = deduplicateCompanies(companies);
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
        var html = renderSummary(companies) + renderPremiumSummary(companies);
        SECTIONS.forEach(function (sec) { html += renderSection(sec, rows, companies, newIds); });
        if (!rows.length) {
            html += '<div class="empty-message">No item-wise insurer response details available.</div>';
        }
        content.className = '';
        content.innerHTML = (notice ? '<div class="empty-message" style="padding:10px 0">' + esc(notice) + '</div>' : '') + html;

        var received = companies.filter(function (c) { return Number(c.responseId || 0) > 0; }).length;
        document.getElementById('responseSummary').textContent = received + ' Responses Received | ' + (companies.length - received) + ' Pending';
        previousResponseIds = new Set(companies.filter(function (c) { return Number(c.responseId || 0) > 0; }).map(function (c) { return Number(c.responseId); }));
        firstLoad = false;
    }

    // ---------- insurer responses ----------
    async function loadInsurers() {
        try {
            var result = await getJson(BASE + 'RfqComparison?quoteId=' + encodeURIComponent(quoteId) + '&quotationId=' + encodeURIComponent(quotationId));
            if (pick(result, 'success') !== true) { throw new Error(pick(result, 'message') || 'Unable to load comparison.'); }
            var companies = listOf(result, 'data').map(normalizeCompany);
            var names = {};
            try {
                var list = await getJson('/api/insurance-company-rfq/companies');
                var companyList = Array.isArray(list) ? list :
                    (pick(list, 'data') || pick(list, 'items') || pick(list, 'companies') || []);
                (Array.isArray(companyList) ? companyList : []).forEach(function (c) {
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
        var generation = ++loadGeneration;
        if (quotationId <= 0) { content.textContent = 'Invalid QuotationId.'; return; }
        try {
            if (firstLoad) { content.textContent = 'Loading comparison...'; }

            var slipResult = await getJson(BASE + 'CompareData?quoteId=' + encodeURIComponent(quoteId) +
                '&quotationId=' + encodeURIComponent(quotationId) + '&productId=' + encodeURIComponent(productId));
            var slip = pick(slipResult, 'data') || slipResult;
            totalSumInsured = num(pick(slip, 'totalSI'));
            savedOccupancyNames = listOf(slip, 'locations').map(function (loc) {
                return String(pick(loc, 'occupancy') || '').trim();
            }).filter(Boolean);
            if (!savedOccupancyNames.length) {
                var topOcc = String(pick(slip, 'occupancy') || '').trim();
                if (topOcc) { savedOccupancyNames = [topOcc]; }
            }

            var companies = await loadInsurers();
            if (generation !== loadGeneration) { return; }

            var number = pick(slip, 'uniqueNumber') || 'Not Available';
            document.getElementById('quoteInfo').textContent = 'RFQ Number: ' + number;
            render(companies, slip);
        } catch (error) {
            if (generation !== loadGeneration) { return; }
            console.error('EAR comparison error:', error);
            content.className = '';
            content.innerHTML = '<div class="empty-message">' + esc(error.message) + '</div>';
        }
    }
    window.loadComparison = loadComparison;

    async function downloadComparisonExcel() {
        var button = document.getElementById('downloadComparisonExcelBtn');
        if (quotationId <= 0 || quoteId <= 0) { window.alert('Quote ID and Quotation ID are required.'); return; }
        var originalText = button.textContent;
        button.disabled = true;
        button.textContent = 'Preparing Excel...';
        try {
            var url = BASE + 'RfqComparisonDownload?' + new URLSearchParams({ quoteId: quoteId, quotationId: quotationId, productId: productId });
            var response = await fetch(url, { method: 'GET', headers: authHeaders(), cache: 'no-store', credentials: 'same-origin' });
            if (response.status === 401) {
                sessionStorage.removeItem('authToken'); localStorage.removeItem('authToken');
                window.location.replace('/AdminLogin.html');
                throw new Error('Login session expired. Please login again.');
            }
            if (!response.ok) {
                var detail = await response.text().catch(function () { return ''; });
                throw new Error(detail || ('Excel download failed (' + response.status + ').'));
            }
            var blob = await response.blob();
            if (!blob.size) { throw new Error('The comparison workbook is empty.'); }
            var disposition = response.headers.get('Content-Disposition') || '';
            var name = /filename\*?=(?:UTF-8''|\")?([^;\"]+)/i.exec(disposition);
            var fileName = name ? decodeURIComponent(name[1].replace(/\"/g, '')) : 'EAR_Comparison_' + quotationId + '.xlsx';
            var objectUrl = URL.createObjectURL(blob);
            var link = document.createElement('a');
            link.href = objectUrl; link.download = fileName;
            document.body.appendChild(link); link.click(); link.remove();
            window.setTimeout(function () { URL.revokeObjectURL(objectUrl); }, 1000);
        } catch (error) {
            console.error('EAR comparison Excel download failed:', error);
            window.alert('Unable to download the Engineering comparison workbook: ' + (error.message || 'Unknown error.'));
        } finally {
            button.disabled = false;
            button.textContent = originalText;
        }
    }

    // Back to Quotation: reopens the EAR premium calculation of this quotation (as the IAR page does)
    document.getElementById('btnCompareBack').addEventListener('click', function () {
        if (quoteId <= 0 || quotationId <= 0) { window.alert('Invalid QuoteId or QuotationId.'); return; }
        window.location.href = '/Engineering/premium-calc.html?' + new URLSearchParams({
            Info: productId, quoteId: quoteId, quotationId: quotationId, productId: productId
        });
    });
    document.getElementById('downloadComparisonExcelBtn').addEventListener('click', downloadComparisonExcel);
    document.getElementById('btnCompareRefresh').addEventListener('click', function () { loadComparison(); });
    document.getElementById('logoutBtn').addEventListener('click', function () {
        sessionStorage.clear();
        window.location.replace('/AdminLogin.html');
    });

    if (!loginId() || !(sessionStorage.getItem('authToken') || localStorage.getItem('authToken'))) {
        window.location.replace('/AdminLogin.html');
        return;
    }

    function scheduleAutoRefresh() {
        window.clearTimeout(autoRefreshTimer);
        autoRefreshTimer = window.setTimeout(function () {
            window.location.reload();
        }, 30000);
    }

    scheduleAutoRefresh();
    loadComparison();
    window.addEventListener('beforeunload', function () {
        window.clearTimeout(autoRefreshTimer);
    });
    window.addEventListener('storage', function (event) {
        if (event.key !== 'ear-rfq-response-updated' || !event.newValue) { return; }
        try {
            var update = JSON.parse(event.newValue);
            var updatedQuoteId = Number(pick(update, 'quoteId') || 0);
            var updatedQuotationId = Number(pick(update, 'quotationId') || 0);
            if (!updatedQuoteId || updatedQuoteId === quoteId ||
                (!updatedQuotationId || updatedQuotationId === quotationId)) {
                loadComparison();
            }
        } catch (error) {
            console.warn('EAR response refresh signal could not be read:', error);
        }
    });
    window.addEventListener('focus', loadComparison);
    document.addEventListener('visibilitychange', function () {
        if (!document.hidden) { loadComparison(); }
    });
    window.addEventListener('pageshow', function (event) {
        if (event.persisted) { loadComparison(); }
    });
})();