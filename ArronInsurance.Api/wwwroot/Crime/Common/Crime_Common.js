/* Crime_Common.js - shared helper for the Crime pages (same role as PEEI_Common.js for PEEI).
   Used by: Crime_Risk_Calc_Master, View_Crime_PremiumCalc_Detail, Crime_GenerateSlip. */
var CRIME_CFG = {
    api: '/api/crime',
    defaultProductId: '50',
    pages: {
        master: 'Crime_Risk_Calc_Master.html',
        view: 'View_Crime_PremiumCalc_Detail.html',
        slip: 'Crime_GenerateSlip.html'
    }
};

var CRIME = (function () {
    function param(name) {
        var p = new URLSearchParams(window.location.search);
        for (var kv of p) if (kv[0].toLowerCase() === name.toLowerCase()) return kv[1];
        return '';
    }
    function productId() { return param('Info') || sessionStorage.getItem('productId') || CRIME_CFG.defaultProductId; }

    // Same values the old .aspx read from Session / QueryString (identical keys to the PEEI page).
    function headers(json) {
        var s = function (k) { return sessionStorage.getItem(k); };
        var token = s('authToken') || localStorage.getItem('authToken') || '';
        var loginId = s('loginId') || s('OTPUserID');
        var locationId = s('locationId') || s('LocationID') || s('TempLocation');
        var loginType = s('loginType') || s('TempLoginType');
        var h = {};
        if (json) h['Content-Type'] = 'application/json';
        if (token) h['Authorization'] = 'Bearer ' + token;
        if (loginId) h['X-Login-Id'] = loginId;
        if (locationId) h['X-Location-Id'] = locationId;
        if (loginType) h['X-Login-Type'] = loginType;
        h['X-Product-Id'] = productId();
        return h;
    }

    async function request(path, opt) {
        var res = await fetch(CRIME_CFG.api + path, opt);
        var txt = await res.text().catch(function () { return ''; });
        var data = null;
        try { data = txt ? JSON.parse(txt) : null; } catch (e) { data = null; }
        if (!res.ok) throw new Error((data && (data.message || data.title)) || (txt || '').substring(0, 300) || ('Request failed - HTTP ' + res.status + '.'));
        return data;
    }

    return {
        param: param,
        productId: productId,
        headers: headers,
        // list endpoints return an array (or { data: [] }); object endpoints return the object
        get: async function (path, single) {
            var raw = await request(path, { headers: headers(false) });
            if (single) return raw;
            if (Array.isArray(raw)) return raw;
            if (raw && Array.isArray(raw.data)) return raw.data;
            return raw || {};          // single-object endpoints (e.g. /quotation-id) return the object itself
        },
        // raw fetch (file downloads / attachments): returns the Response
        raw: function (method, path, body) {
            var o = { method: method, headers: headers(!!body) };
            if (body) o.body = JSON.stringify(body);
            return fetch(CRIME_CFG.api + path, o);
        },
        post: function (path, body) {
            return request(path, { method: 'POST', headers: headers(true), body: JSON.stringify(body || {}) }).then(function (r) { return r || {}; });
        },
        esc: function (v) {
            return String(v == null ? '' : v).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;').replace(/'/g, '&#039;');
        },
        requireLogin: function () {
            var ok = !!(sessionStorage.getItem('authToken') || localStorage.getItem('authToken'));
            if (!ok) window.location.href = '/Default.html';
            return ok;
        }
    };
})();