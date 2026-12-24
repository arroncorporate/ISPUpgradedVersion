/* =============================================================================
   wwwroot/OfficePackage/officepackage-common.js
   Shared by Office Package and Household: product selection, API calls,
   calculation and formatting.
   ============================================================================= */
(function () {
    'use strict';

    const PRODUCTS = {
        OfficePackage: { key: 'OfficePackage', title: 'Office Package Policy', short: 'Office Package', quotePrefix: 'OPK' },
        Household: { key: 'Household', title: 'Household Insurance Policy', short: 'Household', quotePrefix: 'HHP' }
    };
    // Same insurer filter as CPM
    const EXCLUDED_INSURERS = ['life', 'adani', 'health', 'uiic', 'hdfc general', 'testing company'];

    const params = new URLSearchParams(location.search);
    const info = (params.get('Info') || '').trim();
    const ids = window.PackageConfig.productIds;
    const keys = Object.keys(PRODUCTS);
    const idOf = key => String(ids[key] ?? '').trim();

    // Info = Product ID. Until an ID is configured, ?product=<key> previews it.
    let key = keys.find(k => idOf(k) && idOf(k) === info);
    if (!key) {
        const asked = params.get('product');
        if (keys.includes(asked) && !idOf(asked)) key = asked;
        else if (!info && keys.every(k => !idOf(k))) key = keys[0];
    }
    if (!key) {
        document.querySelector('main').innerHTML =
            '<div class="cpm-message error" role="alert">This product is not configured. Check the Info value in the address and the Product IDs in officepackage-config.js.</div>';
        window.Package = null;
        return;
    }
    const product = Object.assign({ risks: [], addons: [], clauses: [] }, PRODUCTS[key]);
    const productId = Number(idOf(key)) || 0;
    const data = { gstRate: 18, insurers: [], states: [] };
    document.title = `${product.short} - ${document.title}`;

    const $ = id => document.getElementById(id);
    const num = v => parseFloat(String(v ?? '').replace(/,/g, '')) || 0;
    const fmt = n => Math.round(num(n)).toLocaleString('en-IN');
    const esc = s => String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
    const dmy = iso => iso ? String(iso).slice(0, 10).split('-').reverse().join('/') : '';

    // ── API (same headers as CPM) ──────────────────────────────────────────
    const stored = k => sessionStorage.getItem(k) || localStorage.getItem(k) || '';
    const getToken = () => stored('authToken') || stored('token');

    async function request(url, options = {}) {
        const token = getToken();
        if (!token) throw new Error('Login token missing. Please log in again.');
        const headers = Object.assign({
            'X-Login-Id': sessionStorage.getItem('loginId') || sessionStorage.getItem('OTPUserID') || '',
            Authorization: `Bearer ${token}`
        }, options.headers);
        const locationId = sessionStorage.getItem('LocationID') || sessionStorage.getItem('TempLocation') || '';
        if (locationId) headers['X-Location-Id'] = locationId;
        if (options.json !== undefined) {
            headers['Content-Type'] = 'application/json';
            options = Object.assign({}, options, { body: JSON.stringify(options.json) });
        }
        const response = await fetch(url, Object.assign({}, options, { headers }));
        if (response.ok) return response;
        if (response.status === 401) throw new Error('Your session has expired. Please log in again.');
        const body = await response.json().catch(() => null);
        const fields = body?.errors && Object.values(body.errors).flat().join(' | ');
        throw new Error(body?.message || fields || body?.title || `Request failed (${response.status}).`);
    }

    const api = async (url, options) => (await request(url, options)).json().catch(() => null);
    const list = result => Array.isArray(result) ? result : (result?.data || []);

    async function download(url, fileName) {
        const href = URL.createObjectURL(await (await request(url)).blob());
        Object.assign(document.createElement('a'), { href, download: fileName }).click();
        setTimeout(() => URL.revokeObjectURL(href), 1000);
    }

    // ── Masters ────────────────────────────────────────────────────────────
    async function loadMasters() {
        const m = await api('/api/package/masters');
        product.risks = m.risks;
        product.addons = m.addons;
        product.clauses = m.clauses;
        data.gstRate = m.gstRate;
    }

    async function loadStates() {
        data.states = list(await api('/api/cpm/lookups/states'))
            .map(s => ({ id: Number(s.PK_StateID ?? s.stateId), name: s.Statename ?? s.stateName ?? '' }))
            .filter(s => s.id && s.name);
    }

    const districtCache = {};
    async function districts(stateId) {
        if (!stateId) return [];
        districtCache[stateId] ||= list(await api(`/api/cpm/lookups/districts/${Number(stateId)}`))
            .map(d => ({ id: Number(d.PK_DistrictId ?? d.districtId), name: d.DistrictName ?? d.districtName ?? '' }))
            .filter(d => d.id && d.name);
        return districtCache[stateId];
    }

    const entities = async () => list(await api('/api/master/entity/listed-entities'))
        .map(e => ({ id: Number(e.id ?? e.ID), name: e.listedEntity ?? e.ListedEntity ?? '' }));

    const companies = async entityId => list(await api(`/api/common/entities/${Number(entityId)}/companies`))
        .map(c => ({ id: Number(c.id), entityName: c.entityName ?? '', coCode: c.coCode ?? '' }));

    async function loadInsurers() {
        const unique = new Map();
        list(await api('/api/common/insurance-companies')).forEach(c => {
            const name = String(c.companyName ?? '').trim();
            const lower = name.toLowerCase();
            if (name && !EXCLUDED_INSURERS.some(w => lower.includes(w)) && !unique.has(lower)) unique.set(lower, { id: Number(c.id), name });
        });
        data.insurers = [...unique.values()];
    }

    const riskById = id => product.risks.find(r => r.id === Number(id));

    // EQ / STFI rate for a location, from the rate masters (as IAR does)
    async function locationRates(riskId, stateId, districtId, inceptionDate) {
        if (!riskId || !stateId || !districtId) return null;
        const query = new URLSearchParams({ riskId, stateId, districtId });
        if (inceptionDate) query.set('inceptionDate', inceptionDate);
        return api(`/api/package/location-rates?${query}`);
    }

    const placeName = s => `${s.districtName}, ${s.stateName || ''}${s.zone ? ' · Zone ' + s.zone : ''}`;

    // ── Calculation (the database recalculates the same way on save) ───────
    function itemCalc(it) {
        const premium = num(it.si) * num(it.rate) / 1000;
        const disc = Math.min(Math.max(num(it.disc), 0), 100);
        return { premium, final: premium * (1 - disc / 100) };
    }

    function sectionCalc(s) {
        const si = s.items.reduce((a, it) => a + num(it.si), 0);
        const base = s.items.reduce((a, it) => a + itemCalc(it).final, 0);
        const eq = s.eqOn ? si * num(s.eqRate) / 1000 : 0;
        const stfi = s.stfiOn ? si * num(s.stfiRate) / 1000 : 0;
        return { si, base, eq, stfi, total: base + eq + stfi };
    }

    function quoteCalc(q) {
        const t = { si: 0, base: 0, eq: 0, stfi: 0 };
        (q.sections || []).forEach(s => {
            const c = sectionCalc(s);
            t.si += c.si; t.base += c.base; t.eq += c.eq; t.stfi += c.stfi;
        });
        t.total = t.base + t.eq + t.stfi;
        t.gst = t.total * data.gstRate / 100;
        t.payable = t.total + t.gst;
        return t;
    }

    function toast(text, type = 'info') {
        const title = type === 'success' ? 'Success' : type === 'error' ? 'Error' : 'Information';
        if (window.Swal) return window.Swal.fire({ icon: type, title, html: String(text).split(' | ').map(esc).join('<br>') });
        window.alert(text);
    }

    async function confirmAction(text) {
        if (!window.Swal) return window.confirm(text);
        return (await window.Swal.fire({ icon: 'question', title: text, showCancelButton: true, confirmButtonText: 'Yes' })).isConfirmed;
    }

    // Links keep the product: Info when its ID is configured, else the preview key
    function page(name, extra) {
        const base = productId ? { Info: productId } : { product: product.key };
        return `/OfficePackage/officepackage-${name}.html?` + new URLSearchParams(Object.assign(base, extra || {}));
    }

    // Preview switch, shown only while the Product ID is not configured
    if (!productId) {
        const bar = document.createElement('div');
        bar.className = 'pkg-switch';
        const name = location.pathname.includes('quotation') ? 'quotation' : 'premium-calc';
        bar.innerHTML = '<span>Product IDs not configured yet, so quotations cannot be saved or listed:</span>' + keys.filter(k => !idOf(k)).map(k =>
            `<a href="/OfficePackage/officepackage-${name}.html?product=${k}"${k === product.key ? ' class="on"' : ''}>${esc(PRODUCTS[k].short)}</a>`).join('');
        document.querySelector('.nav')?.after(bar);
    }

    // Same header behaviour as CPM
    const welcome = $('welcomeUser');
    const loginName = sessionStorage.getItem('loginName') || sessionStorage.getItem('welcomeUser') || '';
    if (welcome && loginName) welcome.textContent = `Welcome, ${loginName}`;
    $('logoutBtn')?.addEventListener('click', () => {
        sessionStorage.clear();
        localStorage.removeItem('authToken');
        localStorage.removeItem('token');
        location.replace('/AdminLogin.html');
    });

    window.Package = {
        data, product, productId, params, $, num, fmt, esc, dmy, riskById, itemCalc, sectionCalc, quoteCalc, placeName, toast, confirmAction, page,
        api, request, download, loadMasters, loadStates, loadInsurers, districts, entities, companies, locationRates
    };
})();
