/* SAT - Insurance Company Comparison (add-to-compare.html).
   Opened by "Add To Compare" on the SAT calculation / Generate Slip pages.
   Shows, side by side, what every insurance company answered for the SAT RFQ.
   Data:
     GET /api/sat/rfq-comparison
     GET /api/sat/quotes/{id}
     GET /api/sat/lookups/clauses
     GET /api/insurance-company-rfq/companies

   GST values are READ-ONLY here.
   They are displayed exactly as returned by the saved SAT quotation API.
*/
(function () {
    'use strict';

    var params = new URLSearchParams(window.location.search);
    var quotationId = Number(params.get('quotationId') || params.get('quoteId') || 0);

    var content = document.getElementById('comparisonContent');
    var previousResponseIds = new Set();
    var firstLoad = true;

    // ---------- helpers ----------
    function loginId() {
        return Number(sessionStorage.getItem('loginId') ||
            sessionStorage.getItem('OTPUserID') || 0);
    }

    function authHeaders() {
        var token = (
            sessionStorage.getItem('authToken') ||
            sessionStorage.getItem('token') ||
            localStorage.getItem('authToken') ||
            localStorage.getItem('token') || ''
        ).replace(/^Bearer\s+/i, '').trim();

        var h = { 'Content-Type': 'application/json' };

        if (loginId() > 0) {
            h['X-Login-Id'] = String(loginId());
        }

        if (token) {
            h['Authorization'] = 'Bearer ' + token;
        }

        return h;
    }

    function esc(v) {
        return String(v == null ? '' : v).replace(/[&<>"']/g, function (c) {
            return {
                '&': '&amp;',
                '<': '&lt;',
                '>': '&gt;',
                '"': '&quot;',
                "'": '&#39;'
            }[c];
        });
    }

    function pick(obj) {
        if (!obj || typeof obj !== 'object') {
            return undefined;
        }

        for (var i = 1; i < arguments.length; i++) {
            var n = String(arguments[i]).toLowerCase();

            var k = Object.keys(obj).find(function (x) {
                return x.toLowerCase() === n;
            });

            if (k && obj[k] !== null && obj[k] !== undefined) {
                return obj[k];
            }
        }

        return undefined;
    }

    function num(v) {
        var n = Number(String(v == null ? '' : v).replace(/,/g, ''));
        return isNaN(n) ? 0 : n;
    }

    function fmtAmt(v) {
        return num(v).toLocaleString('en-IN', {
            minimumFractionDigits: 2,
            maximumFractionDigits: 2
        });
    }

    // Do not calculate missing GST values.
    // Display only the values received from the saved SAT quotation.
    function fmtSavedAmt(v) {
        if (v === undefined || v === null || String(v).trim() === '') {
            return '—';
        }

        return fmtAmt(v);
    }

    function fmtSavedValue(v) {
        if (v === undefined || v === null || String(v).trim() === '') {
            return '—';
        }

        return String(v);
    }

    // Each insurer's own saved premium figures (entered in the insurer portal):
    // SAT_GST_PERCENT / SAT_GST_AMOUNT / SAT_PREMIUM_WITH_GST. Returns undefined when not saved.
    function insurerField(co, code) {
        var f = co && (co.fields || co.Fields);
        if (!f) { return undefined; }

        var v;
        if (Array.isArray(f)) {
            var hit = f.find(function (x) {
                return String(pick(x, 'fieldCode') || '').toUpperCase() === code;
            });
            v = hit ? pick(hit, 'fieldValue') : undefined;
        } else {
            var k = Object.keys(f).find(function (x) { return x.toUpperCase() === code; });
            v = k ? f[k] : undefined;
        }

        return (v === undefined || v === null || String(v).trim() === '') ? undefined : v;
    }

    function norm(t) {
        return String(t == null ? '' : t)
            .toLowerCase()
            .replace(/\s+/g, ' ')
            .trim();
    }

    function fmtDate(v) {
        if (!v) {
            return '';
        }

        var d = new Date(v);

        if (isNaN(d.getTime())) {
            return '';
        }

        var p = function (n) {
            return (n < 10 ? '0' : '') + n;
        };

        return p(d.getDate()) + '/' +
            p(d.getMonth() + 1) + '/' +
            d.getFullYear() + ' ' +
            p(d.getHours()) + ':' +
            p(d.getMinutes());
    }

    async function getJson(url) {
        var res = await fetch(url, {
            method: 'GET',
            headers: authHeaders(),
            cache: 'no-store'
        });

        if (res.status === 401) {
            throw new Error('Login session expired. Please login again.');
        }

        var body = await res.json().catch(function () {
            return {};
        });

        if (!res.ok) {
            throw new Error(
                body.message ||
                body.title ||
                ('Request failed (' + res.status + ').')
            );
        }

        return body;
    }

    // ---------- section classification ----------
    function classOf(sectionCode) {
        var s = String(sectionCode || '').toUpperCase();

        if (s.indexOf('CLAUSE') >= 0) {
            return 'clause';
        }

        return 'other';
    }

    var SECTIONS = [
        { cls: 'clause', title: 'Clauses' },
        { cls: 'other', title: 'Other Terms' }
    ];

    // ---------- comparison rows ----------
    function buildRows(slip, companies) {
        var rows = [];

        function add(cls, key, desc, value) {
            rows.push({
                cls: cls,
                key: key,
                desc: desc,
                value: value || ''
            });
        }

        (slip.clauses || []).forEach(function (c, i) {
            add('clause', 'CLAUSE_' + (i + 1), c);
        });

        function known(cls, d) {
            var key = norm(d.itemKey);
            var desc = norm(d.itemDescription);

            return rows.some(function (r) {
                return r.cls === cls &&
                    (
                        norm(r.key) === key ||
                        (desc && norm(r.desc) === desc)
                    );
            });
        }

        companies.forEach(function (co) {
            (co.details || []).forEach(function (d) {
                var cls = classOf(d.sectionCode);

                if (!d.itemKey && !d.itemDescription) {
                    return;
                }

                if (!known(cls, d)) {
                    add(
                        cls,
                        d.itemKey || '',
                        d.itemDescription || d.itemKey
                    );
                }
            });
        });

        return rows;
    }

    function findDetail(co, row) {
        var list = co.details || [];
        var key = norm(row.key);
        var desc = norm(row.desc);

        return list.find(function (d) {
            return classOf(d.sectionCode) === row.cls &&
                key &&
                norm(d.itemKey) === key;
        }) || list.find(function (d) {
            return classOf(d.sectionCode) === row.cls &&
                desc &&
                norm(d.itemDescription) === desc;
        });
    }

    // ---------- rendering ----------
    function statusOf(d) {
        return d.agreed === true
            ? ['Agreed', 'status-agreed']
            : d.agreed === false
                ? ['Not Agreed', 'status-not-agreed']
                : ['Pending', 'status-pending'];
    }

    function cell(co, row, isNew) {
        if (!co.responseId) {
            return '<td><span class="status status-pending">Awaiting Response</span></td>';
        }

        var d = findDetail(co, row);

        if (!d) {
            return '<td class="response-cell">' +
                '<span class="status status-pending">Not Responded</span>' +
                '<div class="remark-text">No item-wise response submitted.</div>' +
                '</td>';
        }

        var st = statusOf(d);

        var cls = isNew
            ? 'response-cell new-response'
            : d.agreed === true
                ? 'response-cell agreed-cell'
                : d.agreed === false
                    ? 'response-cell not-agreed-cell'
                    : 'response-cell';

        return '<td class="' + cls + '">' +
            '<div class="response-inline">' +
            '<span class="status ' + st[1] + '">' + st[0] + '</span>' +
            '<div class="remark-text"><strong>Remark:</strong> ' +
            esc(d.remark || '\u2014') +
            '</div>' +
            '</div>' +
            '</td>';
    }

    // Keep the existing three-company visible layout.
    var VISIBLE_COMPANIES = 3;

    function tableShell(title, companies, headLabel, bodyHtml) {
        var n = Math.max(companies.length, 1);

        var colPct = 70 /
            Math.max(Math.min(n, VISIBLE_COMPANIES), 1);

        var totalPct = 30 + colPct * n;

        var firstCol = (30 / totalPct * 100).toFixed(4);
        var otherCol = (colPct / totalPct * 100).toFixed(4);

        var tableWidth = n > VISIBLE_COMPANIES
            ? 'width:' + totalPct.toFixed(4) + '%;'
            : '';

        return '<div class="section-title">' +
            esc(title) +
            '</div>' +
            '<div class="compare-scroll">' +
            '<table class="compare-table" style="' +
            tableWidth +
            'min-width:' + (260 + n * 220) + 'px">' +
            '<colgroup>' +
            '<col style="width:' + firstCol + '%">' +
            companies.map(function () {
                return '<col style="width:' + otherCol + '%">';
            }).join('') +
            '</colgroup>' +
            '<thead><tr>' +
            '<th>' + esc(headLabel) + '</th>' +
            companies.map(function (c) {
                return '<th>' + esc(c.companyName) + '</th>';
            }).join('') +
            '</tr></thead>' +
            '<tbody>' + bodyHtml + '</tbody>' +
            '</table>' +
            '</div>';
    }

    // ---------- Sum Insured & Premium ----------
    // Sum Insured is the same for every insurer (saved SAT quotation).
    // GST (%), GST Amount and Premium Amount are shown per insurer, exactly as that insurer saved them in
    // the portal; when an insurer did not save them, the saved quotation values are shown instead.
    function renderQuotationInfo(slip, companies) {
        if (slip.sumInsured === undefined) {
            return '';
        }

        var cols = companies.length
            ? companies
            : [{ companyName: 'Quotation', isQuotation: true }];

        function row(label, valueOf) {
            return '<tr><td><strong>' +
                esc(label) +
                '</strong></td>' +
                cols.map(function (c) {
                    return '<td class="response-cell">' +
                        '<div class="summary-value">' +
                        esc(valueOf(c)) +
                        '</div></td>';
                }).join('') +
                '</tr>';
        }

        // insurer value -> else quotation value; an insurer that has not responded yet shows a dash
        function perInsurer(code, quotationValue, format) {
            return function (c) {
                if (c.isQuotation) { return format(quotationValue); }
                if (!c.responseId) { return '\u2014'; }
                var own = insurerField(c, code);
                return format(own !== undefined ? own : quotationValue);
            };
        }

        var body =
            row('Sum Insured', function () { return fmtAmt(slip.sumInsured); }) +
            row('GST (%)', perInsurer('SAT_GST_PERCENT', slip.gstPercent, fmtSavedValue)) +
            row('GST Amount', perInsurer('SAT_GST_AMOUNT', slip.gstAmount, fmtSavedAmt)) +
            row('Premium Amount (incl. GST)',
                perInsurer('SAT_PREMIUM_WITH_GST', slip.premiumWithGst, fmtSavedAmt));

        return tableShell(
            'Sum Insured & Premium',
            cols,
            'Particulars',
            body
        );
    }

    function renderSummary(companies) {
        function row(label, fn) {
            return '<tr><td><strong>' +
                esc(label) +
                '</strong></td>' +
                companies.map(function (c) {
                    return '<td class="response-cell">' +
                        (c.responseId ? fn(c) : 'Awaiting Response') +
                        '</td>';
                }).join('') +
                '</tr>';
        }

        var body =
            row('Premium incl. GST', function (c) {
                return '<div class="summary-value">' +
                    esc(c.premiumInclGst || '\u2014') +
                    '</div>';
            }) +
            row('Capacity', function (c) {
                return '<div class="summary-value">' +
                    esc(c.capacity || '\u2014') +
                    '</div>';
            }) +
            row('Overall Remark', function (c) {
                return '<div class="overall-remark">' +
                    esc(c.overallRemark || '\u2014') +
                    '</div>';
            }) +
            row('Responded On', function (c) {
                return '<div class="summary-value">' +
                    esc(fmtDate(c.responseDate) || '\u2014') +
                    '</div>';
            });

        return tableShell(
            'Premium & Capacity Comparison',
            companies,
            'Particulars',
            body
        );
    }

    function renderSection(sec, rows, companies, newIds) {
        var mine = rows.filter(function (r) {
            return r.cls === sec.cls;
        });

        if (!mine.length) {
            return '';
        }

        var body = mine.map(function (r) {
            var value = r.value
                ? '<div class="item-key">' + esc(r.value) + '</div>'
                : '';

            return '<tr>' +
                '<td>' +
                '<div class="item-name">' + esc(r.desc || r.key) + '</div>' +
                value +
                '</td>' +
                companies.map(function (c) {
                    return cell(
                        c,
                        r,
                        newIds.has(Number(c.responseId))
                    );
                }).join('') +
                '</tr>';
        }).join('');

        return tableShell(
            sec.title,
            companies,
            'Cover / Clause / Condition',
            body
        );
    }

    function render(companies, slip) {
        var newIds = new Set();

        companies.forEach(function (c) {
            var id = Number(c.responseId || 0);

            if (id > 0 && !previousResponseIds.has(id) && !firstLoad) {
                newIds.add(id);
            }
        });

        if (!companies.length) {
            content.className = '';

            content.innerHTML =
                renderQuotationInfo(slip, []) +
                '<div class="empty-message">' +
                'This quotation has not been sent to any insurance company yet.<br>' +
                'Use <strong>Send to Insurance Company</strong> on the Generate Slip page first.' +
                '</div>';

            document.getElementById('responseSummary').textContent = '';

            firstLoad = false;
            return;
        }

        var rows = buildRows(slip, companies);

        // Order: Premium & Capacity Comparison, then Sum Insured & Premium, then the item-wise sections.
        var html =
            renderSummary(companies) +
            renderQuotationInfo(slip, companies);

        SECTIONS.forEach(function (sec) {
            html += renderSection(sec, rows, companies, newIds);
        });

        if (!rows.length) {
            html += '<div class="empty-message">' +
                'No item-wise insurer response details available.' +
                '</div>';
        }

        content.className = '';
        content.innerHTML = html;

        var received = companies.filter(function (c) {
            return Number(c.responseId || 0) > 0;
        }).length;

        document.getElementById('responseSummary').textContent =
            received + ' Responses Received | ' +
            (companies.length - received) + ' Pending';

        previousResponseIds = new Set(
            companies
                .filter(function (c) {
                    return Number(c.responseId || 0) > 0;
                })
                .map(function (c) {
                    return Number(c.responseId);
                })
        );

        firstLoad = false;
    }

    // ---------- load saved SAT quotation ----------
    async function loadSlip() {
        var quote = await getJson(
            '/api/sat/quotes/' + encodeURIComponent(quotationId)
        );

        // Support either a direct quotation object or an API data wrapper.
        if (quote && quote.data && typeof quote.data === 'object') {
            quote = quote.data;
        }

        var clauses = [];

        try {
            var all = await getJson('/api/sat/lookups/clauses');

            var selected = String(
                pick(quote, 'clausesRequired') || ''
            ).split(',')
                .map(function (x) {
                    return x.trim().toLowerCase();
                })
                .filter(Boolean);

            clauses = (Array.isArray(all) ? all : []).filter(function (c) {
                return selected.indexOf(
                    String(pick(c, 'clauseId')).toLowerCase()
                ) >= 0;
            }).map(function (c) {
                return String(pick(c, 'clauseName') || '');
            });

        } catch (e) {
            console.warn('SAT clauses not loaded:', e);
        }

        // Sum Insured: use the saved value when available.
        // Annexure total is used only as a fallback for Sum Insured.
        var rowsTotal = (pick(quote, 'annexureRows') || []).reduce(
            function (t, r) {
                return t +
                    num(pick(r, 'materialDamage')) +
                    num(pick(r, 'businessInterruption'));
            },
            0
        );

        var savedSumInsured = pick(quote, 'sumInsured');

        var sumInsured = savedSumInsured !== undefined
            ? num(savedSumInsured)
            : rowsTotal;

        // IMPORTANT:
        // GST values must be read from the saved SAT quotation.
        // Do not calculate GST or premium on Add To Compare.
        var gstPercent = pick(quote, 'gstPercent');
        var gstAmount = pick(quote, 'gstAmount');
        var premiumWithGst = pick(quote, 'premiumWithGst');

        return {
            quoteNumber: pick(quote, 'quoteNumber'),
            insuredName: pick(quote, 'insuredName'),
            clauses: clauses,
            sumInsured: sumInsured,
            gstPercent: gstPercent,
            gstAmount: gstAmount,
            premiumWithGst: premiumWithGst
        };
    }

    // ---------- load comparison ----------
    async function loadComparison() {
        if (quotationId <= 0) {
            content.textContent = 'Invalid QuotationId.';
            return;
        }

        try {
            if (firstLoad) {
                content.textContent = 'Loading comparison...';
            }

            var result = await getJson(
                '/api/sat/rfq-comparison?quotationId=' +
                encodeURIComponent(quotationId)
            );

            if (result.success !== true) {
                throw new Error(
                    result.message || 'Unable to load comparison.'
                );
            }

            var companies = (result.data || []).map(function (c) {
                return Object.assign({}, c);
            });

            // Load quotation values. A failure here must not hide insurer answers.
            var slip = {};

            try {
                slip = await loadSlip();
            } catch (e) {
                console.warn('SAT quotation not loaded:', e);
            }

            // Load insurance company names.
            var names = {};

            try {
                var list = await getJson(
                    '/api/insurance-company-rfq/companies'
                );

                (
                    Array.isArray(list)
                        ? list
                        : (list.data || list.items || list.companies || [])
                ).forEach(function (c) {
                    var id = pick(c, 'companyId');
                    var nm = pick(c, 'companyName');

                    if (id !== undefined && nm) {
                        names[String(id)] = String(nm);
                    }
                });

            } catch (e) {
                console.warn('Insurance company names not loaded:', e);
            }

            companies.forEach(function (c) {
                c.companyName =
                    names[String(c.companyId)] ||
                    c.companyName ||
                    ('Insurance Company ' + c.companyId);
            });

            var number = slip.quoteNumber || String(quotationId);

            document.getElementById('quoteInfo').textContent =
                'RFQ Number: ' + number +
                (slip.insuredName
                    ? '  |  Insured: ' + slip.insuredName
                    : '');

            render(companies, slip);

        } catch (error) {
            console.error('SAT comparison error:', error);

            content.className = '';
            content.innerHTML =
                '<div class="empty-message">' +
                esc(error.message) +
                '</div>';
        }
    }

    window.loadComparison = loadComparison;

    document.getElementById('btnCompareBack').addEventListener(
        'click',
        function () {
            window.history.back();
        }
    );

    document.getElementById('btnCompareRefresh').addEventListener(
        'click',
        loadComparison
    );

    document.getElementById('logoutBtn').addEventListener(
        'click',
        function () {
            sessionStorage.clear();
            window.location.replace('/AdminLogin.html');
        }
    );

    loadComparison();

    // Refresh insurer responses every 30 seconds.
    window.setInterval(loadComparison, 30000);

})();