/* =========================================================================
   CAR (Contractors All Risk) – car-calc.js
   Behaviour ported 1:1 from EAR premium-calc.js with CAR-specific changes:
     • Two-level risk description picker  (DDLHeader → DDLDescription)
     • Two-tier rate table  (first-3-month + additional months)
       instead of EAR 1+10+24 month tiers
     • Same terrorism slab formula, same NATCAT, same installment logic
     • Same Entity → Company Code multi-select (EAR-style client info)
     • Same Add-Location panel / saved-locations grid
   Requires jQuery + select2 (loaded in car-calc.html).
   ========================================================================= */
(function () {
    'use strict';

    /* ------------------------------------------------------------------ */
    /* helpers (identical to EAR)                                         */
    /* ------------------------------------------------------------------ */
    var $ = window.jQuery;
    var API = '/CARAboveRisk';
    var MAX_LOCATIONS = 25;
    var GST_RATE = 0.18;

    function el(id) { return document.getElementById(id); }
    function num(v) { var n = parseFloat(String(v == null ? '' : v).replace(/,/g, '')); return isFinite(n) ? n : 0; }
    function setText(id, v) { var e = el(id); if (e) e.textContent = v; }
    function setVal(id, v) { var e = el(id); if (e) e.value = (v == null ? '' : v); }
    function getVal(id) { var e = el(id); return e ? e.value : ''; }
    function esc(v) { return String(v == null ? '' : v).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;'); }
    function money(v) { return new Intl.NumberFormat('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 }).format(num(v)); }
    function pick(o) { for (var i = 1; i < arguments.length; i++) { var k = arguments[i]; if (o && o[k] !== undefined && o[k] !== null) return o[k]; } return undefined; }
    function asBool(v) { return v === true || v === 1 || v === '1' || String(v == null ? '' : v).toLowerCase() === 'true' || String(v == null ? '' : v).toLowerCase() === 'yes'; }

    function authHeaders(extra) {
        var h = Object.assign({ 'Accept': 'application/json' }, extra || {});
        var t = sessionStorage.getItem('authToken') || localStorage.getItem('authToken') || '';
        if (!t) { throw new Error('JWT token missing. Please log in again.'); }
        h['Authorization'] = 'Bearer ' + t;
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
        if (!r.ok) {
            if (r.status === 401) { sessionStorage.removeItem('authToken'); localStorage.removeItem('authToken'); window.location.replace('/AdminLogin.html'); throw new Error('Session expired.'); }
            var msg = typeof data === 'string' ? data : (data && (data.message || data.Message || data.title)) || ('Request failed (' + r.status + ')');
            var err = new Error(msg); err.status = r.status; throw err;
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
        if (typeof sel === 'string') sel = el(sel); if (!sel) return;
        var old = sel.value; sel.innerHTML = '';
        if (placeholder != null) { var o = document.createElement('option'); o.value = placeholderValue == null ? '' : placeholderValue; o.textContent = placeholder; sel.appendChild(o); }
        rows.forEach(function (r) { var o = document.createElement('option'); o.value = r.value; o.textContent = r.text; sel.appendChild(o); });
        if (keep && Array.prototype.some.call(sel.options, function (o) { return o.value === old; })) sel.value = old;
    }
    function decimalOnly(e) {
        var t = e.target, v = t.value, clean = v.replace(/[^0-9.]/g, ''), p = clean.indexOf('.');
        if (p >= 0) clean = clean.slice(0, p + 1) + clean.slice(p + 1).replace(/\./g, '');
        if (clean !== v) t.value = clean;
    }

    /* ------------------------------------------------------------------ */
    /* state                                                              */
    /* ------------------------------------------------------------------ */
    var S = {
        uniqueNumber: '',
        locations: [],
        detailRows: [],
        editingNo: 0,
        action: 'add',
        masters: { addons: [], clauses: [], deductibles: [], special: [], exclusions: [] },
        selectedEntityName: '',
        companies: [],
        selectedCompanyCodes: [],
        companiesLoading: false,
        companyRequestId: 0,
        mainInstall: 'no-installment',
        stfiAnnual: 0,
        stfiFor: '',
        loaded: false
    };
    var qs = new URLSearchParams(location.search);
    function queryValue() { for (var i = 0; i < arguments.length; i++) { var w = String(arguments[i]).toLowerCase(); var e = Array.from(qs.entries()).find(function (x) { return x[0].toLowerCase() === w; }); if (e && e[1] !== '') return e[1]; } return ''; }

    /* ------------------------------------------------------------------ */
    /* date + project period  (identical to EAR)                          */
    /* ------------------------------------------------------------------ */
    function parseISO(v) {
        var m = /^(\d{4})-(\d{2})-(\d{2})/.exec(String(v || '')); if (!m) return null;
        var y = +m[1], mo = +m[2] - 1, d = +m[3], dt = new Date(y, mo, d);
        return (dt.getFullYear() === y && dt.getMonth() === mo && dt.getDate() === d) ? dt : null;
    }
    function toISO(d) { if (!d) return ''; return d.getFullYear() + '-' + String(d.getMonth() + 1).padStart(2, '0') + '-' + String(d.getDate()).padStart(2, '0'); }
    function addMonths(d, n) { var y = d.getFullYear(), m = d.getMonth() + n, day = d.getDate(), last = new Date(y, m + 1, 0).getDate(); return new Date(y, m, Math.min(day, last)); }
    function projectMonths(start, end) { if (!start || !end || end < start) return 0; var months = (end.getFullYear() - start.getFullYear()) * 12 + (end.getMonth() - start.getMonth()); if (end.getDate() < start.getDate() - 1) months--; return Math.max(1, Math.min(200, months)); }
    function period() { return parseInt(getVal('DDLPolicyPeriod'), 10) || 0; }

    function syncPeriodFromDates() {
        var s = parseISO(getVal('TxtStartDate')), e = parseISO(getVal('TxtEndDate'));
        if (!s || !e) return;
        if (e < s) { setVal('DDLPolicyPeriod', ''); warn('Project End Date cannot be earlier than Project Start Date.'); onPeriodChanged(); return; }
        setVal('DDLPolicyPeriod', String(projectMonths(s, e))); onPeriodChanged();
    }
    function onProjectStartChanged() {
        var s = parseISO(getVal('TxtStartDate')); if (!s) return;
        if (getVal('TxtEndDate')) syncPeriodFromDates();
        else if (period() > 0) { var end = addMonths(s, period()); end.setDate(end.getDate() - 1); setVal('TxtEndDate', toISO(end)); onPeriodChanged(); }
    }
    function onProjectEndChanged() { if (parseISO(getVal('TxtStartDate')) && parseISO(getVal('TxtEndDate'))) syncPeriodFromDates(); }
    function onPeriodDropdownChanged() {
        var s = parseISO(getVal('TxtStartDate')), p = period();
        if (!s) { setVal('DDLPolicyPeriod', ''); if (p > 0) warn('Please select Project Start Date first.'); onPeriodChanged(); return; }
        if (p > 0) { var end = addMonths(s, p); end.setDate(end.getDate() - 1); setVal('TxtEndDate', toISO(end)); }
        onPeriodChanged();
    }
    function onPeriodChanged() {
        var p = period();
        if (p > 0 && el('earLocationCard').classList.contains('open')) {
            // CAR: addMonths count = max(0, p-3)
            setVal('carPcAddMonths', p > 3 ? p - 3 : 0);
            syncEqRateFromAnnual();
            if (S.stfiFor === startInception() && S.stfiAnnual > 0) setStfiRate(S.stfiAnnual); else loadStfiRate();
            calcLocationForm();
        }
        S.locations = S.locations.map(function (l) { return recalcSaved(l); });
        renderLocations();
    }

    /* ------------------------------------------------------------------ */
    /* CAR PREMIUM MATHS  (CommonFunction port)                           */
    /* ------------------------------------------------------------------ */
    function terrorismSlabs(escalationTotal, p) {
        var slabs = [[0, 500, 0.21], [500, 1000, 0.18], [1000, 1500, 0.18], [1500, 2500, 0.13], [2500, 5000, 0.09], [5000, 10000, 0.07], [10000, Infinity, 0.05]];
        var cr = escalationTotal / 10000000, total = 0;
        slabs.forEach(function (s) {
            if (cr > s[0]) { var rupees = (Math.min(cr, s[1]) - s[0]) * 10000000; var rate = (s[2] / 12) * p; total += Math.round(rupees * rate / 1000); }
        });
        return total;
    }

    /*
     * calc(i, p)
     *   i = location input object
     *   p = policyPeriod (months)
     *
     * CAR rate formula (CommonFunction in legacy ASPX):
     *   firstTotal   = rateFMonth × 1            (first-3-month unit)
     *   addTotal     = rateTenMonth × addMonths   (addMonths = p-3 when p>3)
     *   periodRate   = firstTotal + addTotal
     *   discountAmt  = periodRate × discount/100
     *   rateAD       = periodRate - discountAmt
     *   basicPremium = SI × rateAD / 1000
     */
    function calc(i, p) {
        var si = num(i.totalSI);
        var fMonthTotal = num(i.rateFMonth);                        // first-3-month total
        var addMonths = p > 3 ? p - 3 : 0;
        var tenMonthTotal = addMonths * num(i.rateTenMonth);        // additional-month total
        var basicRate = fMonthTotal + tenMonthTotal;
        var discountAmt = basicRate * (num(i.discount) / 100);
        var rateAD = basicRate - discountAmt;
        var basicPremium = si * (rateAD / 1000);                 // ÷1000 (per mille)
        var totalEARPremium = basicPremium;
        var stfiAmt = si * ((i.stfiChecked ? num(i.stfiRate) : 0) / 1000);
        var eqAmt = si * ((i.eqChecked ? num(i.eqRate) : 0) / 1000);
        var natcatTotal = totalEARPremium + stfiAmt + eqAmt;
        var natcatDiscountAmt = natcatTotal * (num(i.natcatDiscount) / 100);
        var afterNatcat = natcatTotal - natcatDiscountAmt;
        var escalationAmt = si * (num(i.escalation) / 100);
        var escalationTotal = si + escalationAmt;
        var terrorismAmt = i.terrorism500 ? terrorismSlabs(escalationTotal, p) : 0;
        var longTermAmt = terrorismAmt * (num(i.longTermDiscount) / 100);
        var totalPremium = afterNatcat + terrorismAmt - longTermAmt;
        var gstAmt = totalPremium * GST_RATE;
        var finalPremium = totalPremium + gstAmt;
        var opt = i.installOption || 'no-installment';
        var n = opt === 'quarterly' ? 4 : opt === 'half-yearly' ? 2 : 1;
        var first = finalPremium / n;
        return {
            fMonthTotal: fMonthTotal, tenMonthTotal: tenMonthTotal, basicRate: basicRate,
            discountAmt: discountAmt, rateAfterDiscount: rateAD,
            basicPremium: basicPremium, totalEARPremium: totalEARPremium,
            stfiAmt: stfiAmt, eqAmt: eqAmt,
            natcatTotal: natcatTotal, natcatDiscountAmt: natcatDiscountAmt, afterNatcat: afterNatcat,
            escalationAmt: escalationAmt, escalationTotal: escalationTotal,
            terrorismAmt: terrorismAmt, longTermAmt: longTermAmt,
            totalPremium: totalPremium, gstAmt: gstAmt, finalPremium: finalPremium,
            noOfInstallment: n, firstInstallment: first, otherInstallment: n > 1 ? first : 0,
            // keep EAR-compatible fields for renderLocations totals
            pc10Months: addMonths, pc24Months: 0, rate24Month: 0
        };
    }

    function recalcSaved(l) {
        var p = period();
        if (p > 0) {
            l.pc10Months = p > 3 ? p - 3 : 0;
            l.pc24Months = 0;
            l.eqRate = eqPeriodRate(num(l.locationRate));
            if (num(l.stfiAnnualRate) > 0) l.stfiRate = stfiPeriodRate(l.stfiAnnualRate);
        }
        return Object.assign(l, calc(l, p));
    }

    /* ------------------------------------------------------------------ */
    /* location form                                                      */
    /* ------------------------------------------------------------------ */
    function eqRaw() { var e = el('carPcEQRate'); var r = e && e.getAttribute('data-raw-value'); return (r !== null && r !== '' && !isNaN(parseFloat(r))) ? parseFloat(r) : num(e && e.value); }
    function setEqRate(v) { var e = el('carPcEQRate'); var x = parseFloat(v); if (isNaN(x)) x = 0; e.value = x.toFixed(3); e.setAttribute('data-raw-value', String(x)); }
    function eqPeriodRate(annual) { var a = num(annual), p = period(); return (a > 0 && p > 0) ? (a / 12) * p : a; }
    function syncEqRateFromAnnual() { setEqRate(eqPeriodRate(num(getVal('earLocRate')))); }

    function stfiPeriodRate(annual) { var a = num(annual), p = period(); return (a > 0 && p > 0) ? Math.round((a / 12) * p * 1000) / 1000 : a; }
    function stfiAnnual() { var e = el('carPcSTFIRate'), r = e && e.getAttribute('data-annual'); return (r !== null && r !== '' && !isNaN(parseFloat(r))) ? parseFloat(r) : 0; }
    function setStfiRate(annual) { var a = parseFloat(annual); if (isNaN(a)) a = 0; var e = el('carPcSTFIRate'); e.setAttribute('data-annual', String(a)); e.value = a > 0 ? stfiPeriodRate(a).toFixed(3) : '0'; }
    function setStfiFromTyped() { var p = period(), v = num(getVal('carPcSTFIRate')); el('carPcSTFIRate').setAttribute('data-annual', String(p > 0 ? v * 12 / p : v)); }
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
    function stfiAnnualFrom(d, months) {
        var a = num(pick(d, 'stfiAnnualRate', 'StfiAnnualRate'));
        if (a > 0) return a;
        var r = num(pick(d, 'stfiRate', 'StfiRate', 'STFIRate'));
        return r > 0 ? (months > 0 ? r * 12 / months : r) : 0;
    }

    function formInput() {
        var opt = document.querySelector('input[name="carPcInstallOption"]:checked');
        return {
            totalSI: num(getVal('earTotalSI')),
            rateFMonth: num(getVal('carPcRateFMonth')),
            rateTenMonth: num(getVal('carPcRateTenMonth')),
            discount: num(getVal('carPcDiscount')),
            stfiChecked: el('carPcSTFI').checked,
            stfiRate: num(getVal('carPcSTFIRate')),
            eqChecked: el('carPcEQ').checked,
            eqRate: eqRaw(),
            natcatDiscount: num(getVal('carPcNatcatDiscount')),
            escalation: num(getVal('carPcEscalation')),
            terrorism500: el('carPcTerrorism500').checked,
            longTermDiscount: num(getVal('carPcLongTermDiscount')),
            installOption: opt ? opt.value : 'no-installment'
        };
    }

    function calcLocationForm() {
        var i = formInput(), r = calc(i, period());
        setText('carPcFMonthTotal', r.fMonthTotal.toFixed(3));
        setText('carPcTenMonthTotal', r.tenMonthTotal.toFixed(3));
        setText('carPcBasicRate', r.basicRate.toFixed(3));
        setText('carPcDiscountAmt', r.discountAmt.toFixed(3));
        setText('carPcRateAfterDiscount', r.rateAfterDiscount.toFixed(3));
        setText('carPcSumInsured', i.totalSI.toFixed(2));
        setText('carPcRate', r.rateAfterDiscount.toFixed(3));
        setText('carPcBasicPremium', r.basicPremium.toFixed(2));
        setText('carPcTotalEARPremium', r.totalEARPremium.toFixed(2));
        setText('carPcSTFIAmt', r.stfiAmt.toFixed(2));
        setText('carPcEQAmt', r.eqAmt.toFixed(2));
        setText('carPcNatcatTotal', r.natcatTotal.toFixed(2));
        setText('carPcNatcatDiscountAmt', r.natcatDiscountAmt.toFixed(2));
        setText('carPcAfterNatcat', r.afterNatcat.toFixed(2));
        setText('carPcEscalationAmt', r.escalationAmt.toFixed(2));
        setText('carPcEscalationTotal', r.escalationTotal.toFixed(2));
        setText('carPcTerrorismRate', ((0.21 / 12) * period()).toFixed(3));
        setText('carPcTerrorismAmt', r.terrorismAmt.toFixed(2));
        setText('carPcLongTermAmt', r.longTermAmt.toFixed(2));
        setText('carPcTotalPremium', r.totalPremium.toFixed(2));
        setText('carPcGSTAmt', r.gstAmt.toFixed(2));
        setText('carPcFinalPremium', r.finalPremium.toFixed(2));
        setText('carPcNoOfInstallment', r.noOfInstallment);
        setText('carPcFirstInstallment', r.firstInstallment.toFixed(2));
        setText('carPcOtherInstallment', r.otherInstallment.toFixed(2));
        return { input: i, result: r };
    }

    /* ------------------------------------------------------------------ */
    /* SI detail rows (identical to EAR)                                  */
    /* ------------------------------------------------------------------ */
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
        var total = 0; S.detailRows.forEach(function (r) { total += num(r.amount); });
        setVal('earTotalSI', total.toFixed(2));
        setText('LblTotalCost', money(total + S.locations.reduce(function (s, l) { return s + (l.locationNo === (S.editingNo || -1) ? 0 : num(l.totalSI)); }, 0)));
        calcLocationForm();
    }

    /* ------------------------------------------------------------------ */
    /* location numbering + company dropdown (identical to EAR)           */
    /* ------------------------------------------------------------------ */
    function usedNos() { var u = {}; S.locations.forEach(function (l) { u[l.locationNo] = true; }); return u; }
    function populateLocNo(selected) {
        var sel = el('earLocNo'), used = usedNos(); sel.innerHTML = '';
        for (var i = 1; i <= MAX_LOCATIONS; i++) { var o = document.createElement('option'); o.value = String(i); o.textContent = 'Location ' + i + (used[i] ? ' (saved)' : ''); sel.appendChild(o); }
        if (selected) sel.value = String(selected);
    }
    function nextFreeNo() { var u = usedNos(); for (var i = 1; i <= MAX_LOCATIONS; i++) if (!u[i]) return i; return MAX_LOCATIONS; }

    function stripSuffix(t) { return String(t || '').replace(/\s*\([^)]*\)\s*$/, '').trim(); }
    function companyCode(c) { return String(c.coCode ?? c.CoCode ?? c.id ?? c.Id ?? ''); }
    function companyName(c) { return String(c.entityName ?? c.EntityName ?? c.coCode ?? c.CoCode ?? ''); }
    function findCompany(code) { return S.companies.find(function (c) { return companyCode(c) === code; }); }
    function selectedCompanyNames() {
        var names = [];
        S.selectedCompanyCodes.forEach(function (code) { var c = findCompany(code), n = c ? stripSuffix(companyName(c)) : ''; if (n && names.indexOf(n) === -1) names.push(n); });
        return names;
    }
    function syncLocationCompanyDropdown(preserve) {
        var sel = el('ddlEARLocationCompanyNameDisplay'), prev = preserve === false ? '' : (sel.value || ''), names = selectedCompanyNames();
        fill(sel, names.map(function (n) { return { value: n, text: n }; }), 'Select', '');
        if (prev && names.indexOf(prev) >= 0) sel.value = prev;
    }
    function syncClientFromCompanyCodes() {
        setVal('hfSelectedCompanyCodes', S.selectedCompanyCodes.join(', '));
        el('TxtNameofInsured').value = selectedCompanyNames().join(', ');
        syncLocationCompanyDropdown(true);
    }

    /* ------------------------------------------------------------------ */
    /* location validation + open/close                                   */
    /* ------------------------------------------------------------------ */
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
            var v = String(c.value || '').trim(), empty = !v || (c.tagName === 'SELECT' && v === '0');
            c.classList.toggle('is-invalid', empty); if (empty) missing.push(f);
        });
        if (missing.length) {
            var first = el(missing[0][0]); if (first.scrollIntoView) first.scrollIntoView({ behavior: 'smooth', block: 'center' }); first.focus();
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

    function resetLocationForm(no) {
        S.editingNo = 0; S.action = 'add';
        populateLocNo(no || nextFreeNo());
        syncLocationCompanyDropdown(false);
        setVal('DDLHeader', '0'); fill('TxtDescription', [], 'Select Description', '');
        setVal('ddlState', '0'); fill('ddlDistricts', [], 'Select District', '0');
        setText('lblZone', ''); setText('LblRate', ''); setText('LblRiskCodePopup', ''); setVal('earLocRate', '0');
        setVal('earProjectName', getVal('TxtPrincipal')); setText('earProjectNameEcho', getVal('TxtPrincipal'));
        setVal('carPcRateFMonth', 0); setVal('carPcAddMonths', period() > 3 ? period() - 3 : 0); setVal('carPcRateTenMonth', 0);
        setVal('carPcDiscount', 0); setStfiRate(0); setEqRate(0);
        setVal('carPcNatcatDiscount', 0); setVal('carPcEscalation', 0); setVal('carPcLongTermDiscount', 0);
        el('carPcSTFI').checked = true; el('carPcEQ').checked = true; el('carPcTerrorism500').checked = false;
        document.querySelector('input[name="carPcInstallOption"][value="no-installment"]').checked = true;
        S.detailRows = [{ heading: 'Contract Price', amount: '0', remarks: '' }, { heading: 'Issure Material', amount: '0', remarks: '' }];
        renderDetailRows();
    }

    /* ------------------------------------------------------------------ */
    /* CAR-specific: two-level risk description picker                    */
    /* DDLHeader items are HARDCODED (static list in legacy ASPX markup). */
    /* No API call is made for headers – only descriptions hit the DB.   */
    /* ------------------------------------------------------------------ */

    // Exact items from CAR_Above_Risk_Calc_Master.aspx DDLHeader (values 1-17)
    var CAR_HEADERS = [
        { value: '1', text: 'Residential and commercial buildings, Office buildings, Schools, Universities, Hotels, Motels, Restaurants, Hospitals, Airport buildings' },
        { value: '2', text: 'Theaters, Auditorium and Cinema Halls' },
        { value: '3', text: 'Factory sheds, Warehouses, Cold storages, Hangars' },
        { value: '4', text: 'Chimneys, Silos and Cooling Towers (other than hyperbolic or natural draught type) TV Towers' },
        { value: '5', text: 'Roads' },
        { value: '6', text: 'Interior decoration works' },
        { value: '7', text: 'Runways, Aprons and Air Taxiways at Airports' },
        { value: '8', text: 'Flyovers on Land' },
        { value: '9', text: 'Subways on Land' },
        { value: '10', text: 'Road bridges on land made of' },
        { value: '11', text: 'Bridges on rivers/creeks, dams/coffer dams, aqua ducts, via-ducts, barrages, structure works in water' },
        { value: '12', text: '(I) Reservoirs/Tanks of materials (Other than steel)' },
        { value: '13', text: '(I) Reservoirs/Tanks of steel' },
        { value: '14', text: 'Tunnels' },
        { value: '15', text: 'Laying of oil/gas pipelines' },
        { value: '16', text: 'Water supply' },
        { value: '17', text: 'Sewage disposa' }
    ];

    function loadDescriptionHeaders() {
        // No API call – populate directly from the hardcoded list above
        fill('DDLHeader', CAR_HEADERS, 'Select Category', '0');
    }

    async function onHeaderChange() {
        fill('TxtDescription', [], 'Select Description', '');
        setText('LblRiskCodePopup', '');
        setText('lblZone', ''); setText('LblRate', '');
        setVal('earLocRate', '0'); setEqRate(0);
        var hid = parseInt(getVal('DDLHeader'), 10);
        if (!(hid > 0)) return;
        try {
            // SP_Get_CAR_Risk_Desc_Master_ByHeaderID – real DB call, returns CAR_Description
            var rows = norm(await request(API + '/Descriptions?headerId=' + hid));
            fill('TxtDescription', rows, 'Select Description', '');
        } catch (e) { notice('Could not load risk descriptions: ' + e.message); }
    }

    /* ------------------------------------------------------------------ */
    /* districts + location rates                                         */
    /* ------------------------------------------------------------------ */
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
                setVal('carPcRateFMonth', num(pick(d, 'rateFMonth', 'RateFMonth')));
                setVal('carPcRateTenMonth', num(pick(d, 'rateTenMonth', 'RateTenMonth')));
                setVal('carPcAddMonths', p > 3 ? p - 3 : 0);
            }
            var stfiA = stfiAnnualFrom(d, p || 12);
            if (stfiA > 0) { S.stfiAnnual = stfiA; S.stfiFor = inception; setStfiRate(stfiA); }
            if (p > 0 || annual > 0) syncEqRateFromAnnual();
            calcLocationForm();
        } catch (e) { notice('Could not load rates: ' + e.message); }
    }

    /* ------------------------------------------------------------------ */
    /* save / edit / delete / navigate locations                          */
    /* ------------------------------------------------------------------ */
    function validateLocation() {
        var no = getVal('earLocNo');
        if (!no || no === '0') return 'Please enter a Location Number.';
        if (!getVal('TxtDescription').trim()) return 'Please select Risk Description.';
        if (!(parseInt(getVal('ddlState'), 10) > 0)) return 'Please select State.';
        if (!(parseInt(getVal('ddlDistricts'), 10) > 0)) return 'Please select District / City.';
        if (!(num(getVal('earLocRate')) > 0)) return 'EQ Zone / Rate is not available for the selected District.';
        var used = usedNos();
        if (used[+no] && +no !== S.editingNo) return 'Location ' + no + ' is already saved. Choose another Location No.';
        return '';
    }
    function saveLocation() {
        var err = validateLocation(); if (err) { warn(err); return; }
        var c = calcLocationForm(), i = c.input, r = c.result;
        var stSel = el('ddlState'), diSel = el('ddlDistricts');

        // Derive contractPrice and issueMaterial from the detail rows.
        // These are the only source of truth for the SI breakdown — the form does not
        // have dedicated inputs for them (they live in the earRowsBody table).
        // We must set them explicitly on the location object so the C# receives the
        // correct values and stores them in CAR_ContractPrice / CAR_IssueMaterial.
        var savedDetailRows = S.detailRows.map(function (x, k) { return { sr: k + 1, heading: x.heading || '', amount: num(x.amount), remarks: x.remarks || '' }; });
        var contractPrice = 0, issueMaterial = 0;
        savedDetailRows.forEach(function (row) {
            var h = (row.heading || '').trim().toLowerCase();
            if (h === 'contract price') contractPrice = row.amount;
            else if (h.indexOf('issure') === 0 || h.indexOf('issue') === 0 || h === 'free issue material') issueMaterial = row.amount;
        });

        var loc = Object.assign({
            locationNo: +getVal('earLocNo'),
            companyName: getVal('ddlEARLocationCompanyNameDisplay'),
            occupancy: getVal('TxtDescription'),
            // Store header id so the two-level picker can be fully restored in editLocation
            descriptionHeaderId: parseInt(getVal('DDLHeader'), 10) || 0,
            stateId: parseInt(stSel.value, 10) || 0,
            stateName: stSel.selectedIndex > 0 ? stSel.options[stSel.selectedIndex].text : '',
            districtId: parseInt(diSel.value, 10) || 0,
            districtName: diSel.selectedIndex > 0 ? diSel.options[diSel.selectedIndex].text : '',
            eqZone: (el('lblZone').textContent || '').trim(),
            locationRate: num(getVal('earLocRate')),
            stfiAnnualRate: stfiAnnual(),
            riskCode: (el('LblRiskCodePopup').textContent || '').trim(),
            projectName: getVal('earProjectName'),
            rateFMonth: num(getVal('carPcRateFMonth')),
            rateTenMonth: num(getVal('carPcRateTenMonth')),
            // CAR: pc10Months = addMonths, pc24Months = 0 (for JSON parity with EAR)
            pc10Months: num(getVal('carPcAddMonths')),
            pc24Months: 0,
            rate24Month: 0,
            // Explicitly carry the SI breakdown fields so the C# INSERT always gets
            // the correct individual values (not 0).
            contractPrice: contractPrice,
            issueMaterial: issueMaterial,
            detailRows: savedDetailRows
        }, i, r);
        var idx = S.locations.findIndex(function (l) { return l.locationNo === (S.editingNo || loc.locationNo); });
        if (S.editingNo && idx >= 0) S.locations[idx] = loc; else S.locations.push(loc);
        S.locations.sort(function (a, b) { return a.locationNo - b.locationNo; });
        renderLocations(); closeLocation();
        notice('Location ' + loc.locationNo + ' saved.', 'success');
    }

    function editLocation(no) {
        var l = S.locations.find(function (x) { return x.locationNo === no; }); if (!l) return;
        S.editingNo = no; S.action = 'edit';
        populateLocNo(no); syncLocationCompanyDropdown(false);
        var cs = el('ddlEARLocationCompanyNameDisplay');
        if (l.companyName) {
            if (!Array.prototype.some.call(cs.options, function (o) { return o.value === l.companyName; })) { var o = document.createElement('option'); o.value = l.companyName; o.textContent = l.companyName; cs.appendChild(o); }
            cs.value = l.companyName;
        }
        // Restore two-level description.
        // DDLHeader is always already populated (hardcoded list loaded on boot),
        // so we just set the header value, fetch descriptions from the real SP,
        // then restore the saved description text.
        var hid = l.descriptionHeaderId || 0;
        fill('TxtDescription', [], 'Select Description', '');  // clear while loading
        if (hid > 0) {
            setVal('DDLHeader', String(hid));
            request(API + '/Descriptions?headerId=' + hid).then(function (rows) {
                fill('TxtDescription', norm(rows), 'Select Description', '');
                setVal('TxtDescription', l.occupancy || '');
            }).catch(function () { setVal('TxtDescription', l.occupancy || ''); });
        } else if (l.occupancy) {
            // Header id not stored (older records) — search all headers to find
            // the one whose descriptions contain the saved occupancy text,
            // so the Category dropdown is restored correctly too.
            setVal('DDLHeader', '0');
            (function findHeader(occ) {
                var found = false;
                var headers = CAR_HEADERS.slice();
                function tryNext() {
                    if (found || !headers.length) {
                        // If we still haven't found a matching header, just show the text
                        if (!found) setVal('TxtDescription', occ);
                        return;
                    }
                    var h = headers.shift();
                    request(API + '/Descriptions?headerId=' + h.value).then(function (rows) {
                        var normed = norm(rows);
                        var match = normed.find(function (r) { return r.value === occ || r.text === occ; });
                        if (match) {
                            found = true;
                            setVal('DDLHeader', h.value);
                            fill('TxtDescription', normed, 'Select Description', '');
                            setVal('TxtDescription', occ);
                        } else {
                            tryNext();
                        }
                    }).catch(function () { tryNext(); });
                }
                tryNext();
            }(l.occupancy));
        } else {
            setVal('DDLHeader', '0');
        }
        setVal('ddlState', l.stateId || '0');
        loadDistricts(l.stateId, l.districtId).then(function () {
            if (l.districtName) { var d = el('ddlDistricts'); if (d.selectedIndex > 0 && /^District \d+$/.test(d.options[d.selectedIndex].text)) d.options[d.selectedIndex].text = l.districtName; }
        });
        setText('lblZone', l.eqZone || ''); setText('LblRate', l.locationRate ? String(l.locationRate) : ''); setText('LblRiskCodePopup', l.riskCode || '');
        setVal('earLocRate', l.locationRate || 0);
        setVal('earProjectName', l.projectName || ''); setText('earProjectNameEcho', l.projectName || '');
        setVal('carPcRateFMonth', l.rateFMonth);
        setVal('carPcAddMonths', l.pc10Months);   // addMonths stored in pc10Months
        setVal('carPcRateTenMonth', l.rateTenMonth);
        setVal('carPcDiscount', l.discount);
        if (num(l.stfiAnnualRate) > 0) setStfiRate(l.stfiAnnualRate); else { setVal('carPcSTFIRate', l.stfiRate); setStfiFromTyped(); }
        setEqRate(l.eqRate);
        setVal('carPcNatcatDiscount', l.natcatDiscount); setVal('carPcEscalation', l.escalation); setVal('carPcLongTermDiscount', l.longTermDiscount);
        el('carPcSTFI').checked = !!l.stfiChecked; el('carPcEQ').checked = !!l.eqChecked; el('carPcTerrorism500').checked = !!l.terrorism500;
        var ro = document.querySelector('input[name="carPcInstallOption"][value="' + (l.installOption || 'no-installment') + '"]') || document.querySelector('input[name="carPcInstallOption"][value="no-installment"]');
        ro.checked = true;
        // Restore detail rows (Sum Insured breakdown).
        // Use stored detailRows if present; fall back to contractPrice + issueMaterial
        // (the two default rows every location is created with).
        var rawRows = l.detailRows && l.detailRows.length ? l.detailRows : [
            { heading: 'Contract Price', amount: num(l.contractPrice) || num(l.totalSI), remarks: '' },
            { heading: 'Issure Material', amount: num(l.issueMaterial), remarks: '' }
        ];
        S.detailRows = rawRows.map(function (r) { return { heading: r.heading || (r.Heading || ''), amount: String(num(r.amount !== undefined ? r.amount : r.Amount)), remarks: r.remarks || (r.Remarks || '') }; });
        renderDetailRows(); showLocationCard(true);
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
    /* saved locations grid + main premium (identical to EAR)             */
    /* ------------------------------------------------------------------ */
    var ICON_EDIT = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M12 20h9"></path><path d="M16.5 3.5a2.121 2.121 0 0 1 3 3L7 19l-4 1 1-4Z"></path></svg>';
    var ICON_DEL = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="3 6 5 6 21 6"></polyline><path d="M19 6l-1 14a2 2 0 0 1-2 2H8a2 2 0 0 1-2-2L5 6"></path><path d="M10 11v6"></path><path d="M14 11v6"></path><path d="M9 6V4a1 1 0 0 1 1-1h4a1 1 0 0 1 1 1v2"></path></svg>';

    function sum(k) { return S.locations.reduce(function (s, l) { return s + num(l[k]); }, 0); }
    function common(k) {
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
        setText('lblEARTotalSumInsured', money(sum('totalSI')));
        setText('lblEARTotalBasicPremium', money(sum('basicPremium')));
        setText('lblEARTotalSTFIPremium', money(sum('stfiAmt')));
        setText('lblEARTotalEQPremium', money(sum('eqAmt')));
        setText('lblEARTotalNatcatPremium', money(sum('natcatTotal')));
        setText('lblEARTotalTerrorismPremium', money(sum('terrorismAmt')));
        setText('lblEARTotalPremiumBeforeGST', money(sum('totalPremium')));
        setText('lblEARTotalGST', money(sum('gstAmt')));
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
        setText('mpBasicRate', r3('basicRate')); setText('mpDiscount', c0('discount'));
        setText('mpDiscountAmt', r3('discountAmt')); setText('mpRateAfterDiscount', r3('rateAfterDiscount'));
        setText('mpSumInsured', a2('totalSI')); setText('mpRate', r3('rateAfterDiscount'));
        setText('mpBasicPremium', a2('basicPremium')); setText('mpTotalEARPremium', a2('totalEARPremium'));
        setText('mpSTFIRate', r3('stfiRate')); setText('mpSTFIAmt', a2('stfiAmt'));
        setText('mpEQRate', r3('eqRate')); setText('mpEQAmt', a2('eqAmt'));
        setText('mpNatcatTotal', a2('natcatTotal')); setText('mpNatcatDiscount', c0('natcatDiscount'));
        setText('mpNatcatDiscountAmt', a2('natcatDiscountAmt')); setText('mpAfterNatcat', a2('afterNatcat'));
        setText('mpEscalation', c0('escalation')); setText('mpEscalationAmt', a2('escalationAmt'));
        setText('mpEscalationTotal', a2('escalationTotal'));
        setText('mpTerrorismRate', ((0.21 / 12) * p).toFixed(3)); setText('mpTerrorismAmt', a2('terrorismAmt'));
        setText('mpLongTermDiscount', c0('longTermDiscount')); setText('mpLongTermAmt', a2('longTermAmt'));
        setText('mpTotalPremium', a2('totalPremium')); setText('mpGSTAmt', a2('gstAmt'));
        setText('mpFinalPremium', fin.toFixed(2));
        setText('mpNoOfInstallment', S.locations.length ? n : 0);
        setText('mpFirstInstallment', (fin / n).toFixed(2));
        setText('mpOtherInstallment', (n > 1 ? fin / n : 0).toFixed(2));
        syncMainInputs();
    }

    var MAIN_EDIT = [['mpRateFMonth', 'rateFMonth', 3], ['mpRateTenMonth', 'rateTenMonth', 3],
    ['mpSTFIRate', 'stfiRate', 3], ['mpDiscount', 'discount', 0],
    ['mpNatcatDiscount', 'natcatDiscount', 0], ['mpLongTermDiscount', 'longTermDiscount', 0]];
    var MAIN_TO_FORM = {
        rateFMonth: 'carPcRateFMonth', rateTenMonth: 'carPcRateTenMonth',
        stfiRate: 'carPcSTFIRate', discount: 'carPcDiscount',
        natcatDiscount: 'carPcNatcatDiscount', longTermDiscount: 'carPcLongTermDiscount'
    };
    function syncMainInputs() {
        MAIN_EDIT.forEach(function (m) {
            var e = el(m[0]); if (!e || e.tagName !== 'INPUT') return;
            e.disabled = !S.locations.length; if (document.activeElement === e) return;
            var v = common(m[1]); e.value = v === null ? '' : (m[2] ? v.toFixed(m[2]) : String(v));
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
        var fid = MAIN_TO_FORM[m[1]];
        if (S.editingNo && fid && el('earLocationCard') && el('earLocationCard').style.display !== 'none') { setVal(fid, v); calcLocationForm(); }
    }

    /* ------------------------------------------------------------------ */
    /* hypothecation (identical to EAR)                                   */
    /* ------------------------------------------------------------------ */
    function addHypo(value) {
        var row = document.createElement('div'); row.className = 'hypo-row';
        row.innerHTML = '<input type="text" class="textboxstyle hypo-input" placeholder="Enter hypothecation"><button type="button" class="ear-icon-btn delete" title="Remove" aria-label="Remove">&minus;</button>';
        row.querySelector('input').value = value || '';
        el('grdHypotication').appendChild(row);
    }

    /* ------------------------------------------------------------------ */
    /* accordions + add-ons / clauses / deductibles (identical to EAR)   */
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
    // Picks the addon id from every possible column name variant.
    // SSMS confirmed: master table = CAR_Risk_Desc_Above_Addon_Master,
    // id column = CAR_AboveAddonId, name column = CAR_AddonName.
    function addonId(a) {
        return pick(a, 'CAR_AboveAddonId', 'CAR_AddonId', 'addonId', 'AddonId', 'PK_AddonId', 'id', 'Id') || '';
    }
    function addonName(a) {
        return pick(a, 'CAR_AddonName', 'addonName', 'AddonName', 'name', 'Name') || '';
    }
    function renderAddons(preChecked) {
        var host = el('carAddonBody');
        if (!S.masters.addons.length) { host.innerHTML = '<div class="ear-empty">No add-on covers available.</div>'; return; }
        host.innerHTML = bulkToolbarHtml('addon') + gridHtml(['Add-On Covers', ''], S.masters.addons.map(function (a) {
            var id = addonId(a), nm = addonName(a);
            // Fresh form: select all add-ons by default. Edit mode: respect saved selections exactly.
            var ck = preChecked === undefined ? true : !!preChecked[String(id)];
            // var val = pick(a, 'addonValue', 'AddonValue', 'Car_Addon_Value') || '';
            var val = pick(a, 'addonValue', 'AddonValue', 'Car_Addon_Value');

            if (val === undefined || val === null || val === '') {
                val = pick(a, 'defaultValue', 'DefaultValue') || '';
            }
            return '<tr><td class="chk"><input type="checkbox" class="chk-addon" data-id="' + esc(id) + '"' + (ck ? ' checked' : '') + '></td>' +
                '<td>' + esc(nm) + '</td>' +
                '<td class="val"><input type="text" class="val-addon" data-id="' + esc(id) + '" value="' + esc(val) + '"></td></tr>';
        }).join(''));
        updateBulkCount(host, 'addon');
    }
    // Picks the clause id from every possible column name variant.
    // SSMS confirmed: master table = CAR_Above_Clauses_master,
    // id column = CAR_ClauseId, name column = CAR_ClauseName.
    function clauseId(c) {
        return pick(c, 'CAR_ClauseId', 'clauseId', 'ClauseId', 'Ear_ClauseId', 'PK_ClauseId', 'id', 'Id') || '';
    }
    function clauseName(c) {
        return pick(c, 'CAR_ClauseName', 'clauseName', 'ClauseName', 'Ear_ClauseName', 'name', 'Name') || '';
    }
    function renderClauses(preChecked) {
        var host = el('carClauseBody');
        if (!S.masters.clauses.length) { host.innerHTML = '<div class="ear-empty">No clauses available.</div>'; return; }
        host.innerHTML = bulkToolbarHtml('clause') + gridHtml(['Clauses', ''], S.masters.clauses.map(function (c) {
            var id = clauseId(c), nm = clauseName(c);
            // Fresh form: select all clauses by default. Edit mode: respect saved selections exactly.
            var ck = preChecked === undefined ? true : !!preChecked[String(id)];
            // var val = pick(c, 'clauseValue', 'ClauseValue', 'Car_Clause_Value') || '';
            var val = pick(c, 'clauseValue', 'ClauseValue', 'Car_Clause_Value');

            if (val === undefined || val === null || val === '') {
                val = pick(c, 'defaultValue', 'DefaultValue') || '';
            } var val = pick(c, 'clauseValue', 'ClauseValue', 'Car_Clause_Value');

            if (val === undefined || val === null || val === '') {
                val = pick(c, 'defaultValue', 'DefaultValue') || '';
            }
            return '<tr><td class="chk"><input type="checkbox" class="chk-clause" data-id="' + esc(id) + '"' + (ck ? ' checked' : '') + '></td>' +
                '<td>' + esc(nm) + '</td>' +
                '<td class="val"><input type="text" class="val-clause" data-id="' + esc(id) + '" value="' + esc(val) + '"></td></tr>';
        }).join(''));
        updateBulkCount(host, 'clause');
    }
    function bulkToolbarHtml(type) {
        var label = type === 'addon' ? 'Add-On Covers' : 'Clauses';
        return '<div class="car-bulk-toolbar" style="display:flex;align-items:center;gap:6px;margin:0 0 8px;">' +
            '<span style="font-size:12px;color:#64748b;margin-right:2px;">' + label + '</span>' +
            '<button type="button" data-bulk-select="' + type + '" style="border:1px solid #cbd5e1;background:#fff;border-radius:12px;padding:2px 9px;font-size:11px;line-height:18px;cursor:pointer;">All</button>' +
            '<button type="button" data-bulk-clear="' + type + '" style="border:1px solid #cbd5e1;background:#fff;border-radius:12px;padding:2px 9px;font-size:11px;line-height:18px;cursor:pointer;">None</button>' +
            '<span data-bulk-count="' + type + '" style="font-size:11px;color:#64748b;margin-left:3px;"></span></div>';
    }
    function updateBulkCount(host, type) {
        if (!host) return;
        var boxes = host.querySelectorAll(type === 'addon' ? '.chk-addon' : '.chk-clause');
        var selected = host.querySelectorAll((type === 'addon' ? '.chk-addon' : '.chk-clause') + ':checked').length;
        var count = host.querySelector('[data-bulk-count="' + type + '"]');
        if (count) count.textContent = selected + ' / ' + boxes.length + ' selected';
    }
    // savedDeductibles is an optional Set/array of names that were previously checked.
    // When undefined (initial load from masters), every deductible is checked by default
    // (master list items are all checked on a fresh form).
    // When an array is supplied (edit-mode restore), only the listed names are checked.
    function renderDeductibles(savedDeductibles, savedValues) {
        savedValues = savedValues || {};
        var host = el('carDeductBody');
        if (!S.masters.deductibles.length) { host.innerHTML = '<div class="ear-empty">No deductibles available.</div>'; return; }
        // Build a lookup set for O(1) membership test
        var savedSet = null;
        if (Array.isArray(savedDeductibles)) {
            savedSet = {};
            savedDeductibles.forEach(function (n) { if (n) savedSet[String(n).trim()] = true; });
        }
        host.innerHTML = gridHtml(['Deductibles', ''], S.masters.deductibles.map(function (d) {
            var nm = typeof d === 'string' ? d : (pick(d, 'deductibles', 'Deductibles', 'name', 'text') || '');
            // If no saved list supplied → fresh form → check all by default.
            // If saved list supplied → only check those that were actually saved.
            var ck = savedSet === null ? true : !!savedSet[nm.trim()];
            return '<tr><td class="chk"><input type="checkbox" class="chk-ded" data-name="' + esc(nm) + '"' + (ck ? ' checked' : '') + '></td><td>' + esc(nm) + '</td><td class="val"><input type="text" class="val-ded" maxlength="400" value="' + esc(savedValues[nm.trim()] || 'As per Tariff') + '"></td></tr>';
        }).join(''));
    }
    function noteRow(text) { var d = document.createElement('div'); d.className = 'ear-note-row'; d.innerHTML = '<textarea rows="3" placeholder="Enter"></textarea><button type="button" class="ear-icon-btn" title="Remove" aria-label="Remove">&minus;</button>'; d.querySelector('textarea').value = text || ''; return d; }
    function renderNotes(hostId, list, ph) { var host = el(hostId); host.innerHTML = ''; (list.length ? list : ['']).forEach(function (t) { var r = noteRow(t); r.querySelector('textarea').placeholder = ph; host.appendChild(r); }); }
    function collectNotes(hostId) { return Array.prototype.map.call(el(hostId).querySelectorAll('textarea'), function (t) { return t.value.trim(); }).filter(Boolean); }

    /* ------------------------------------------------------------------ */
    /* entity / company code (identical to EAR)                           */
    /* ------------------------------------------------------------------ */
    function initSelect2() {
        $('#ddlListedEntityMaster').select2({ width: '100%', placeholder: 'Select Entity', allowClear: true, minimumResultsForSearch: 0 });
        $('#ddlListedEntityMaster').on('change', function () {
            var opt = this.options[this.selectedIndex];
            S.selectedEntityName = opt && this.value ? opt.text : '';
            loadCompanyCodes(this.value, []);
        });
    }
    async function loadCompanyCodes(entityId, preselect) {
        var requestId = ++S.companyRequestId;
        S.companies = [];
        S.selectedCompanyCodes = (preselect || []).map(String).filter(function (x) { return x && x !== '0'; });
        S.companiesLoading = !!entityId && entityId !== '0';
        el('companySearch').value = '';
        refreshCompanyPicker();
        if (!S.companiesLoading) return;
        try {
            // Use the same common API endpoint as SAT / CPM: { id, coCode, entityName }
            var items = await request('/api/common/entities/' + encodeURIComponent(entityId) + '/companies');
            if (requestId !== S.companyRequestId) return;
            S.companies = Array.isArray(items) ? items : (items && items.data) || [];
        } catch (e) {
            if (requestId !== S.companyRequestId) return;
            notice('Company codes could not be loaded: ' + e.message);
        }
        S.companiesLoading = false;
        refreshCompanyPicker();
    }

    /* CPM-style company code multi-select (chips + searchable check list) */
    function refreshCompanyPicker() { renderCompanyChips(); renderCompanyOptions(); syncClientFromCompanyCodes(); }
    function toggleCompany(code) {
        var at = S.selectedCompanyCodes.indexOf(code);
        if (at >= 0) S.selectedCompanyCodes.splice(at, 1); else S.selectedCompanyCodes.push(code);
        refreshCompanyPicker();
    }
    function renderCompanyChips() {
        var chips = el('companyChips'); chips.replaceChildren();
        el('companySearch').placeholder = S.selectedCompanyCodes.length ? 'Search companies...' : 'Search Company Code / Name';
        S.selectedCompanyCodes.forEach(function (code) {
            var c = findCompany(code), name = c ? companyName(c) : code;
            var chip = document.createElement('span'); chip.className = 'cpm-ms-chip'; chip.title = name;
            var label = document.createElement('span'); label.className = 'cpm-ms-chip-label'; label.textContent = c ? name + ' (' + code + ')' : code;
            var btn = document.createElement('button'); btn.type = 'button'; btn.className = 'cpm-ms-chip-remove';
            btn.setAttribute('aria-label', 'Remove ' + name); btn.textContent = '×';
            btn.addEventListener('click', function (e) { e.stopPropagation(); toggleCompany(code); });
            chip.append(label, btn); chips.appendChild(chip);
        });
    }
    function renderCompanyOptions() {
        var box = el('companyOptions'), filter = el('companySearch').value.trim().toLowerCase();
        box.replaceChildren();
        function message(text, cls) { var d = document.createElement('div'); d.className = cls || 'cpm-ms-empty'; d.textContent = text; box.appendChild(d); }
        if (S.companiesLoading) { message('Loading companies…', 'cpm-ms-loading'); return; }
        var entity = getVal('ddlListedEntityMaster');
        if (!entity || entity === '0') { message('Select an entity first.'); return; }
        var list = S.companies.filter(function (c) { return (companyName(c) + ' ' + companyCode(c)).toLowerCase().indexOf(filter) >= 0; });
        if (!list.length) { message('No matching companies.'); return; }
        list.forEach(function (c) {
            var code = companyCode(c), selected = S.selectedCompanyCodes.indexOf(code) >= 0;
            var opt = document.createElement('div'); opt.className = 'cpm-ms-opt';
            opt.setAttribute('role', 'option'); opt.setAttribute('aria-selected', String(selected));
            opt.innerHTML = '<span class="cpm-ms-opt-check">' + (selected ? '✓' : '') + '</span><span>' + esc(companyName(c)) + ' <span style="color:#6b7280">(' + esc(code) + ')</span></span>';
            opt.addEventListener('click', function (e) { e.stopPropagation(); toggleCompany(code); });
            box.appendChild(opt);
        });
    }
    function openCompanyOptions() { renderCompanyOptions(); el('companyOptions').hidden = false; el('companyControl').setAttribute('aria-expanded', 'true'); }
    function closeCompanyOptions() { el('companyOptions').hidden = true; el('companyControl').setAttribute('aria-expanded', 'false'); }
    function initCompanyPicker() {
        el('companyControl').addEventListener('click', function () { openCompanyOptions(); el('companySearch').focus(); });
        el('companySearch').addEventListener('input', openCompanyOptions);
        el('companySearch').addEventListener('focus', openCompanyOptions);
        el('companySearch').addEventListener('keydown', function (e) { if (e.key === 'Escape') { closeCompanyOptions(); this.blur(); } });
        // capture phase: option clicks rebuild the list, which would detach e.target before bubbling
        document.addEventListener('click', function (e) { if (!e.target.closest('.cpm-ms-wrapper')) closeCompanyOptions(); }, true);
    }

    var RE_EMAIL = /^[^@\s]+@[^@\s]+\.[^@\s]+$/, RE_MOBILE = /^[6-9]\d{9}$/;
    function validateContact(showAlert) {
        var email = getVal('TxtEmailID').trim(), mobile = getVal('TxtMobileNo').trim();
        var em = !email ? 'Email is Required...!!' : (RE_EMAIL.test(email) ? '' : 'Email is not Valid...!!');
        var mm = !mobile ? 'Mobile Number is Required...!!' : (RE_MOBILE.test(mobile) ? '' : 'Mobile Number must be a valid 10-digit number...!!');
        [['TxtEmailID', em], ['TxtMobileNo', mm]].forEach(function (x) { el(x[0]).classList.toggle('is-invalid', !!x[1]); var e = el(x[0] + 'Err'); e.textContent = x[1]; e.classList.toggle('show', !!x[1]); });
        if ((em || mm) && showAlert) warn(em || mm);
        return !(em || mm);
    }

    /* ------------------------------------------------------------------ */
    /* payload builder                                                    */
    /* ------------------------------------------------------------------ */
    function ids() { return { quoteId: num(getVal('quoteId')), quotationId: num(getVal('quotationId')), productId: num(getVal('productId')) }; }
    function buildModel() {
        var i = ids(), n = installCount(), fin = sum('finalPremium');
        var codes = S.selectedCompanyCodes.slice();
        // FIX: use addonId()/clauseId() helpers — same functions used in renderAddons/renderClauses
        // to set data-id. This guarantees the id in the payload always matches what was rendered,
        // preventing FK_AddonId / FK_CAR_ClauseId from being saved as 0.
        var addons = Array.prototype.map.call(document.querySelectorAll('.chk-addon:checked'), function (c) {
            var id = c.dataset.id;
            var a = S.masters.addons.find(function (x) { return String(addonId(x)) === id; }) || {};
            return {
                addonId: num(id),
                addonName: addonName(a),
                checked: true,
                addonValue: (document.querySelector('.val-addon[data-id="' + id + '"]') || {}).value || ''
            };
        });
        var clauses = Array.prototype.map.call(document.querySelectorAll('.chk-clause:checked'), function (c) {
            var id = c.dataset.id;
            var a = S.masters.clauses.find(function (x) { return String(clauseId(x)) === id; }) || {};
            return {
                clauseId: num(id),
                clauseName: clauseName(a),
                checked: true,
                clauseValue: (document.querySelector('.val-clause[data-id="' + id + '"]') || {}).value || ''
            };
        });
        var deductibles = Array.prototype.map.call(document.querySelectorAll('.chk-ded:checked'), function (c) { return c.dataset.name; });
        var deductibleValues = {};
        document.querySelectorAll('.chk-ded:checked').forEach(function (c) { deductibleValues[c.dataset.name] = c.closest('tr').querySelector('.val-ded').value.trim(); });
        return {
            quoteId: i.quoteId, quotationId: i.quotationId, productId: i.productId, uniqueNumber: S.uniqueNumber || '',
            productName: 'CAR Risk Calculation Master',
            clientType: 'Corporate',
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
            addons: addons, clauses: clauses, deductibles: deductibles, deductibleValues: deductibleValues,
            specialConditions: collectNotes('rptSpecialConditions'), exclusions: collectNotes('rptExclusions'),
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

    /* ------------------------------------------------------------------ */
    /* persist (identical to EAR)                                         */
    /* ------------------------------------------------------------------ */
    async function persist(isUpdate) {
        notice('');
        var err = validateHeader(); if (err) { validateContact(false); warn(err); return; }
        var btn = el(isUpdate ? 'BtnUpdate' : 'btnSave'); btn.disabled = true;
        try {
            var d = await request(API + (isUpdate ? '/Update' : '/Save'), { method: 'POST', body: JSON.stringify(buildModel()) });
            d = d || {};
            var ok = pick(d, 'success', 'Success'), msg = pick(d, 'message', 'Message');
            var qid = pick(d, 'quoteId', 'QuoteId'), qqid = pick(d, 'quotationId', 'QuotationId');
            if (ok === false) throw new Error(msg || 'The quotation could not be saved.');
            if (qid) setVal('quoteId', qid); if (qqid) setVal('quotationId', qqid);
            var pid = pick(d, 'productId', 'ProductId'); if (pid) setVal('productId', pid);
            el('BtnUpdate').style.display = (num(getVal('quoteId')) && num(getVal('quotationId'))) ? 'inline-block' : 'none';
            el('btnSave').style.display = el('BtnUpdate').style.display === 'none' ? 'inline-block' : 'none';
            var un = pick(d, 'uniqueNumber', 'UniqueNumber'); if (un) S.uniqueNumber = un;
            // Every save creates a new revision; point the address bar at it so a refresh reloads these values.
            var now = ids();
            if (now.quoteId > 0 && now.quotationId > 0) {
                var url = new URL(location.href);
                Array.from(url.searchParams.keys()).forEach(function (k) { if (/^(quoteid|quotationid)$/i.test(k)) url.searchParams.delete(k); });
                url.searchParams.set('quoteId', now.quoteId); url.searchParams.set('quotationId', now.quotationId);
                history.replaceState(null, '', url);
            }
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
        if (go) {
            var token = sessionStorage.getItem('authToken') || localStorage.getItem('authToken');
            if (!token) { alert('JWT token missing. Please log in again.'); location.replace('/AdminLogin.html'); return; }
            location.href = '/CAR/car-generate-slip.html?' + new URLSearchParams({ Info: i.productId || 9, quoteId: i.quoteId, quotationId: i.quotationId });
        }
    }

    /* ------------------------------------------------------------------ */
    /* load masters + existing quotation                                  */
    /* Uses the SAME common API endpoints as SAT for entities,            */
    /* company codes, and insurance companies.                            */
    /* ------------------------------------------------------------------ */
    async function loadLookups() {

        // ── Step 1: Load all CAR masters + states from FormLookups in one call.
        //   FormLookups now also returns entities and insuranceCompanies as a
        //   fallback for environments where the common API endpoints are not reachable.
        var d = {};
        try { d = await request(API + '/FormLookups') || {}; }
        catch (e) { notice('Could not load CAR master data: ' + e.message); }

        // ── Step 2: Entities
        //   Try the shared common API first (same as SAT / EAR).
        //   If it fails (ERR_CONNECTION_REFUSED in dev), fall back to the
        //   entities array already in the FormLookups response.
        var entitiesLoaded = false;
        try {
            var entities = await request('/api/master/entity/listed-entities');
            entities = Array.isArray(entities) ? entities : (entities && entities.data) || [];
            if (entities.length) {
                fill('ddlListedEntityMaster',
                    entities.map(function (x) { return { value: String(x.id ?? x.ID ?? x.Id ?? ''), text: String(x.listedEntity ?? x.ListedEntity ?? x.name ?? x.Name ?? '') }; }),
                    '', '');
                $('#ddlListedEntityMaster').val(null).trigger('change.select2');
                entitiesLoaded = true;
            }
        } catch (e) { /* fall through to FormLookups fallback below */ }

        if (!entitiesLoaded) {
            var fbEntities = (pick(d, 'entities', 'Entities') || []);
            if (fbEntities.length) {
                fill('ddlListedEntityMaster',
                    fbEntities.map(function (x) { return { value: String(x.id ?? x.ID ?? x.Id ?? x.value ?? ''), text: String(x.name ?? x.Name ?? x.text ?? x.listedEntity ?? '') }; }),
                    '', '');
                $('#ddlListedEntityMaster').val(null).trigger('change.select2');
            }
        }

        // ── Step 3: Insurance companies
        //   Try the shared common API first; fall back to FormLookups.
        var excluded = ['life', 'adani', 'health', 'uiic', 'hdfc general', 'testing company'];
        function filterInsurers(list) {
            var seen = {};
            return list.filter(function (c) {
                var name = String(c.companyName ?? c.CompanyName ?? c.text ?? '').trim();
                if (!name) return false;
                var lower = name.toLowerCase();
                if (excluded.some(function (w) { return lower.indexOf(w) >= 0; })) return false;
                if (seen[lower]) return false;
                seen[lower] = true;
                return true;
            }).sort(function (a, b) {
                return String(a.companyName ?? a.CompanyName ?? a.text ?? '').localeCompare(String(b.companyName ?? b.CompanyName ?? b.text ?? ''));
            });
        }
        var insurersLoaded = false;
        try {
            var insurers = await request('/api/common/insurance-companies');
            insurers = Array.isArray(insurers) ? insurers : (insurers && insurers.data) || [];
            if (insurers.length) {
                var filtered = filterInsurers(insurers);
                fill('ddlInsuranceCompany',
                    filtered.map(function (c) { return { value: String(c.pkCompanyId ?? c.PkCompanyId ?? c.id ?? ''), text: String(c.companyName ?? c.CompanyName ?? '') }; }),
                    'Select', '0');
                insurersLoaded = true;
            }
        } catch (e) { /* fall through to FormLookups fallback below */ }

        if (!insurersLoaded) {
            var fbInsurers = filterInsurers(pick(d, 'insuranceCompanies', 'InsuranceCompanies') || []);
            fill('ddlInsuranceCompany',
                fbInsurers.map(function (c) { return { value: String(c.pkCompanyId ?? c.PkCompanyId ?? c.value ?? c.id ?? ''), text: String(c.companyName ?? c.CompanyName ?? c.text ?? '') }; }),
                'Select', '0');
        }

        // ── Step 4: States (already in FormLookups response; /States is the fallback)
        var states = norm(pick(d, 'states', 'States'));
        if (!states.length) {
            try { states = norm(await request(API + '/States')); } catch (e) { states = []; }
        }
        fill('ddlState', states, 'Select State', '0');

        // ── Step 5: Other CAR-specific masters
        S.masters.addons = pick(d, 'addons', 'Addons') || [];
        S.masters.clauses = pick(d, 'clauses', 'Clauses') || [];
        S.masters.deductibles = pick(d, 'deductibles', 'Deductibles') || [];
        S.masters.special = pick(d, 'specialConditions', 'SpecialConditions') || [];
        S.masters.exclusions = pick(d, 'exclusions', 'Exclusions') || [];

        renderAddons(); renderClauses(); renderDeductibles();
        renderNotes('rptSpecialConditions',
            S.masters.special.map(function (x) { return typeof x === 'string' ? x : (pick(x, 'specialConditions', 'Special_Conditions', 'text') || ''); }),
            'Enter Special Condition');
        renderNotes('rptExclusions',
            S.masters.exclusions.map(function (x) { return typeof x === 'string' ? x : (pick(x, 'exclusions', 'Exclusions', 'text') || ''); }),
            'Enter Exclusions');

        // Description headers are hardcoded – no API call needed
        loadDescriptionHeaders();
    }

    async function loadQuotation() {
        var i = ids(); if (!(i.quoteId > 0 && i.quotationId > 0)) return;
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
            var hypo = String(pick(m, 'hypothecation', 'Hypothecation') || '').split('|').map(function (x) { return x.trim(); }).filter(Boolean);
            el('grdHypotication').innerHTML = ''; (hypo.length ? hypo : ['']).forEach(function (h) { addHypo(h); });
            S.locations = locs.map(function (l) {
                var o = {}; Object.keys(l).forEach(function (k) { o[k.charAt(0).toLowerCase() + k.slice(1)] = l[k]; });
                o.eqZone = o.eqZone || o.eQZone || '';
                // Ensure descriptionHeaderId is carried through (server sends as camelCase)
                o.descriptionHeaderId = parseInt(o.descriptionHeaderId || o.descriptionheaderid || 0, 10) || 0;
                // Convert stored project-period rates back to annual for recalcSaved.
                // The saved annual rate is exact; the stored EQ period rate is rounded.
                if (num(o.locationRate) > 0) { if (p > 0) o.eqRate = num(o.locationRate) / 12 * p; }
                else o.locationRate = p > 0 && num(o.eqRate) > 0 ? num(o.eqRate) * 12 / p : num(o.eqRate);
                o.stfiAnnualRate = p > 0 && num(o.stfiRate) > 0 ? num(o.stfiRate) * 12 / p : num(o.stfiRate);
                o.stfiChecked = !!o.stfiChecked; o.eqChecked = !!o.eqChecked; o.terrorism500 = !!o.terrorism500;
                o.installOption = o.installOption || 'no-installment';
                o.detailRows = o.detailRows && o.detailRows.length ? o.detailRows : [
                    { sr: 1, heading: 'Contract Price', amount: num(o.contractPrice), remarks: '' },
                    { sr: 2, heading: 'Issure Material', amount: num(o.issueMaterial), remarks: '' }
                ];
                return Object.assign(o, calc(o, p));
            });
            var savedAddons = pick(m, 'addons', 'Addons') || [], chosenAddons = {};
            savedAddons.forEach(function (a) {
                // Widen key lookup: server may use addonId, AddonId, CAR_AboveAddonId, etc.
                var aid = pick(a, 'addonId', 'AddonId', 'CAR_AboveAddonId', 'CAR_AddonId', 'id');
                var isChecked = asBool(pick(a, 'checked', 'Checked', 'addonChecked', 'AddonChecked'));
                if (isChecked && aid != null && String(aid) !== '' && String(aid) !== '0') {
                    chosenAddons[String(aid)] = true;
                }
                // Also update the in-memory master so the value textarea is restored
                var master = S.masters.addons.find(function (x) { return String(addonId(x)) === String(aid); });
                if (master) {
                    master.checked = isChecked;
                    master.addonValue = pick(a, 'addonValue', 'AddonValue', 'Car_Addon_Value') || '';
                }
            });
            renderAddons(chosenAddons);
            var savedClauses = pick(m, 'clauses', 'Clauses') || [], chosenClauses = {};
            savedClauses.forEach(function (c) {
                // Use clauseId() helper on both sides so all column-name variants are covered
                var cid = clauseId(c) || pick(c, 'clauseId', 'ClauseId');
                var isChecked = asBool(pick(c, 'checked', 'Checked', 'clauseChecked'));
                if (isChecked && cid != null && String(cid) !== '' && String(cid) !== '0') {
                    chosenClauses[String(cid)] = true;
                }
                var master = S.masters.clauses.find(function (x) { return String(clauseId(x)) === String(cid); });
                if (master) {
                    master.checked = isChecked;
                    master.clauseValue = pick(c, 'clauseValue', 'ClauseValue', 'Car_Clause_Value', 'CAR_Clause_Value') || '';
                }
            });
            renderClauses(chosenClauses);
            // Deductibles: the API now returns savedDeductibleNames — the list of
            // deductible names that were actually checked when the quotation was last saved.
            // null means "all checked" (legacy / new form); an array (even empty) means
            // exactly those names should be selected.
            var savedDedNames = pick(m, 'savedDeductibleNames', 'SavedDeductibleNames');
            if (savedDedNames === null || savedDedNames === undefined) {
                // No info from server — check all (fresh form or old record without saved data)
                renderDeductibles(undefined);
            } else {
                // Server gave us the saved list — pass it so only those are checked
                renderDeductibles(Array.isArray(savedDedNames) ? savedDedNames : [], pick(m, 'deductibleValues', 'DeductibleValues'));
            }
            renderNotes('rptSpecialConditions', (pick(m, 'specialConditions', 'SpecialConditions') || []).map(function (x) { return typeof x === 'string' ? x : (pick(x, 'specialConditions', 'Special_Conditions', 'text') || ''); }), 'Enter Special Condition');
            renderNotes('rptExclusions', (pick(m, 'exclusions', 'Exclusions') || []).map(function (x) { return typeof x === 'string' ? x : (pick(x, 'exclusions', 'Exclusions', 'text') || ''); }), 'Enter Exclusions');
            setVal('txtnotes', pick(m, 'notes', 'Notes') || '');
            S.mainInstall = pick(m, 'installmentType', 'InstallmentType') || 'no-installment';
            document.querySelectorAll('input[name="mainInstallOption"]').forEach(function (r) { r.checked = r.value === S.mainInstall; });
            renderLocations();
            el('BtnUpdate').style.display = 'inline-block'; el('btnSave').style.display = 'none';
        } catch (e) { notice('Quotation could not be loaded: ' + e.message); }
    }

    /* ------------------------------------------------------------------ */
    /* wiring                                                             */
    /* ------------------------------------------------------------------ */
    function wire() {
        var dp = el('DDLPolicyPeriod'); dp.innerHTML = '<option value="">Select Month</option>';
        for (var m = 1; m <= 200; m++) { var o = document.createElement('option'); o.value = String(m); o.textContent = String(m); dp.appendChild(o); }
        dp.addEventListener('change', onPeriodDropdownChanged);
        // 'change' only: recalculating on blur altered a saved period (and premium) by just tabbing through.
        el('TxtStartDate').addEventListener('change', onProjectStartChanged);
        el('TxtEndDate').addEventListener('change', onProjectEndChanged);
        initCompanyPicker();
        el('TxtPrincipal').addEventListener('input', function () { setText('earProjectNameEcho', this.value); if (!getVal('earProjectName')) setVal('earProjectName', this.value); });
        el('earProjectName').addEventListener('input', function () { setText('earProjectNameEcho', this.value); });
        el('TxtMobileNo').addEventListener('input', function () { this.value = this.value.replace(/\D/g, '').slice(0, 10); validateContact(false); });
        el('TxtMobileNo').addEventListener('blur', function () { validateContact(false); });
        el('TxtEmailID').addEventListener('input', function () { if (this.classList.contains('is-invalid')) validateContact(false); });
        el('TxtEmailID').addEventListener('blur', function () { validateContact(false); });
        // location panel
        el('btnAddLocation').addEventListener('click', openLocation);
        LOCATION_REQUIRED.forEach(function (f) { var c = el(f[0]); if (!c) return; c.addEventListener('input', clearRequiredHighlight); c.addEventListener('change', clearRequiredHighlight); });
        el('btnCloseLocation').addEventListener('click', closeLocation);
        el('btnCancelLocation').addEventListener('click', closeLocation);
        el('btnSaveLocation').addEventListener('click', saveLocation);
        el('btnPrevLocation').addEventListener('click', function () { navLocation(-1); });
        el('btnNextLocation').addEventListener('click', function () { navLocation(1); });
        // CAR: two-level description picker
        el('DDLHeader').addEventListener('change', onHeaderChange);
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
        // Premium inputs
        var pcIds = ['carPcRateFMonth', 'carPcAddMonths', 'carPcRateTenMonth', 'carPcDiscount', 'carPcSTFIRate', 'carPcNatcatDiscount', 'carPcEscalation', 'carPcLongTermDiscount'];
        pcIds.forEach(function (id) { el(id).addEventListener('input', function (e) { decimalOnly(e); if (id === 'carPcSTFIRate') setStfiFromTyped(); calcLocationForm(); }); });
        ['carPcSTFI', 'carPcEQ', 'carPcTerrorism500'].forEach(function (id) { el(id).addEventListener('change', calcLocationForm); });
        document.querySelectorAll('input[name="carPcInstallOption"]').forEach(function (r) { r.addEventListener('change', calcLocationForm); });
        document.querySelectorAll('input[name="mainInstallOption"]').forEach(function (r) { r.addEventListener('change', function () { S.mainInstall = this.value; renderMainPremium(); }); });
        MAIN_EDIT.forEach(function (m) { var e = el(m[0]); if (!e) return; e.addEventListener('input', onMainEdit); e.addEventListener('blur', syncMainInputs); });
        el('gvEARLocations').addEventListener('click', function (e) {
            var ed = e.target.closest('[data-edit]'), dl = e.target.closest('[data-del]');
            if (ed) editLocation(+ed.dataset.edit); else if (dl) deleteLocation(+dl.dataset.del);
        });
        el('btnAddmore').addEventListener('click', function () { addHypo(''); });
        el('grdHypotication').addEventListener('click', function (e) {
            var b = e.target.closest('.ear-icon-btn'); if (!b) return;
            var rows = el('grdHypotication').querySelectorAll('.hypo-row');
            if (rows.length > 1) b.closest('.hypo-row').remove(); else b.closest('.hypo-row').querySelector('input').value = '';
        });
        document.addEventListener('click', function (e) {
            var selectBtn = e.target.closest('[data-bulk-select]');
            var clearBtn = e.target.closest('[data-bulk-clear]');
            var btn = selectBtn || clearBtn;
            if (!btn) return;
            var type = btn.getAttribute(selectBtn ? 'data-bulk-select' : 'data-bulk-clear');
            var host = el(type === 'addon' ? 'carAddonBody' : 'carClauseBody');
            if (!host) return;
            host.querySelectorAll(type === 'addon' ? '.chk-addon' : '.chk-clause').forEach(function (box) { box.checked = !!selectBtn; });
            updateBulkCount(host, type);
        });
        ['carAddonBody', 'carClauseBody'].forEach(function (hostId) {
            el(hostId).addEventListener('change', function (e) {
                if (e.target.matches('.chk-addon')) updateBulkCount(el(hostId), 'addon');
                if (e.target.matches('.chk-clause')) updateBulkCount(el(hostId), 'clause');
            });
        });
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
        el('btnSave').addEventListener('click', function () { persist(false); });
        el('BtnUpdate').addEventListener('click', function () { persist(true); });
        el('btnSlip').addEventListener('click', generateSlip);
        el('carForm').addEventListener('submit', function (e) { e.preventDefault(); });
        setText('year', new Date().getFullYear());
    }

    /* ------------------------------------------------------------------ */
    /* boot                                                               */
    /* ------------------------------------------------------------------ */
    async function boot() {
        if (!$ || !$.fn || !$.fn.select2) { notice('jQuery / select2 could not be loaded. Check your internet connection and reload.'); }
        // Inject once: allow saved-locations grid headers to wrap so long column
        // titles (e.g. "Project Cost (₹)") don't overflow or push columns too wide.
        (function injectGridHeaderWrap() {
            if (document.getElementById('car-grid-wrap-style')) return;
            var s = document.createElement('style');
            s.id = 'car-grid-wrap-style';
            // #gvEARLocations is the <tbody>; the <thead> is its sibling inside the
            // parent <table>. We target the closest ancestor table's thead instead.
            s.textContent = [
                '#gvEARLocations, #gvEARLocations + * { }', // keep specificity balanced
                'table:has(#gvEARLocations) thead th { white-space: normal; word-break: break-word; min-width: 60px; }'
            ].join('\n');
            document.head.appendChild(s);
        }());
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