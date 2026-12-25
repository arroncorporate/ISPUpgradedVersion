/* =========================================================================
   Engineering Above Risk - premium-calc.js
   Behaviour ported 1:1 from Engineering_Above_Risk_Calc_Master.aspx / .aspx.cs
   (calculation maths, project period <-> dates, company code -> insured name,
   location-wise form, add-on / clause / deductible / special condition /
   exclusion sections).  Requires jQuery + select2 (loaded in premium-calc.html).
   ========================================================================= */
(function () {
    'use strict';

    /* ------------------------------------------------------------------ */
    /* helpers                                                            */
    /* ------------------------------------------------------------------ */
    var $ = window.jQuery;
    var API = '/EngineeringAboveRisk';
    var MAX_LOCATIONS = 25;
    var GST_RATE = 0.18;

    function el(id) { return document.getElementById(id); }
    function num(v) { var n = parseFloat(String(v == null ? '' : v).replace(/,/g, '')); return isFinite(n) ? n : 0; }
    function setText(id, v) { var e = el(id); if (e) e.textContent = v; }
    function setVal(id, v) { var e = el(id); if (e) e.value = v == null ? '' : v; }
    function getVal(id) { var e = el(id); return e ? e.value : ''; }
    function esc(v) { return String(v == null ? '' : v).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;'); }
    function money(v) { return new Intl.NumberFormat('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 }).format(num(v)); }
    function pick(o) { for (var i = 1; i < arguments.length; i++) { var k = arguments[i]; if (o && o[k] !== undefined && o[k] !== null) return o[k]; } return undefined; }
    function asBool(v) { return v === true || v === 1 || v === '1' || String(v == null ? '' : v).toLowerCase() === 'true' || String(v == null ? '' : v).toLowerCase() === 'yes'; }
    function clauseIdOf(c) { return pick(c, 'clauseId', 'ClauseId', 'ear_ClauseId', 'Ear_ClauseID', 'fk_ClauseId', 'FK_ClauseId', 'ear_AboveClauseId', 'Ear_AboveClauseId', 'fk_Ear_ClauseId', 'FK_Ear_ClauseId', 'clauseID', 'ClauseID'); }


    function authHeaders(extra) {
        var h = Object.assign(
            { 'Accept': 'application/json' },
            extra || {}
        );

        // JWT token: check both storage locations
        var t = sessionStorage.getItem('authToken') ||
            localStorage.getItem('authToken') ||
            '';

        if (!t) {
            throw new Error('JWT token missing. Please log in again.');
        }

        h['Authorization'] = 'Bearer ' + t;

        var u = sessionStorage.getItem('loginId') ||
            sessionStorage.getItem('OTPUserID');

        if (u) h['X-Login-Id'] = String(u);

        var lt = sessionStorage.getItem('loginType') ||
            sessionStorage.getItem('TempLoginType');

        if (lt) h['X-Login-Type'] = String(lt);

        var loc = sessionStorage.getItem('LocationID') ||
            sessionStorage.getItem('TempLocation');

        if (loc) h['X-Location-Id'] = String(loc);

        return h;
    }

    function authHeadersOld(extra) {
        var h = Object.assign({ 'Accept': 'application/json' }, extra || {});
        var t = sessionStorage.getItem('authToken');
        if (t) h['Authorization'] = 'Bearer ' + t;
        var u = sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID');
        if (u) h['X-Login-Id'] = String(u);
        var lt = sessionStorage.getItem('loginType') || sessionStorage.getItem('TempLoginType');
        if (lt) h['X-Login-Type'] = String(lt);
        var loc = sessionStorage.getItem('LocationID') || sessionStorage.getItem('TempLocation');
        if (loc) h['X-Location-Id'] = String(loc);
        return h;
    }
    async function request(url, options) {
        options = options || {};
        var hdr = authHeaders(options.body ? { 'Content-Type': 'application/json' } : {});
        var r = await fetch(url, Object.assign({}, options, { headers: Object.assign(hdr, options.headers || {}), cache: 'no-store' }));
        var raw = await r.text(), data = null;
        try { data = raw ? JSON.parse(raw) : null; } catch (e) { data = raw; }
        // if (!r.ok) {
        //   var msg = typeof data === 'string' ? data : (data && (data.message || data.Message || data.title)) || ('Request failed (' + r.status + ')');
        //   var err = new Error(msg); err.status = r.status; throw err;
        // }

        if (!r.ok) {
            if (r.status === 401) {
                sessionStorage.removeItem('authToken');
                localStorage.removeItem('authToken');
                window.location.replace('/AdminLogin.html');
                throw new Error('Session expired. Please log in again.');
            }

            var msg = typeof data === 'string'
                ? data
                : (data && (data.message || data.Message || data.title))
                || ('Request failed (' + r.status + ')');

            var err = new Error(msg);
            err.status = r.status;
            throw err;
        }

        return data;
    }

    function notice(msg, type) {
        var n = el('message'); if (!n) return;
        n.textContent = msg || '';
        n.className = 'ear-notice' + (msg ? ' show ' + (type || 'error') : '');
        if (msg && n.scrollIntoView) n.scrollIntoView({ behavior: 'smooth', block: 'nearest' });
    }
    function warn(msg, title) {
        if (window.Swal) return Swal.fire({ icon: 'warning', title: title || 'Validation', text: msg });
        alert(msg); return Promise.resolve();
    }

    // normalise API rows -> {value,text}
    function norm(rows) {
        return (Array.isArray(rows) ? rows : []).map(function (r) {
            if (r == null) return null;
            if (typeof r !== 'object') return { value: String(r), text: String(r) };
            var v = pick(r, 'value', 'Value', 'id', 'Id', 'code', 'coCode');
            var t = pick(r, 'text', 'Text', 'name', 'Name', 'label');
            return { value: v == null ? '' : String(v), text: t == null ? String(v == null ? '' : v) : String(t) };
        }).filter(Boolean);
    }
    function fill(sel, rows, placeholder, placeholderValue, keep) {
        if (typeof sel === 'string') sel = el(sel);
        if (!sel) return;
        var old = sel.value;
        sel.innerHTML = '';
        if (placeholder !== null && placeholder !== undefined) {
            var o = document.createElement('option'); o.value = placeholderValue == null ? '' : placeholderValue; o.textContent = placeholder; sel.appendChild(o);
        }
        rows.forEach(function (r) { var o = document.createElement('option'); o.value = r.value; o.textContent = r.text; sel.appendChild(o); });
        if (keep && Array.prototype.some.call(sel.options, function (o) { return o.value === old; })) sel.value = old;
    }

    /* decimal-only typing (aspx CheckDecimalValue / isNumberKey) */
    function decimalOnly(e) {
        var t = e.target, v = t.value;
        var clean = v.replace(/[^0-9.]/g, '');
        var p = clean.indexOf('.');
        if (p >= 0) clean = clean.slice(0, p + 1) + clean.slice(p + 1).replace(/\./g, '');
        if (clean !== v) t.value = clean;
    }

    /* ------------------------------------------------------------------ */
    /* state                                                              */
    /* ------------------------------------------------------------------ */
    var S = {
        uniqueNumber: '',       // Quote No generated on first save; reused on every update
        locations: [],          // saved locations
        detailRows: [],         // rows of the location being edited
        editingNo: 0,           // 0 = adding a new location
        action: 'add',
        masters: { addons: [], clauses: [], deductibles: [], special: [], exclusions: [] },
        selectedEntityName: '',
        mainInstall: 'no-installment',
        loaded: false
    };
    var qs = new URLSearchParams(location.search);
    function queryValue() { for (var i = 0; i < arguments.length; i++) { var wanted = String(arguments[i]).toLowerCase(); var entry = Array.from(qs.entries()).find(function (x) { return x[0].toLowerCase() === wanted; }); if (entry && entry[1] !== '') return entry[1]; } return ''; }

    /* ------------------------------------------------------------------ */
    /* date + project period  (earParseProjectDate / earCalculateProjectMonths ...) */
    /* ------------------------------------------------------------------ */
    function parseISO(v) {
        var m = /^(\d{4})-(\d{2})-(\d{2})/.exec(String(v || ''));
        if (!m) return null;
        var y = +m[1], mo = +m[2] - 1, d = +m[3], dt = new Date(y, mo, d);
        return (dt.getFullYear() === y && dt.getMonth() === mo && dt.getDate() === d) ? dt : null;
    }
    function toISO(d) {
        if (!d) return '';
        return d.getFullYear() + '-' + String(d.getMonth() + 1).padStart(2, '0') + '-' + String(d.getDate()).padStart(2, '0');
    }
    // .NET DateTime.AddMonths semantics (day is clamped to the end of the target month)
    function addMonths(d, n) {
        var y = d.getFullYear(), m = d.getMonth() + n, day = d.getDate();
        var last = new Date(y, m + 1, 0).getDate();
        return new Date(y, m, Math.min(day, last));
    }
    function projectMonths(start, end) {
        if (!start || !end || end < start) return 0;
        var months = (end.getFullYear() - start.getFullYear()) * 12 + (end.getMonth() - start.getMonth());
        if (end.getDate() < start.getDate() - 1) months--;     // start + N months - 1 day convention
        return Math.max(1, Math.min(200, months));
    }
    function period() { return parseInt(getVal('DDLPolicyPeriod'), 10) || 0; }

    function syncPeriodFromDates() {
        var s = parseISO(getVal('TxtStartDate')), e = parseISO(getVal('TxtEndDate'));
        if (!s || !e) return;
        if (e < s) {
            setVal('DDLPolicyPeriod', '');
            warn('Project End Date cannot be earlier than Project Start Date.');
            onPeriodChanged();
            return;
        }
        setVal('DDLPolicyPeriod', String(projectMonths(s, e)));
        onPeriodChanged();
    }
    function onProjectStartChanged() {
        var s = parseISO(getVal('TxtStartDate'));
        if (!s) return;
        if (getVal('TxtEndDate')) syncPeriodFromDates();
        else if (period() > 0) {                     // period chosen first -> derive end date
            var end = addMonths(s, period()); end.setDate(end.getDate() - 1);
            setVal('TxtEndDate', toISO(end)); onPeriodChanged();
        }
    }
    function onProjectEndChanged() {
        if (parseISO(getVal('TxtStartDate')) && parseISO(getVal('TxtEndDate'))) syncPeriodFromDates();
    }
    function onPeriodDropdownChanged() {
        var s = parseISO(getVal('TxtStartDate')), p = period();
        if (!s) {
            setVal('DDLPolicyPeriod', '');
            if (p > 0) warn('Please select Project Start Date first.');
            onPeriodChanged(); return;
        }
        if (p > 0) {
            var end = addMonths(s, p); end.setDate(end.getDate() - 1);
            setVal('TxtEndDate', toISO(end));
        }
        onPeriodChanged();
    }
    // everything that depends on Project Period (earSyncEQRateForProjectPeriod + PolicyPeriodEvent)
    function onPeriodChanged() {
        var p = period();
        if (p > 0 && el('earLocationCard').classList.contains('open')) {
            var c = pcCounts(p);
            setVal('earPc10Months', c.pc10); setVal('earPc24Months', c.pc24);
            syncEqRateFromAnnual();
            if (S.stfiFor === startInception() && stfiAnnual() > 0) setStfiRate(stfiAnnual()); else loadStfiRate();
            calcLocationForm();
        }
        S.locations = S.locations.map(function (l) { return recalcSaved(l); });
        renderLocations();
    }
    function pcCounts(p) {
        if (p > 12) return { pc10: 10, pc24: p - 12 };
        return { pc10: p > 2 ? p - 2 : 0, pc24: 0 };
    }
    function eqPeriodRate(annual) {
        var p = period();
        return (annual > 0 && p > 0) ? (annual / 12) * p : annual;
    }

    /* ------------------------------------------------------------------ */
    /* PREMIUM MATHS  (earCalculatePremiumCalc, identical formulae)        */
    /* ------------------------------------------------------------------ */
    function terrorismSlabs(escalationTotal, p) {
        var slabs = [[0, 500, 0.21], [500, 1000, 0.18], [1000, 1500, 0.18], [1500, 2500, 0.13], [2500, 5000, 0.09], [5000, 10000, 0.07], [10000, Infinity, 0.05]];
        var cr = escalationTotal / 10000000, total = 0;
        slabs.forEach(function (s) {
            if (cr > s[0]) {
                var rupees = (Math.min(cr, s[1]) - s[0]) * 10000000;
                var rate = (s[2] / 12) * p;
                total += Math.round(rupees * rate / 1000);
            }
        });
        return total;
    }
    function calc(i, p) {
        var si = num(i.totalSI);
        var fMonthTotal = num(i.rateFMonth);
        var tenMonthTotal = num(i.pc10Months) * num(i.rateTenMonth);
        var t24MonthTotal = num(i.pc24Months) * num(i.rate24Month);
        var basicRate = fMonthTotal + tenMonthTotal + t24MonthTotal;
        var discountAmt = basicRate * (num(i.discount) / 100);
        var rateAfterDiscount = basicRate - discountAmt;
        var basicPremium = si * (rateAfterDiscount / 100);
        var totalEARPremium = basicPremium;
        var stfiAmt = si * ((i.stfiChecked ? num(i.stfiRate) : 0) / 1000);
        var eqAmt = si * ((i.eqChecked ? num(i.eqRate) : 0) / 1000);
        var natcatTotal = totalEARPremium + stfiAmt + eqAmt;
        var natcatDiscountAmt = natcatTotal * (num(i.natcatDiscount) / 100);
        var afterNatcat = natcatTotal - natcatDiscountAmt;
        var escalationAmt = si * (num(i.escalation) / 100);
        var escalationTotal = si + escalationAmt;
        var terrorismRate = (0.21 / 12) * p;
        var terrorismAmt = i.terrorism500 ? terrorismSlabs(escalationTotal, p) : 0;
        var longTermAmt = terrorismAmt * (num(i.longTermDiscount) / 100);
        var totalPremium = afterNatcat + terrorismAmt - longTermAmt;
        var gstAmt = totalPremium * GST_RATE;
        var finalPremium = totalPremium + gstAmt;
        var opt = i.installOption || 'no-installment';
        var n = opt === 'quarterly' ? 4 : opt === 'half-yearly' ? 2 : 1;
        var first = finalPremium / n;
        return {
            fMonthTotal: fMonthTotal, tenMonthTotal: tenMonthTotal, t24MonthTotal: t24MonthTotal,
            basicRate: basicRate, discountAmt: discountAmt, rateAfterDiscount: rateAfterDiscount,
            basicPremium: basicPremium, totalEARPremium: totalEARPremium, stfiAmt: stfiAmt, eqAmt: eqAmt,
            natcatTotal: natcatTotal, natcatDiscountAmt: natcatDiscountAmt, afterNatcat: afterNatcat,
            escalationAmt: escalationAmt, escalationTotal: escalationTotal, terrorismRate: terrorismRate,
            terrorismAmt: terrorismAmt, longTermAmt: longTermAmt, totalPremium: totalPremium, gstAmt: gstAmt,
            finalPremium: finalPremium, noOfInstallment: n, firstInstallment: first, otherInstallment: n > 1 ? first : 0
        };
    }
    function recalcSaved(l) {
        var c = pcCounts(period());
        if (period() > 0) {
            l.pc10Months = c.pc10; l.pc24Months = c.pc24;
            l.eqRate = eqPeriodRate(num(l.locationRate));
            if (num(l.stfiAnnualRate) > 0) l.stfiRate = stfiPeriodRate(l.stfiAnnualRate);
        }
        return Object.assign(l, calc(l, period()));
    }

    /* ------------------------------------------------------------------ */
    /* location form                                                      */
    /* ------------------------------------------------------------------ */
    function eqRaw() { var e = el('earPcEQRate'); var r = e && e.getAttribute('data-raw-value'); return (r !== null && r !== '' && !isNaN(parseFloat(r))) ? parseFloat(r) : num(e && e.value); }
    function setEqRate(v) { var e = el('earPcEQRate'); var x = parseFloat(v); if (isNaN(x)) x = 0; e.value = x.toFixed(3); e.setAttribute('data-raw-value', String(x)); }
    function syncEqRateFromAnnual() { setEqRate(eqPeriodRate(num(getVal('earLocRate')))); }

    /* STFI (aspx GetServiceTax + PolicyPeriodEvent): annual master rate by start date, rate = annual / 12 x Project Period (n3) */
    function stfiPeriodRate(annual) { var a = num(annual), p = period(); return (a > 0 && p > 0) ? Math.round((a / 12) * p * 1000) / 1000 : a; }
    function stfiAnnual() { var e = el('earPcSTFIRate'), r = e && e.getAttribute('data-annual'); return (r !== null && r !== '' && !isNaN(parseFloat(r))) ? parseFloat(r) : 0; }
    function setStfiRate(annual) { var a = parseFloat(annual); if (isNaN(a)) a = 0; var e = el('earPcSTFIRate'); e.setAttribute('data-annual', String(a)); e.value = a > 0 ? stfiPeriodRate(a).toFixed(3) : '0'; }
    function setStfiFromTyped() { var p = period(), v = num(getVal('earPcSTFIRate')); el('earPcSTFIRate').setAttribute('data-annual', String(p > 0 ? v * 12 / p : v)); }
    function stfiAnnualFrom(d, months) {
        var a = num(pick(d, 'stfiAnnualRate', 'StfiAnnualRate'));
        if (a > 0) return a;
        var r = num(pick(d, 'stfiRate', 'StfiRate', 'STFIRate'));
        return r > 0 ? (months > 0 ? r * 12 / months : r) : 0;
    }
    function startInception() { return getVal('TxtStartDate') || getVal('TxtPolicyStartDate') || ''; }
    async function loadStfiRate() {
        var inc = startInception();
        if (S.stfiFor === inc && S.stfiAnnual > 0) { setStfiRate(S.stfiAnnual); calcLocationForm(); return; }
        try {
            var d = await request(API + '/LocationRates?' + new URLSearchParams({ stateId: 0, districtId: 0, inceptionDate: inc, policyMonths: period() || 12 }));
            var a = stfiAnnualFrom(d || {}, period() || 12);
            S.stfiAnnual = a; S.stfiFor = inc;
            if (a > 0) { setStfiRate(a); calcLocationForm(); }
        } catch (e) { notice('Could not load STFI rate: ' + e.message); }
    }

    function formInput() {
        var opt = document.querySelector('input[name="earPcInstallOption"]:checked');
        return {
            totalSI: num(getVal('earTotalSI')),
            rateFMonth: num(getVal('earPcRateFMonth')), pc10Months: num(getVal('earPc10Months')), rateTenMonth: num(getVal('earPcRateTenMonth')),
            pc24Months: num(getVal('earPc24Months')), rate24Month: num(getVal('earPcRate24Month')),
            discount: num(getVal('earPcDiscount')),
            stfiChecked: el('earPcSTFI').checked, stfiRate: num(getVal('earPcSTFIRate')),
            eqChecked: el('earPcEQ').checked, eqRate: eqRaw(),
            natcatDiscount: num(getVal('earPcNatcatDiscount')), escalation: num(getVal('earPcEscalation')),
            terrorism500: el('earPcTerrorism500').checked, longTermDiscount: num(getVal('earPcLongTermDiscount')),
            installOption: opt ? opt.value : 'no-installment'
        };
    }
    function calcLocationForm() {
        var i = formInput(), r = calc(i, period());
        setText('earPcFMonthTotal', r.fMonthTotal.toFixed(3)); setText('earPcTenMonthTotal', r.tenMonthTotal.toFixed(3)); setText('earPc24MonthTotal', r.t24MonthTotal.toFixed(3));
        setText('earPcBasicRate', r.basicRate.toFixed(3)); setText('earPcDiscountAmt', r.discountAmt.toFixed(3)); setText('earPcRateAfterDiscount', r.rateAfterDiscount.toFixed(3));
        setText('earPcSumInsured', i.totalSI.toFixed(2)); setText('earPcRate', r.rateAfterDiscount.toFixed(3));
        setText('earPcBasicPremium', r.basicPremium.toFixed(2)); setText('earPcTotalEARPremium', r.totalEARPremium.toFixed(2));
        setText('earPcSTFIAmt', r.stfiAmt.toFixed(2)); setText('earPcEQAmt', r.eqAmt.toFixed(2));
        setText('earPcNatcatTotal', r.natcatTotal.toFixed(2)); setText('earPcNatcatDiscountAmt', r.natcatDiscountAmt.toFixed(2)); setText('earPcAfterNatcat', r.afterNatcat.toFixed(2));
        setText('earPcEscalationAmt', r.escalationAmt.toFixed(2)); setText('earPcEscalationTotal', r.escalationTotal.toFixed(2));
        setText('earPcTerrorismRate', r.terrorismRate.toFixed(3)); setText('earPcTerrorismAmt', r.terrorismAmt.toFixed(2)); setText('earPcLongTermAmt', r.longTermAmt.toFixed(2));
        setText('earPcTotalPremium', r.totalPremium.toFixed(2)); setText('earPcGSTAmt', r.gstAmt.toFixed(2)); setText('earPcFinalPremium', r.finalPremium.toFixed(2));
        setText('earPcNoOfInstallment', r.noOfInstallment); setText('earPcFirstInstallment', r.firstInstallment.toFixed(2)); setText('earPcOtherInstallment', r.otherInstallment.toFixed(2));
        return { input: i, result: r };
    }

    /* --- details for EAR policy rows --- */
    function renderDetailRows() {
        var body = el('earRowsBody'); body.innerHTML = '';
        S.detailRows.forEach(function (r, idx) {
            var tr = document.createElement('tr');
            tr.innerHTML = '<td><span class="sr-badge">' + (idx + 1) + '</span></td>' +
                '<td><input class="ear-heading-input" type="text" placeholder="Enter heading" data-k="heading" data-i="' + idx + '"></td>' +
                '<td><input class="ear-amount-input ear-si" type="text" data-k="amount" data-i="' + idx + '"></td>' +
                '<td><input class="ear-remarks-input" type="text" placeholder="Enter remarks" data-k="remarks" data-i="' + idx + '"></td>' +
                '<td><button type="button" class="ear-remove-btn" data-rm="' + idx + '" aria-label="Remove row">&times;</button></td>';
            tr.querySelector('[data-k=heading]').value = r.heading || '';
            tr.querySelector('[data-k=amount]').value = r.amount === '' || r.amount == null ? '0' : r.amount;
            tr.querySelector('[data-k=remarks]').value = r.remarks || '';
            body.appendChild(tr);
        });
        calcTotalSI();
    }
    function calcTotalSI() {
        var total = 0;
        S.detailRows.forEach(function (r) { total += num(r.amount); });
        setVal('earTotalSI', total.toFixed(2));
        setText('LblTotalCost', money(total + S.locations.reduce(function (s, l) { return s + (l.locationNo === (S.editingNo || -1) ? 0 : num(l.totalSI)); }, 0)));
        calcLocationForm();
    }

    function usedNos() { var u = {}; S.locations.forEach(function (l) { u[l.locationNo] = true; }); return u; }
    function populateLocNo(selected) {
        var sel = el('earLocNo'), used = usedNos(); sel.innerHTML = '';
        for (var i = 1; i <= MAX_LOCATIONS; i++) {
            var o = document.createElement('option'); o.value = String(i); o.textContent = 'Location ' + i + (used[i] ? ' (saved)' : ''); sel.appendChild(o);
        }
        if (selected) sel.value = String(selected);
    }
    function nextFreeNo() { var u = usedNos(); for (var i = 1; i <= MAX_LOCATIONS; i++) if (!u[i]) return i; return MAX_LOCATIONS; }

    /* company names for the location (earSyncLocationCompanyDropdown) */
    function stripSuffix(t) { return String(t || '').replace(/\s*\([^)]*\)\s*$/, '').trim(); }
    function selectedCompanyNames() {
        var names = [];
        $('#ddlListedCompanyCode option:selected').each(function () { var n = stripSuffix($(this).text()); if (n && names.indexOf(n) === -1) names.push(n); });
        return names;
    }
    function syncLocationCompanyDropdown(preserve) {
        var sel = el('ddlEARLocationCompanyNameDisplay');
        var prev = preserve === false ? '' : (sel.value || '');
        var names = selectedCompanyNames();
        fill(sel, names.map(function (n) { return { value: n, text: n }; }), 'Select', '');
        if (prev && names.indexOf(prev) >= 0) sel.value = prev;
    }
    function syncClientFromCompanyCodes() {
        var codes = ($('#ddlListedCompanyCode').val() || []).filter(function (x) { return x && x !== '0'; });
        setVal('hfSelectedCompanyCodes', codes.join(', '));
        var names = selectedCompanyNames();
        el('TxtNameofInsured').value = names.join(', ');      // Insured Name = all selected companies
        syncLocationCompanyDropdown(true);
        var has = $('#ddlListedCompanyCode option:selected').length > 0;
        $('#ddlListedCompanyCode').next('.select2-container').find('.select2-selection--multiple').toggleClass('has-companies', has);
    }

    function resetLocationForm(no) {
        S.editingNo = 0; S.action = 'add';
        populateLocNo(no || nextFreeNo());
        syncLocationCompanyDropdown(false);
        setVal('TxtDescription', ''); setVal('ddlState', '0');
        fill('ddlDistricts', [], 'Select District', '0');
        setText('lblZone', ''); setText('LblRate', ''); setText('LblRiskCodePopup', ''); setVal('earLocRate', '0');
        setVal('earProjectName', getVal('TxtPrincipal')); setText('earProjectNameEcho', getVal('TxtPrincipal'));
        var c = pcCounts(period());
        setVal('earPcRateFMonth', 0); setVal('earPc10Months', c.pc10); setVal('earPcRateTenMonth', 0);
        setVal('earPc24Months', c.pc24); setVal('earPcRate24Month', 0);
        setVal('earPcDiscount', 0); setStfiRate(0); setEqRate(0);
        setVal('earPcNatcatDiscount', 0); setVal('earPcEscalation', 0); setVal('earPcLongTermDiscount', 0);
        el('earPcSTFI').checked = true; el('earPcEQ').checked = true; el('earPcTerrorism500').checked = false;
        document.querySelector('input[name="earPcInstallOption"][value="no-installment"]').checked = true;
        S.detailRows = [{ heading: '', amount: '0', remarks: '' }];
        renderDetailRows();
    }

    // Fields that must be filled before a location can be added
    var LOCATION_REQUIRED = [
        ['ddlInsuranceCompany', 'Insurance Company'],
        ['TxtPolicyStartDate', 'Policy Start Date'],
        ['TxtPolicyEndDate', 'Policy End Date'],
        ['TxtStartDate', 'Project Start Date'],
        ['TxtEndDate', 'Project End Date']
    ];
    function validateBeforeAddLocation() {
        var missing = [];
        LOCATION_REQUIRED.forEach(function (f) {
            var c = el(f[0]); if (!c) return;
            var v = String(c.value || '').trim();
            var empty = !v || (c.tagName === 'SELECT' && v === '0');
            c.classList.toggle('is-invalid', empty);
            if (empty) missing.push(f);
        });
        if (missing.length) {
            var first = el(missing[0][0]);
            if (first.scrollIntoView) first.scrollIntoView({ behavior: 'smooth', block: 'center' });
            first.focus();
            warn('Please fill the required field(s): ' + missing.map(function (f) { return f[1]; }).join(', ') + '.', 'Required');
            return false;
        }
        return true;
    }
    function clearRequiredHighlight() { this.classList.remove('is-invalid'); }

    function openLocation() {
        if (S.locations.length >= MAX_LOCATIONS && !S.editingNo) { warn('Maximum ' + MAX_LOCATIONS + ' locations can be added.'); return; }
        if (!validateBeforeAddLocation()) return;
        notice('');
        resetLocationForm();
        showLocationCard(true);
        loadStfiRate();
    }
    function showLocationCard(open) {
        var card = el('earLocationCard');
        card.style.display = open ? 'block' : 'none';
        card.classList.toggle('open', open);
        if (open && card.scrollIntoView) card.scrollIntoView({ behavior: 'smooth', block: 'start' });
    }
    function closeLocation() { showLocationCard(false); S.editingNo = 0; S.action = 'add'; }

    async function loadDistricts(stateId, selected) {
        fill('ddlDistricts', [], 'Select District', '0');
        if (!stateId) return;
        try {
            var rows = await request(API + '/Districts?stateId=' + encodeURIComponent(stateId));
            fill('ddlDistricts', norm(rows), 'Select District', '0');
            if (selected) {
                var d = el('ddlDistricts');
                if (!Array.prototype.some.call(d.options, function (o) { return o.value === String(selected); })) {
                    var o = document.createElement('option'); o.value = String(selected); o.textContent = 'District ' + selected; d.appendChild(o);
                }
                d.value = String(selected);
            }
        } catch (e) { notice('Could not load districts: ' + e.message); }
    }

    // occupancy / state / district -> zone, EQ rate, risk code, master rates (PushEARRatesToModal)
    async function loadLocationRates() {
        var occ = getVal('TxtDescription'), sid = parseInt(getVal('ddlState'), 10) || 0, did = parseInt(getVal('ddlDistricts'), 10) || 0;
        var hasOcc = !!occ;
        if (!hasOcc && !(sid > 0 && did > 0)) return;
        var inception = startInception();
        try {
            var d = await request(API + '/LocationRates?' + new URLSearchParams({ occupancy: occ, stateId: sid, districtId: did, inceptionDate: inception, policyMonths: period() || 12 }));
            d = d || {};
            var annual = num(pick(d, 'eqAnnualRate', 'EqAnnualRate'));
            setText('lblZone', pick(d, 'zone', 'Zone') || '');
            setText('LblRiskCodePopup', pick(d, 'riskCode', 'RiskCode') || '');
            setText('LblRate', annual ? annual.toString() : '');
            setVal('earLocRate', annual);
            var p = period();
            if (hasOcc) {
                setVal('earPcRateFMonth', num(pick(d, 'rateFMonth', 'RateFMonth')));
                setVal('earPcRateTenMonth', num(pick(d, 'rateTenMonth', 'RateTenMonth')));
                setVal('earPcRate24Month', num(pick(d, 'rate24Month', 'Rate24Month')));
                if (p > 0) { var c = pcCounts(p); setVal('earPc10Months', c.pc10); setVal('earPc24Months', c.pc24); }
                else { setVal('earPc10Months', num(pick(d, 'pc10Months', 'Pc10Months'))); setVal('earPc24Months', num(pick(d, 'pc24Months', 'Pc24Months'))); }
            }
            var stfiA = stfiAnnualFrom(d, p || 12);
            if (stfiA > 0) { S.stfiAnnual = stfiA; S.stfiFor = inception; setStfiRate(stfiA); }
            if (p > 0 || annual > 0) syncEqRateFromAnnual();
            calcLocationForm();
        } catch (e) { notice('Could not load rates for the selected occupancy / district: ' + e.message); }
    }

    function validateLocation() {
        var no = getVal('earLocNo');
        if (!no || no === '0') return 'Please enter a Location Number.';
        if (!getVal('TxtDescription').trim()) return 'Please select Occupancy.';
        if (!(parseInt(getVal('ddlState'), 10) > 0)) return 'Please select State.';
        if (!(parseInt(getVal('ddlDistricts'), 10) > 0)) return 'Please select District / City.';
        if (!(num(getVal('earLocRate')) > 0)) return 'EQ Zone / Rate is not available for the selected District.';
        var used = usedNos();
        if (used[+no] && +no !== S.editingNo) return 'Location ' + no + ' is already saved. Choose another Location No. or edit the saved one.';
        return '';
    }
    function saveLocation() {
        var err = validateLocation();
        if (err) { warn(err); return; }
        var c = calcLocationForm(), i = c.input, r = c.result;
        var stSel = el('ddlState'), diSel = el('ddlDistricts');
        var loc = Object.assign({
            locationNo: +getVal('earLocNo'),
            companyName: getVal('ddlEARLocationCompanyNameDisplay'),
            occupancy: getVal('TxtDescription'),
            stateId: parseInt(stSel.value, 10) || 0, stateName: stSel.selectedIndex > 0 ? stSel.options[stSel.selectedIndex].text : '',
            districtId: parseInt(diSel.value, 10) || 0, districtName: diSel.selectedIndex > 0 ? diSel.options[diSel.selectedIndex].text : '',
            eqZone: (el('lblZone').textContent || '').trim(), locationRate: num(getVal('earLocRate')), stfiAnnualRate: stfiAnnual(),
            riskCode: (el('LblRiskCodePopup').textContent || '').trim(), projectName: getVal('earProjectName'),
            detailRows: S.detailRows.map(function (x, k) { return { sr: k + 1, heading: x.heading || '', amount: num(x.amount), remarks: x.remarks || '' }; })
        }, i, r);
        var idx = S.locations.findIndex(function (l) { return l.locationNo === (S.editingNo || loc.locationNo); });
        if (S.editingNo && idx >= 0) S.locations[idx] = loc; else S.locations.push(loc);
        S.locations.sort(function (a, b) { return a.locationNo - b.locationNo; });
        renderLocations();
        closeLocation();
        notice('Location ' + loc.locationNo + ' saved.', 'success');
    }

    function editLocation(no) {
        var l = S.locations.find(function (x) { return x.locationNo === no; });
        if (!l) return;
        S.editingNo = no; S.action = 'edit';
        populateLocNo(no);
        syncLocationCompanyDropdown(false);
        var cs = el('ddlEARLocationCompanyNameDisplay');
        if (l.companyName) {
            if (!Array.prototype.some.call(cs.options, function (o) { return o.value === l.companyName; })) { var o = document.createElement('option'); o.value = l.companyName; o.textContent = l.companyName; cs.appendChild(o); }
            cs.value = l.companyName;
        }
        setVal('TxtDescription', l.occupancy);
        if (l.occupancy && el('TxtDescription').value !== l.occupancy) { var oo = document.createElement('option'); oo.value = l.occupancy; oo.textContent = l.occupancy; el('TxtDescription').appendChild(oo); el('TxtDescription').value = l.occupancy; }
        setVal('ddlState', l.stateId || '0');
        loadDistricts(l.stateId, l.districtId).then(function () { if (l.districtName) { var d = el('ddlDistricts'); if (d.selectedIndex > 0 && /^District \d+$/.test(d.options[d.selectedIndex].text)) d.options[d.selectedIndex].text = l.districtName; } });
        setText('lblZone', l.eqZone || ''); setText('LblRate', l.locationRate ? String(l.locationRate) : ''); setText('LblRiskCodePopup', l.riskCode || '');
        setVal('earLocRate', l.locationRate || 0);
        setVal('earProjectName', l.projectName || ''); setText('earProjectNameEcho', l.projectName || '');
        setVal('earPcRateFMonth', l.rateFMonth); setVal('earPc10Months', l.pc10Months); setVal('earPcRateTenMonth', l.rateTenMonth);
        setVal('earPc24Months', l.pc24Months); setVal('earPcRate24Month', l.rate24Month);
        setVal('earPcDiscount', l.discount); if (num(l.stfiAnnualRate) > 0) setStfiRate(l.stfiAnnualRate); else { setVal('earPcSTFIRate', l.stfiRate); setStfiFromTyped(); } setEqRate(l.eqRate);
        setVal('earPcNatcatDiscount', l.natcatDiscount); setVal('earPcEscalation', l.escalation); setVal('earPcLongTermDiscount', l.longTermDiscount);
        el('earPcSTFI').checked = !!l.stfiChecked; el('earPcEQ').checked = !!l.eqChecked; el('earPcTerrorism500').checked = !!l.terrorism500;
        var ro = document.querySelector('input[name="earPcInstallOption"][value="' + (l.installOption || 'no-installment') + '"]') || document.querySelector('input[name="earPcInstallOption"][value="no-installment"]');
        ro.checked = true;
        S.detailRows = (l.detailRows && l.detailRows.length ? l.detailRows : [{ heading: '', amount: l.totalSI, remarks: '' }]).map(function (r) { return { heading: r.heading || '', amount: String(num(r.amount)), remarks: r.remarks || '' }; });
        renderDetailRows();
        showLocationCard(true);
    }
    async function deleteLocation(no) {
        var go = true;
        if (window.Swal) { var a = await Swal.fire({ title: 'Delete this location?', text: 'Location ' + no + ' will be removed.', icon: 'warning', showCancelButton: true, confirmButtonText: 'Delete' }); go = a.isConfirmed; }
        else go = confirm('Delete this location?');
        if (!go) return;
        S.locations = S.locations.filter(function (l) { return l.locationNo !== no; });
        if (S.editingNo === no) closeLocation();
        renderLocations();
    }
    function navLocation(dir) {
        if (!S.locations.length) return;
        var cur = S.editingNo || 0, list = S.locations.slice().sort(function (a, b) { return a.locationNo - b.locationNo; }), target;
        if (dir < 0) target = list.filter(function (l) { return l.locationNo < (cur || 999); }).pop();
        else target = list.filter(function (l) { return l.locationNo > cur; })[0];
        if (target) editLocation(target.locationNo);
    }

    /* ------------------------------------------------------------------ */
    /* saved locations grid + totals + main Premium Calculation           */
    /* ------------------------------------------------------------------ */
    var ICON_EDIT = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M12 20h9"></path><path d="M16.5 3.5a2.121 2.121 0 0 1 3 3L7 19l-4 1 1-4Z"></path></svg>';
    var ICON_DEL = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="3 6 5 6 21 6"></polyline><path d="M19 6l-1 14a2 2 0 0 1-2 2H8a2 2 0 0 1-2-2L5 6"></path><path d="M10 11v6"></path><path d="M14 11v6"></path><path d="M9 6V4a1 1 0 0 1 1-1h4a1 1 0 0 1 1 1v2"></path></svg>';
    function sum(k) { return S.locations.reduce(function (s, l) { return s + num(l[k]); }, 0); }
    function common(k, d) {
        if (!S.locations.length) return null;
        var first = num(S.locations[0][k]);
        return S.locations.every(function (l) { return Math.abs(num(l[k]) - first) < 1e-9; }) ? first : null;
    }
    function installCount() { return S.mainInstall === 'quarterly' ? 4 : S.mainInstall === 'half-yearly' ? 2 : 1; }

    function renderLocations() {
        var body = el('gvEARLocations'); body.innerHTML = '';
        S.locations.forEach(function (l) {
            var tr = document.createElement('tr');
            tr.innerHTML = '<td class="c">' + l.locationNo + '</td><td>' + esc(l.companyName || '') + '</td><td>' + esc(l.occupancy || '') + '</td><td>' + esc(l.stateName || '') + '</td><td class="c">' + esc(l.eqZone || '') + '</td>' +
                '<td class="r">' + money(l.totalSI) + '</td><td class="r">' + money(l.finalPremium) + '</td>' +
                '<td class="c"><div class="ear-actions"><button type="button" class="ear-icon-btn edit" title="Edit" data-edit="' + l.locationNo + '">' + ICON_EDIT + '</button><button type="button" class="ear-icon-btn delete" title="Delete" data-del="' + l.locationNo + '">' + ICON_DEL + '</button></div></td>';
            body.appendChild(tr);
        });
        if (!S.locations.length) body.innerHTML = '<tr><td class="empty" colspan="8">No locations saved yet.</td></tr>';
        el('pnlEARSavedLocations').style.display = S.locations.length ? 'block' : 'none';
        setText('lblEARLocationCount', S.locations.length + (S.locations.length === 1 ? ' Location' : ' Locations'));
        setText('earLocationNavCount', S.locations.length + ' of ' + MAX_LOCATIONS);

        setText('lblEARTotalSumInsured', money(sum('totalSI'))); setText('lblEARTotalBasicPremium', money(sum('basicPremium')));
        setText('lblEARTotalSTFIPremium', money(sum('stfiAmt'))); setText('lblEARTotalEQPremium', money(sum('eqAmt')));
        setText('lblEARTotalNatcatPremium', money(sum('natcatTotal'))); setText('lblEARTotalTerrorismPremium', money(sum('terrorismAmt')));
        setText('lblEARTotalPremiumBeforeGST', money(sum('totalPremium'))); setText('lblEARTotalGST', money(sum('gstAmt')));
        setText('lblEARGrandTotalFinalPremium', money(sum('finalPremium')));
        setText('LblTotalCost', money(sum('totalSI')));
        renderMainPremium();
    }

    function renderMainPremium() {
        function r3(k) { var v = common(k); return v === null ? (S.locations.length ? '—' : '0.000') : v.toFixed(3); }
        function c0(k) { var v = common(k); return v === null ? (S.locations.length ? '—' : '0') : String(v); }
        function a2(k) { return sum(k).toFixed(2); }
        var p = period(), n = installCount(), fin = sum('finalPremium');
        setText('mpRateFMonth', r3('rateFMonth')); setText('mpFMonthTotal', r3('rateFMonth'));
        setText('mp10Months', c0('pc10Months')); setText('mpRateTenMonth', r3('rateTenMonth'));
        setText('mpTenMonthTotal', S.locations.length ? (S.locations.every(function (l) { return Math.abs(num(l.tenMonthTotal) - num(S.locations[0].tenMonthTotal)) < 1e-9; }) ? num(S.locations[0].tenMonthTotal).toFixed(3) : '—') : '0.000');
        setText('mp24Months', c0('pc24Months')); setText('mpRate24Month', r3('rate24Month'));
        setText('mp24MonthTotal', S.locations.length ? (S.locations.every(function (l) { return Math.abs(num(l.t24MonthTotal) - num(S.locations[0].t24MonthTotal)) < 1e-9; }) ? num(S.locations[0].t24MonthTotal).toFixed(3) : '—') : '0.000');
        setText('mpBasicRate', r3('basicRate')); setText('mpDiscount', c0('discount')); setText('mpDiscountAmt', r3('discountAmt')); setText('mpRateAfterDiscount', r3('rateAfterDiscount'));
        setText('mpSumInsured', a2('totalSI')); setText('mpRate', r3('rateAfterDiscount')); setText('mpBasicPremium', a2('basicPremium')); setText('mpTotalEARPremium', a2('totalEARPremium'));
        setText('mpSTFIRate', r3('stfiRate')); setText('mpSTFIAmt', a2('stfiAmt')); setText('mpEQRate', r3('eqRate')); setText('mpEQAmt', a2('eqAmt'));
        setText('mpNatcatTotal', a2('natcatTotal')); setText('mpNatcatDiscount', c0('natcatDiscount')); setText('mpNatcatDiscountAmt', a2('natcatDiscountAmt')); setText('mpAfterNatcat', a2('afterNatcat'));
        setText('mpEscalation', c0('escalation')); setText('mpEscalationAmt', a2('escalationAmt')); setText('mpEscalationTotal', a2('escalationTotal'));
        setText('mpTerrorismRate', ((0.21 / 12) * p).toFixed(3)); setText('mpTerrorismAmt', a2('terrorismAmt'));
        setText('mpLongTermDiscount', c0('longTermDiscount')); setText('mpLongTermAmt', a2('longTermAmt'));
        setText('mpTotalPremium', a2('totalPremium')); setText('mpGSTAmt', a2('gstAmt')); setText('mpFinalPremium', fin.toFixed(2));
        setText('mpNoOfInstallment', S.locations.length ? n : 0);
        setText('mpFirstInstallment', (fin / n).toFixed(2)); setText('mpOtherInstallment', (n > 1 ? fin / n : 0).toFixed(2));
        syncMainInputs();
    }

    /* editable rate / discount fields of the all-locations Premium Calculation.
       Editing one applies the value to every saved location and recalculates. */
    var MAIN_EDIT = [['mpRateFMonth', 'rateFMonth', 3], ['mpRateTenMonth', 'rateTenMonth', 3], ['mpRate24Month', 'rate24Month', 3], ['mpSTFIRate', 'stfiRate', 3],
    ['mpDiscount', 'discount', 0], ['mpNatcatDiscount', 'natcatDiscount', 0], ['mpLongTermDiscount', 'longTermDiscount', 0]];
    var MAIN_TO_FORM = { rateFMonth: 'earPcRateFMonth', rateTenMonth: 'earPcRateTenMonth', rate24Month: 'earPcRate24Month', stfiRate: 'earPcSTFIRate', discount: 'earPcDiscount', natcatDiscount: 'earPcNatcatDiscount', longTermDiscount: 'earPcLongTermDiscount' };
    function syncMainInputs() {
        MAIN_EDIT.forEach(function (m) {
            var e = el(m[0]); if (!e || e.tagName !== 'INPUT') return;
            e.disabled = !S.locations.length;
            if (document.activeElement === e) return;
            var v = common(m[1]);
            e.value = v === null ? '' : (m[2] ? v.toFixed(m[2]) : String(v));
            e.placeholder = (S.locations.length && v === null) ? 'Mixed' : '';
        });
    }
    function onMainEdit(e) {
        decimalOnly(e);
        var m = MAIN_EDIT.filter(function (x) { return x[0] === e.target.id; })[0];
        if (!m || !S.locations.length) return;
        var v = num(e.target.value);
        if (m[2] === 0 && v > 100) { v = 100; e.target.value = '100'; }
        S.locations.forEach(function (l) { l[m[1]] = v; if (m[1] === 'stfiRate') l.stfiAnnualRate = period() > 0 ? v * 12 / period() : v; recalcSaved(l); });
        renderLocations();
        /* keep the open location-wise form in step with the value just applied */
        var fid = MAIN_TO_FORM[m[1]];
        if (S.editingNo && fid && el('earLocationCard') && el('earLocationCard').style.display !== 'none') { setVal(fid, v); calcLocationForm(); }
    }

    /* ------------------------------------------------------------------ */
    /* hypothecation                                                      */
    /* ------------------------------------------------------------------ */
    function addHypo(value) {
        var row = document.createElement('div'); row.className = 'hypo-row';
        row.innerHTML = '<input type="text" class="textboxstyle hypo-input" placeholder="Enter hypothecation"><button type="button" class="ear-icon-btn delete" title="Remove" aria-label="Remove">&minus;</button>';
        row.querySelector('input').value = value || '';
        el('grdHypotication').appendChild(row);
    }

    /* ------------------------------------------------------------------ */
    /* accordions + master driven sections                                */
    /* ------------------------------------------------------------------ */
    function toggleSection(id) {
        var body = el(id); if (!body) return;
        var open = !body.classList.contains('open');
        body.classList.toggle('open', open);
        var head = document.querySelector('[data-acc="' + id + '"] .accordion-toggle-icon');
        if (head) head.classList.toggle('open', open);
    }
    function gridHtml(headers, rowsHtml) {
        return '<table class="ear-grid"><thead><tr><th></th>' + headers.map(function (h) { return '<th>' + h + '</th>'; }).join('') + '</tr></thead><tbody>' + rowsHtml + '</tbody></table>';
    }
    function renderAddons(preChecked) {
        var host = el('earAddonBody');
        if (!S.masters.addons.length) { host.innerHTML = '<div class="ear-empty">No add-on covers available.</div>'; return; }
        host.innerHTML = gridHtml(['Add-On Covers', ''], S.masters.addons.map(function (a) {
            var id = pick(a, 'addonId', 'AddonId'), nm = pick(a, 'addonName', 'AddonName') || '';
            var ck = (preChecked && preChecked[id]) || pick(a, 'checked', 'Checked');
            return '<tr><td class="chk"><input type="checkbox" class="chk-addon" data-id="' + esc(id) + '"' + (ck ? ' checked' : '') + '></td><td>' + esc(nm) + '</td><td class="val"><input type="text" class="val-addon" data-id="' + esc(id) + '" value="' + esc(pick(a, 'addonValue', 'AddonValue') || '') + '"></td></tr>';
        }).join(''));
    }
    function renderClauses() {
        var host = el('earClauseBody');
        if (!S.masters.clauses.length) { host.innerHTML = '<div class="ear-empty">No clauses available.</div>'; return; }
        host.innerHTML = gridHtml(['Clauses', ''], S.masters.clauses.map(function (c) {
            var id = pick(c, 'clauseId', 'ClauseId'), nm = pick(c, 'clauseName', 'ClauseName') || '';
            return '<tr><td class="chk"><input type="checkbox" class="chk-clause" data-id="' + esc(id) + '"' + (asBool(pick(c, 'checked', 'Checked', 'isChecked', 'IsChecked', 'selected', 'Selected')) ? ' checked' : '') + '></td><td>' + esc(nm) + '</td><td class="val"><input type="text" class="val-clause" data-id="' + esc(id) + '" value="' + esc(pick(c, 'clauseValue', 'ClauseValue') || '') + '"></td></tr>';
        }).join(''));
    }
    function renderDeductibles() {
        var host = el('earDeductBody');
        if (!S.masters.deductibles.length) { host.innerHTML = '<div class="ear-empty">No deductibles available.</div>'; return; }
        host.innerHTML = gridHtml(['Deductibles', ''], S.masters.deductibles.map(function (d, i) {
            var nm = typeof d === 'string' ? d : (pick(d, 'deductibles', 'Deductibles', 'name', 'text') || '');
            return '<tr><td class="chk"><input type="checkbox" class="chk-ded" data-name="' + esc(nm) + '" checked></td><td>' + esc(nm) + '</td><td class="val"><input type="text" class="val-ded" value="As per Tariff "></td></tr>';
        }).join(''));
    }
    function noteRow(text) {
        var d = document.createElement('div'); d.className = 'ear-note-row';
        d.innerHTML = '<textarea rows="3" placeholder="Enter"></textarea><button type="button" class="ear-icon-btn" title="Remove" aria-label="Remove">&minus;</button>';
        d.querySelector('textarea').value = text || '';
        return d;
    }
    function renderNotes(hostId, list, ph) {
        var host = el(hostId); host.innerHTML = '';
        (list.length ? list : ['']).forEach(function (t) { var r = noteRow(t); r.querySelector('textarea').placeholder = ph; host.appendChild(r); });
    }
    function collectNotes(hostId) {
        return Array.prototype.map.call(el(hostId).querySelectorAll('textarea'), function (t) { return t.value.trim(); }).filter(Boolean);
    }

    /* ------------------------------------------------------------------ */
    /* entity / company code / client info                                */
    /* ------------------------------------------------------------------ */
    function initSelect2() {
        $('#ddlListedEntityMaster').select2({ width: '100%', placeholder: 'Select Entity', allowClear: true, minimumResultsForSearch: 0 });
        $('#ddlListedCompanyCode').select2({
            width: '100%', placeholder: 'Search & select Company Code / Name', closeOnSelect: false, allowClear: true, tags: false,
            matcher: function (params, data) {
                var t = $.trim(params.term || '').toLowerCase();
                if (t === '') return data;
                if (typeof data.text === 'undefined') return null;
                return String(data.text).toLowerCase().indexOf(t) > -1 ? data : null;
            }
        });
        $('#ddlListedCompanyCode').on('select2:select select2:unselect change', function () { syncClientFromCompanyCodes(); });
        $('#ddlListedCompanyCode').on('select2:select', function () {
            setTimeout(function () { var s = $('.select2-container--open .select2-search__field'); if (s.length) s.val('').focus(); }, 0);
        });
        $('#ddlListedCompanyCode').on('select2:open', function () {
            setTimeout(function () { var s = $('.select2-container--open .select2-search__field'); if (s.length) { s.attr('placeholder', 'Search company name or code...'); s.focus(); } }, 0);
        });
        $('#ddlListedEntityMaster').on('change', function () {
            var opt = this.options[this.selectedIndex];
            S.selectedEntityName = opt && this.value ? opt.text : '';
            loadCompanyCodes(this.value, []);
        });
    }
    async function loadCompanyCodes(entityId, preselect) {
        var $c = $('#ddlListedCompanyCode');
        $c.empty();
        if (!entityId || entityId === '0') { $c.trigger('change'); return; }
        try {
            var rows = norm(await request(API + '/CompanyCodes?entityId=' + encodeURIComponent(entityId)));
            rows.forEach(function (r) { $c.append(new Option(r.text, r.value, false, false)); });
            if (preselect && preselect.length) $c.val(preselect.map(String));
            $c.trigger('change');
        } catch (e) { notice('Company codes could not be loaded: ' + e.message); $c.trigger('change'); }
    }

    var RE_EMAIL = /^[^@\s]+@[^@\s]+\.[^@\s]+$/, RE_MOBILE = /^[6-9]\d{9}$/;
    function validateContact(showAlert) {
        var email = getVal('TxtEmailID').trim(), mobile = getVal('TxtMobileNo').trim();
        var em = !email ? 'Email is Required...!!' : (RE_EMAIL.test(email) ? '' : 'Email is not Valid...!!');
        var mm = !mobile ? 'Mobile Number is Required...!!' : (RE_MOBILE.test(mobile) ? '' : 'Mobile Number must be a valid 10-digit number...!!');
        [['TxtEmailID', em], ['TxtMobileNo', mm]].forEach(function (x) {
            el(x[0]).classList.toggle('is-invalid', !!x[1]);
            var e = el(x[0] + 'Err'); e.textContent = x[1]; e.classList.toggle('show', !!x[1]);
        });
        if ((em || mm) && showAlert) warn(em || mm);
        return !(em || mm);
    }

    /* ------------------------------------------------------------------ */
    /* payload                                                            */
    /* ------------------------------------------------------------------ */
    function ids() { return { quoteId: num(getVal('quoteId')), quotationId: num(getVal('quotationId')), productId: num(getVal('productId')) }; }

    /* CLONE MODE (?clone=1): the existing quotation is loaded into the form but kept as a NEW record
       (quoteId / quotationId / unique number cleared, row ids removed), so "Save Quotation" inserts a new quotation. */
    function isCloneMode() { var c = String(queryValue('clone')).toLowerCase(); return c === '1' || c === 'true'; }
    function stripIds(obj) {            // drop database ids from a copied row so it is saved as a new row
        var o = {};
        Object.keys(obj || {}).forEach(function (k) { if (!/^(id|locationId|quotationId|quoteId|detailId|rowId|pk_.+|fk_.+)$/i.test(k)) o[k] = obj[k]; });
        return o;
    }
    // after a cloned quotation is saved, point the address bar to the NEW quotation (a refresh must not clone again)
    function setUrlToSavedQuotation(quoteId, quotationId) {
        var u = new URL(window.location.href);
        Array.from(u.searchParams.keys()).forEach(function (k) { if (['clone', 'quoteid', 'quotationid'].indexOf(k.toLowerCase()) >= 0) u.searchParams.delete(k); });
        if (quoteId) u.searchParams.set('quoteId', quoteId);
        if (quotationId) u.searchParams.set('quotationId', quotationId);
        window.history.replaceState(null, '', u);
        qs = new URLSearchParams(u.search);
    }

    function buildModel() {
        var i = ids(), n = installCount(), fin = sum('finalPremium');
        var codes = ($('#ddlListedCompanyCode').val() || []).filter(Boolean);
        var addons = Array.prototype.map.call(document.querySelectorAll('.chk-addon:checked'), function (c) {
            var id = c.dataset.id, a = S.masters.addons.find(function (x) { return String(pick(x, 'addonId', 'AddonId')) === id; }) || {};
            return { addonId: num(id), addonName: pick(a, 'addonName', 'AddonName') || '', checked: true, addonValue: (document.querySelector('.val-addon[data-id="' + id + '"]') || {}).value || '' };
        });
        var clauses = Array.prototype.map.call(document.querySelectorAll('.chk-clause:checked'), function (c) {
            var id = c.dataset.id, a = S.masters.clauses.find(function (x) { return String(pick(x, 'clauseId', 'ClauseId')) === id; }) || {};
            return { clauseId: num(id), clauseName: pick(a, 'clauseName', 'ClauseName') || '', checked: true, clauseValue: (document.querySelector('.val-clause[data-id="' + id + '"]') || {}).value || '' };
        });
        var deductibles = Array.prototype.map.call(document.querySelectorAll('.chk-ded:checked'), function (c) { return c.dataset.name; });
        return {
            quoteId: i.quoteId, quotationId: i.quotationId, productId: i.productId, uniqueNumber: S.uniqueNumber || '',
            productName: 'Engineering Risk Calculation Master',
            clientType: 'Individual',
            entityId: parseInt(getVal('ddlListedEntityMaster'), 10) || 0, entityName: S.selectedEntityName,
            selectedCompanyCodes: codes,
            insuredName: getVal('TxtNameofInsured').trim(), address: getVal('TxtAddress').trim(),
            mobileNo: getVal('TxtMobileNo').trim(), emailId: getVal('TxtEmailID').trim(),
            intermediate: '', otherDetail: '',
            insuranceCompanyId: parseInt(getVal('ddlInsuranceCompany'), 10) || 0,
            policyPeriod: period(),
            policyStartDate: getVal('TxtPolicyStartDate') || null, policyEndDate: getVal('TxtPolicyEndDate') || null,
            projectStartDate: getVal('TxtStartDate') || null, projectEndDate: getVal('TxtEndDate') || null,
            projectName: getVal('TxtPrincipal').trim(), projectDescription: getVal('TxtProjectDiscription').trim(),
            hypothecation: Array.prototype.map.call(document.querySelectorAll('.hypo-input'), function (x) { return x.value.trim(); }).filter(Boolean).join('|'),
            locations: S.locations.map(function (l) { return Object.assign({}, l); }),
            zones: S.locations.map(function (l) { return { stateId: l.stateId, districtId: l.districtId, zone: l.eqZone, rate: l.locationRate }; }),
            addons: addons, clauses: clauses, deductibles: deductibles,
            specialConditions: collectNotes('rptSpecialConditions'), exclusions: collectNotes('rptExclusions'),
            coverage: getVal('txtCoverage').trim(),
            notes: getVal('txtnotes').trim(), gstRate: 18,
            installmentType: S.mainInstall, noOfInstallment: S.locations.length ? n : 0,
            firstInstallment: fin / n, otherInstallment: n > 1 ? fin / n : 0
        };
    }

    function validateHeader() {
        if (!getVal('TxtNameofInsured').trim()) return 'Please select Entity and Company Code (Insured Name is required).';
        if (!validateContact(false)) return !getVal('TxtEmailID').trim() || !RE_EMAIL.test(getVal('TxtEmailID').trim()) ? 'Please enter a valid Email Address.' : 'Please enter a valid 10-digit Mobile Number starting with 6-9.';
        if (!parseISO(getVal('TxtStartDate'))) return 'Project Start Date is required.';
        if (!(period() > 0)) return 'Please select Project Period (or the Project End Date).';
        if (!S.locations.length) return 'Please add at least one location.';
        return '';
    }
    async function persist(isUpdate) {
        notice('');
        var err = validateHeader();
        if (err) { validateContact(false); warn(err); return; }
        var btn = el(isUpdate ? 'BtnUpdate' : 'btnSave'); btn.disabled = true;
        try {
            var d = await request(API + (isUpdate ? '/Update' : '/Save'), { method: 'POST', body: JSON.stringify(buildModel()) });
            d = d || {};
            var ok = pick(d, 'success', 'Success'); var msg = pick(d, 'message', 'Message');
            var qid = pick(d, 'quoteId', 'QuoteId'), qqid = pick(d, 'quotationId', 'QuotationId');
            if (ok === false) throw new Error(msg || 'The quotation could not be saved.');
            if (qid) setVal('quoteId', qid); if (qqid) setVal('quotationId', qqid);
            if (isCloneMode()) setUrlToSavedQuotation(getVal('quoteId'), getVal('quotationId'));   // the clone is now a normal quotation
            var pid = pick(d, 'productId', 'ProductId'); if (pid) setVal('productId', pid);
            el('BtnUpdate').style.display = (num(getVal('quoteId')) && num(getVal('quotationId'))) ? 'inline-block' : 'none';
            el('btnSave').style.display = el('BtnUpdate').style.display === 'none' ? 'inline-block' : 'none';
            var un = pick(d, 'uniqueNumber', 'UniqueNumber');
            if (un) S.uniqueNumber = un;
            if (window.Swal) Swal.fire({ icon: 'success', title: isUpdate ? 'Quotation Updated' : 'Quotation Saved', text: (msg || 'Saved successfully.') + (un ? ' Quote No: ' + un : '') });
            else notice(msg || 'Saved successfully.', 'success');
        } catch (e) {
            if (window.Swal) Swal.fire({ icon: 'error', title: isUpdate ? 'Update failed' : 'Save failed', text: e.message }); else notice(e.message);
        } finally { btn.disabled = false; }
    }
    async function generateSlip() {
        var i = ids();
        if (i.quoteId <= 0 || i.quotationId <= 0) { warn('Please save the quotation first before generating the slip.'); return; }
        var go = true;
        if (window.Swal) { var a = await Swal.fire({ title: 'Are you sure?', text: 'Do you want to generate slip?', icon: 'question', showCancelButton: true, confirmButtonText: 'Yes', cancelButtonText: 'No' }); go = a.isConfirmed; }
        // if (go) location.href = API + '/GenerateSlip?' + new URLSearchParams({ quoteId: i.quoteId, quotationId: i.quotationId, productId: i.productId });
        // if (go) {
        //     const token = sessionStorage.getItem('authToken') ||
        //         localStorage.getItem('authToken');

        //     if (!token) {
        //         alert('JWT token missing. Please log in again.');
        //         location.replace('/AdminLogin.html');
        //         return;
        //     }

        //     const url = API + '/GenerateSlip?' +
        //         new URLSearchParams({
        //             quoteId: i.quoteId,
        //             quotationId: i.quotationId,
        //             productId: i.productId
        //         });

        //     try {
        //         const response = await fetch(url, {
        //             method: 'GET',
        //             headers: {
        //                 'Authorization': 'Bearer ' + token
        //             },
        //             credentials: 'same-origin'
        //         });

        //         if (response.status === 401) {
        //             sessionStorage.removeItem('authToken');
        //             localStorage.removeItem('authToken');
        //             location.replace('/AdminLogin.html');
        //             return;
        //         }

        //         if (!response.ok) {
        //             throw new Error('Generate Slip failed (' + response.status + ').');
        //         }

        //         const html = await response.text();
        //         const slipWindow = window.open('', '_blank');

        //         if (!slipWindow) {
        //             throw new Error('Please allow pop-ups for this site.');
        //         }

        //         slipWindow.document.open();
        //         slipWindow.document.write(html);
        //         slipWindow.document.close();

        //     } catch (err) {
        //         warn(err.message || 'Unable to generate slip.');
        //     }
        // }


        if (go) {
            const token = sessionStorage.getItem('authToken') ||
                localStorage.getItem('authToken');

            if (!token) {
                alert('JWT token missing. Please log in again.');
                location.replace('/AdminLogin.html');
                return;
            }

            const url = '/Engineering/generate-slip.html?' +
                new URLSearchParams({
                    quoteId: i.quoteId,
                    quotationId: i.quotationId,
                    productId: i.productId
                });

            // Same tab: load the HTML page directly.
            // generate-slip.js will send JWT with its protected API requests.
            location.href = url;
        }

    }

    // Add To Compare: opens the Insurance Company Comparison page (insurer responses side by side) for the saved quotation.
    function addToCompare() {
        var i = ids();
        if (i.quoteId <= 0 || i.quotationId <= 0) { warn('Please save the quotation first before adding it to compare.'); return; }
        var token = sessionStorage.getItem('authToken') || localStorage.getItem('authToken');
        if (!token) { alert('JWT token missing. Please log in again.'); location.replace('/AdminLogin.html'); return; }
        location.href = '/Engineering/AddToCompare.html?' + new URLSearchParams({
            Info: i.productId, quoteId: i.quoteId, quotationId: i.quotationId, productId: i.productId
        });
    }

    /* ------------------------------------------------------------------ */
    /* load masters (+ existing quotation when editing)                   */
    /* ------------------------------------------------------------------ */
    async function loadLookups() {
        var d = {};
        try { d = await request(API + '/FormLookups') || {}; } catch (e) { notice('Could not load master data: ' + e.message); }
        var entities = norm(pick(d, 'entities', 'Entities'));
        fill('ddlListedEntityMaster', entities, '', ''); $('#ddlListedEntityMaster').val(null).trigger('change.select2');
        fill('ddlInsuranceCompany', norm(pick(d, 'insuranceCompanies', 'InsuranceCompanies')), 'Select', '0');
        fill('TxtDescription', norm(pick(d, 'occupancies', 'Occupancies')), 'Select Occupancy', '');

        var states = norm(pick(d, 'states', 'States'));
        if (!states.length) { try { states = norm(await request(API + '/States')); } catch (e) { states = []; } }
        fill('ddlState', states, 'Select State', '0');
        if (!states.length) notice('States could not be loaded. Add the "States" endpoint / "states" lookup to EngineeringAboveRiskController (see Controllers/EngineeringAboveRiskController.cs).');

        S.masters.addons = pick(d, 'addons', 'Addons') || [];
        S.masters.clauses = pick(d, 'clauses', 'Clauses') || [];
        S.masters.deductibles = pick(d, 'deductibles', 'Deductibles') || [];
        S.masters.special = pick(d, 'specialConditions', 'SpecialConditions') || [];
        S.masters.exclusions = pick(d, 'exclusions', 'Exclusions') || [];
        renderAddons(); renderClauses(); renderDeductibles();
        renderNotes('rptSpecialConditions', S.masters.special.map(function (x) { return typeof x === 'string' ? x : (pick(x, 'specialConditions', 'Special_Conditions', 'text') || ''); }), 'Enter Special Condition');
        renderNotes('rptExclusions', S.masters.exclusions.map(function (x) { return typeof x === 'string' ? x : (pick(x, 'exclusions', 'Exclusions', 'text') || ''); }), 'Enter Exclusions');
    }

    async function loadQuotation() {
        var i = ids();
        var cloning = isCloneMode();
        if (!(i.quoteId > 0 && i.quotationId > 0)) return;
        try {
            var m = await request(API + '/Quotation?' + new URLSearchParams(i)); m = (m && (m.data || m)) || {};
            S.uniqueNumber = pick(m, 'uniqueNumber', 'UniqueNumber') || '';
            var eid = pick(m, 'entityId', 'EntityId');
            if (eid) { $('#ddlListedEntityMaster').val(String(eid)).trigger('change.select2'); S.selectedEntityName = pick(m, 'entityName', 'EntityName') || ''; await loadCompanyCodes(String(eid), pick(m, 'selectedCompanyCodes', 'SelectedCompanyCodes') || []); }
            setVal('TxtAddress', pick(m, 'address', 'Address')); setVal('TxtEmailID', pick(m, 'emailId', 'EmailId')); setVal('TxtMobileNo', pick(m, 'mobileNo', 'MobileNo'));
            var ins = pick(m, 'insuredName', 'InsuredName'); if (ins && !getVal('TxtNameofInsured')) setVal('TxtNameofInsured', ins);
            setVal('ddlInsuranceCompany', pick(m, 'insuranceCompanyId', 'InsuranceCompanyId') || '0');
            function d10(v) { return v ? String(v).slice(0, 10) : ''; }
            setVal('TxtPolicyStartDate', d10(pick(m, 'policyStartDate', 'PolicyStartDate'))); setVal('TxtPolicyEndDate', d10(pick(m, 'policyEndDate', 'PolicyEndDate')));
            setVal('TxtStartDate', d10(pick(m, 'projectStartDate', 'ProjectStartDate'))); setVal('TxtEndDate', d10(pick(m, 'projectEndDate', 'ProjectEndDate')));
            setVal('DDLPolicyPeriod', String(pick(m, 'policyPeriod', 'PolicyPeriod') || ''));
            setVal('TxtProjectDiscription', pick(m, 'projectDescription', 'ProjectDescription')); setVal('TxtPrincipal', pick(m, 'projectName', 'ProjectName') || '');
            var locs = pick(m, 'locations', 'Locations') || [], p = period();
            // Project Name fallback: saved on the location rows
            if (!getVal('TxtPrincipal') && locs.length) setVal('TxtPrincipal', pick(locs[0], 'projectName', 'ProjectName') || '');
            // Hypothecation: restore every saved entry
            var hypo = String(pick(m, 'hypothecation', 'Hypothecation') || '').split('|').map(function (x) { return x.trim(); }).filter(Boolean);
            el('grdHypotication').innerHTML = '';
            (hypo.length ? hypo : ['']).forEach(function (h) { addHypo(h); });
            S.locations = locs.map(function (l) {
                var o = {}; Object.keys(l).forEach(function (k) { o[k.charAt(0).toLowerCase() + k.slice(1)] = l[k]; });
                if (o.eQZone !== undefined && o.eqZone === undefined) o.eqZone = o.eQZone;
                o.eqZone = o.eqZone || o.eQZone || '';
                o.locationRate = p > 0 && num(o.eqRate) > 0 ? num(o.eqRate) * 12 / p : num(o.eqRate);   // stored EQ rate is the project-period rate
                o.stfiAnnualRate = p > 0 && num(o.stfiRate) > 0 ? num(o.stfiRate) * 12 / p : num(o.stfiRate);   // stored STFI rate is the project-period rate
                o.stfiChecked = !!o.stfiChecked; o.eqChecked = !!o.eqChecked; o.terrorism500 = num(o.terrorismAmt) > 0;
                o.installOption = o.installOption || 'no-installment';
                o.detailRows = o.detailRows && o.detailRows.length ? o.detailRows : [{ sr: 1, heading: '', amount: num(o.totalSI), remarks: '' }];
                if (cloning) { o = stripIds(o); o.detailRows = o.detailRows.map(stripIds); }   // CLONE: rows become new rows
                return Object.assign(o, calc(o, p));
            });
            var savedAddons = pick(m, 'addons', 'Addons') || [];
            var chosenAddons = {};
            savedAddons.forEach(function (a) {
                var aid = pick(a, 'addonId', 'AddonId');
                if (pick(a, 'checked', 'Checked')) chosenAddons[String(aid)] = true;
                var master = S.masters.addons.find(function (x) { return String(pick(x, 'addonId', 'AddonId')) === String(aid); });
                if (master) { master.checked = !!pick(a, 'checked', 'Checked'); master.addonValue = pick(a, 'addonValue', 'AddonValue') || ''; }
            });
            renderAddons(chosenAddons);
            var savedClauses = pick(m, 'clauses', 'Clauses') || [];
            savedClauses.forEach(function (c) {
                var cid = clauseIdOf(c);
                if (cid == null || cid === '') return;
                var master = S.masters.clauses.find(function (x) { return String(clauseIdOf(x)) === String(cid); });
                if (master) {
                    master.checked = asBool(pick(c, 'checked', 'Checked', 'isChecked', 'IsChecked', 'selected', 'Selected'));
                    master.clauseValue = pick(c, 'clauseValue', 'ClauseValue', 'ear_Clause_Value', 'Ear_Clause_Value', 'value', 'Value') || '';
                }
            });
            renderClauses();
            // Deductibles: on edit show only the ones that were saved with this quotation
            S.masters.deductibles = pick(m, 'deductibles', 'Deductibles') || [];
            renderDeductibles();
            renderNotes('rptSpecialConditions', (pick(m, 'specialConditions', 'SpecialConditions') || []).map(function (x) { return typeof x === 'string' ? x : (pick(x, 'specialConditions', 'Special_Conditions', 'text') || ''); }), 'Enter Special Condition');
            renderNotes('rptExclusions', (pick(m, 'exclusions', 'Exclusions') || []).map(function (x) { return typeof x === 'string' ? x : (pick(x, 'exclusions', 'Exclusions', 'text') || ''); }), 'Enter Exclusions');
            setVal('txtCoverage', pick(m, 'coverage', 'Coverage', 'ear_Coverage', 'EAR_Coverage') || '');
            setVal('txtnotes', pick(m, 'notes', 'Notes') || '');
            renderLocations();
            if (cloning) {                                   // CLONE = INSERT mode: detach from the source quotation
                setVal('quoteId', ''); setVal('quotationId', ''); S.uniqueNumber = '';
                el('BtnUpdate').style.display = 'none'; el('btnSave').style.display = 'inline-block';
                notice('Clone mode: values are copied from the existing quotation. Click Save Quotation to create a NEW quotation; the original will not be changed.', 'success');
            } else {
                el('BtnUpdate').style.display = 'inline-block'; el('btnSave').style.display = 'none';
            }
        } catch (e) { notice('Quotation could not be loaded: ' + e.message); }
    }

    /* ------------------------------------------------------------------ */
    /* wiring                                                             */
    /* ------------------------------------------------------------------ */
    function wire() {
        // period dropdown: "Select Month", 1..200  (FillPolicyPeriod)
        var dp = el('DDLPolicyPeriod'); dp.innerHTML = '<option value="">Select Month</option>';
        for (var m = 1; m <= 200; m++) { var o = document.createElement('option'); o.value = String(m); o.textContent = String(m); dp.appendChild(o); }
        dp.addEventListener('change', onPeriodDropdownChanged);
        ['change', 'blur'].forEach(function (ev) {
            el('TxtStartDate').addEventListener(ev, onProjectStartChanged);
            el('TxtEndDate').addEventListener(ev, onProjectEndChanged);
        });
        el('TxtPrincipal').addEventListener('input', function () { setText('earProjectNameEcho', this.value); if (!getVal('earProjectName')) setVal('earProjectName', this.value); });
        el('earProjectName').addEventListener('input', function () { setText('earProjectNameEcho', this.value); });

        // client info validation
        el('TxtMobileNo').addEventListener('input', function () { this.value = this.value.replace(/\D/g, '').slice(0, 10); validateContact(false); });
        el('TxtMobileNo').addEventListener('blur', function () { validateContact(false); });
        el('TxtEmailID').addEventListener('input', function () { if (this.classList.contains('is-invalid')) validateContact(false); });
        el('TxtEmailID').addEventListener('blur', function () { validateContact(false); });

        // location
        el('btnAddLocation').addEventListener('click', openLocation);
        LOCATION_REQUIRED.forEach(function (f) {
            var c = el(f[0]); if (!c) return;
            c.addEventListener('input', clearRequiredHighlight); c.addEventListener('change', clearRequiredHighlight);
        });
        el('btnCloseLocation').addEventListener('click', closeLocation);
        el('btnCancelLocation').addEventListener('click', closeLocation);
        el('btnSaveLocation').addEventListener('click', saveLocation);
        el('btnPrevLocation').addEventListener('click', function () { navLocation(-1); });
        el('btnNextLocation').addEventListener('click', function () { navLocation(1); });
        el('TxtDescription').addEventListener('change', loadLocationRates);
        el('ddlState').addEventListener('change', async function () {
            setText('lblZone', ''); setText('LblRate', ''); setVal('earLocRate', '0'); setEqRate(0);
            await loadDistricts(parseInt(this.value, 10) || 0); calcLocationForm(); loadLocationRates();
        });
        el('ddlDistricts').addEventListener('change', function () {
            if (!(parseInt(this.value, 10) > 0)) { setText('lblZone', ''); setText('LblRate', ''); setVal('earLocRate', '0'); setEqRate(0); calcLocationForm(); return; }
            loadLocationRates();
        });
        el('btnAddRow').addEventListener('click', function () { S.detailRows.push({ heading: '', amount: '0', remarks: '' }); renderDetailRows(); });
        el('earRowsBody').addEventListener('input', function (e) {
            var t = e.target, k = t.dataset.k; if (!k) return;
            if (k === 'amount') decimalOnly(e);
            S.detailRows[+t.dataset.i][k] = t.value;
            if (k === 'amount') calcTotalSI();
        });
        el('earRowsBody').addEventListener('click', function (e) {
            var b = e.target.closest('[data-rm]'); if (!b) return;
            if (S.detailRows.length === 1) S.detailRows[0] = { heading: '', amount: '0', remarks: '' }; else S.detailRows.splice(+b.dataset.rm, 1);
            renderDetailRows();
        });
        // premium inputs recalc live
        var pcIds = ['earPcRateFMonth', 'earPc10Months', 'earPcRateTenMonth', 'earPc24Months', 'earPcRate24Month', 'earPcDiscount', 'earPcSTFIRate', 'earPcNatcatDiscount', 'earPcEscalation', 'earPcLongTermDiscount'];
        pcIds.forEach(function (id) { el(id).addEventListener('input', function (e) { decimalOnly(e); if (id === 'earPcSTFIRate') setStfiFromTyped(); calcLocationForm(); }); });
        ['earPcSTFI', 'earPcEQ', 'earPcTerrorism500'].forEach(function (id) { el(id).addEventListener('change', calcLocationForm); });
        document.querySelectorAll('input[name="earPcInstallOption"]').forEach(function (r) { r.addEventListener('change', calcLocationForm); });
        document.querySelectorAll('input[name="mainInstallOption"]').forEach(function (r) { r.addEventListener('change', function () { S.mainInstall = this.value; renderMainPremium(); }); });

        // main Premium Calculation: editable rates / discounts
        MAIN_EDIT.forEach(function (m) {
            var e = el(m[0]); if (!e) return;
            e.addEventListener('input', onMainEdit);
            e.addEventListener('blur', syncMainInputs);
        });

        // saved location grid actions
        el('gvEARLocations').addEventListener('click', function (e) {
            var ed = e.target.closest('[data-edit]'), dl = e.target.closest('[data-del]');
            if (ed) editLocation(+ed.dataset.edit); else if (dl) deleteLocation(+dl.dataset.del);
        });

        // hypothecation
        el('btnAddmore').addEventListener('click', function () { addHypo(''); });
        el('grdHypotication').addEventListener('click', function (e) {
            var b = e.target.closest('.ear-icon-btn'); if (!b) return;
            var rows = el('grdHypotication').querySelectorAll('.hypo-row');
            if (rows.length > 1) b.closest('.hypo-row').remove(); else b.closest('.hypo-row').querySelector('input').value = '';
        });

        // accordions
        document.querySelectorAll('.accordion-head').forEach(function (h) { h.addEventListener('click', function () { toggleSection(h.dataset.acc); }); });
        el('btnAddSpecial').addEventListener('click', function () { var r = noteRow(''); r.querySelector('textarea').placeholder = 'Enter Special Condition'; el('rptSpecialConditions').appendChild(r); });
        el('btnAddExclusion').addEventListener('click', function () { var r = noteRow(''); r.querySelector('textarea').placeholder = 'Enter Exclusions'; el('rptExclusions').appendChild(r); });
        ['rptSpecialConditions', 'rptExclusions'].forEach(function (id) {
            el(id).addEventListener('click', function (e) {
                var b = e.target.closest('.ear-icon-btn'); if (!b) return;
                var host = el(id), rows = host.querySelectorAll('.ear-note-row');
                if (rows.length > 1) b.closest('.ear-note-row').remove(); else b.closest('.ear-note-row').querySelector('textarea').value = '';
            });
        });

        // actions
        el('btnSave').addEventListener('click', function () { persist(false); });
        el('BtnUpdate').addEventListener('click', function () { persist(true); });
        el('btnSlip').addEventListener('click', generateSlip);
        el('btnAddToCompare').addEventListener('click', addToCompare);
        el('earForm').addEventListener('submit', function (e) { e.preventDefault(); });

        setText('year', new Date().getFullYear());
    }

    /* ------------------------------------------------------------------ */
    /* boot                                                               */
    /* ------------------------------------------------------------------ */
    async function boot() {
        if (!$ || !$.fn || !$.fn.select2) { notice('jQuery / select2 could not be loaded. Check your internet connection and reload.'); }
        setVal('quoteId', queryValue('quoteId', 'QuoteID', 'QuoteId'));
        setVal('quotationId', queryValue('quotationId', 'QuotationID', 'QuotationId'));
        setVal('productId', queryValue('productId', 'ProductID', 'Info'));
        wire();
        if ($ && $.fn && $.fn.select2) initSelect2();
        addHypo('');
        renderLocations();
        await loadLookups();
        await loadQuotation();
    }
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', boot); else boot();
})();