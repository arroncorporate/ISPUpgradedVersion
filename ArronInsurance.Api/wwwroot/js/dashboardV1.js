/* =========================================================
   dashboardV1.js  -  AGEL dashboard (separate file, dashboard.js is NOT changed)
   - Card counts : GET /api/dashboard/agel-counts   (usp_GetAgelProductCounts)
                   AGEL = total, AEL / APSEZ / ATGL ... = insured name wise
   - Record grid : GET /api/dashboard/agel-products (usp_GetAgelRfqPage, server-side paging)
   - Grid hidden by default.
     Click a card = show that entity's records, click another card = switch,
     click the same card again = hide.
   - View button : resolves QuoteId / QuotationId / ProductId and opens the
                   product's Generate Slip page (links collected from the product pages).
========================================================= */
(function () {
    'use strict';

    const $ = id => document.getElementById(id);

    const PAGE_SIZE = 10;

    // every card : element id = 'card' + name, count id = 'count' + name
    const ENTITIES = ['AGEL', 'AEL', 'APSEZ', 'ATGL', 'AESL', 'APPL',
        'Others', 'APL', 'ACC', 'Ambuja', 'NDTV'];

    /* ---------------------------------------------------------
       PAGES : slip page of every product (collected from the product files)
         SAT    : sat-premium-calc.js           -> /SAT/generate-slip.html
         CGL    : premium-calc.js               -> /CGL/generate-slip.html
         IAR    : iar-generate-slip.js          -> /IAR/GenerateSlip.html
         MARINE : premium-calc_1.js             -> /Marine/generate-slip.html
         PEEI   : PEEI_Risk_Calc_Service.cs     -> /EEI/PEEIGenerateSlip.html
         EAR    : engineering-above-quotation.js-> /Engineering/generate-slip.html
       If a page lives in a different folder on your server, change it here.
    --------------------------------------------------------- */
    const SLIP_PAGES = {
        SAT: ({ quoteId, quotationId, productId }) =>
            `/SAT/generate-slip.html?quoteId=${quoteId}&quotationId=${quotationId}&info=${productId}`,

        CGL: ({ quoteId, quotationId }) =>
            `/CGL/generate-slip.html?quoteId=${quoteId}&quotationId=${quotationId}&slipGenerated=false`,

        IAR: ({ quoteId, quotationId, productId }) =>
            `/IAR/GenerateSlip.html?quoteId=${quoteId}&quotationId=${quotationId}&productId=${productId}`,

        MARINE: ({ quoteId, quotationId, productId }) =>
            `/Marine/generate-slip.html?Info=${productId}&quoteid=${quoteId}&quotationId=${quotationId}`,

        PEEI: ({ quoteId, quotationId, productId }) =>
            `/EEI/PEEIGenerateSlip.html?quoteId=${quoteId}&quotationId=${quotationId}&productId=${productId}`,

        EAR: ({ quoteId, quotationId, productId }) =>
            `/Engineering/generate-slip.html?Info=${productId}&quoteId=${quoteId}&quotationId=${quotationId}&productId=${productId}`
    };

    /* ---------------------------------------------------------
       DEFAULT PRODUCT IDS : used only when the database / API does not return a ProductId.
       (SAT 10072 = sat-premium-calc.js, EAR 70 = engineering-above-quotation.js,
        Marine 15-21 = premium-calc_1.js, IAR 6 / PEEI 11 = product list in DashboardService)
       CHANGE HERE if your product ids are different.
    --------------------------------------------------------- */
    const DEFAULT_PRODUCT_IDS = {
        SAT: 10072,
        CGL: 0,
        IAR: 6,
        MARINE: 21,
        PEEI: 11,
        EAR: 70
    };

    let currentPage = 1;
    let totalRecords = 0;
    let currentEntity = '';      // '' = nothing open

    /* ---------------- AUTH / HTTP ---------------- */

    function getAuthHeaders() {
        const token = sessionStorage.getItem('authToken') || '';
        return token ? { 'Authorization': `Bearer ${token}` } : {};
    }

    // headers used by the product APIs (same keys the product pages use)
    function getProductApiHeaders() {
        const token = sessionStorage.getItem('authToken') ||
            localStorage.getItem('authToken') || '';
        const loginId = sessionStorage.getItem('loginId') ||
            sessionStorage.getItem('OTPUserID') || '';
        const loginType = sessionStorage.getItem('loginType') ||
            sessionStorage.getItem('TempLoginType') || '';

        const headers = { 'Accept': 'application/json' };
        if (token) headers['Authorization'] = `Bearer ${String(token).replace(/^Bearer\s+/i, '').trim()}`;
        if (loginId) headers['X-Login-Id'] = loginId;
        if (loginType) headers['X-Login-Type'] = loginType;
        return headers;
    }

    function esc(value) {
        return String(value ?? '').replace(/[&<>'"]/g, c => ({
            '&': '&amp;', '<': '&lt;', '>': '&gt;', "'": '&#39;', '"': '&quot;'
        }[c]));
    }

    async function getJson(url) {
        const response = await fetch(url, {
            cache: 'no-store',
            headers: getAuthHeaders()
        });

        let data = null;
        try { data = await response.json(); } catch (e) { /* not json */ }

        if (!response.ok) {
            throw new Error(
                (data && data.message) ||
                `Request failed (${response.status}) : ${url}`
            );
        }

        if (!data || data.success === false) {
            throw new Error(
                (data && data.message) || 'Unable to load AGEL data.'
            );
        }

        return data;
    }

    // plain JSON call to a product API (no "success" wrapper expected)
    async function getProductJson(url) {
        const response = await fetch(url, {
            cache: 'no-store',
            credentials: 'same-origin',
            headers: getProductApiHeaders()
        });

        let data = null;
        try { data = await response.json(); } catch (e) { /* not json */ }

        if (response.status === 401) {
            throw new Error('Your session has expired. Please login again.');
        }

        if (!response.ok) {
            throw new Error(
                (data && (data.message || data.title)) ||
                `Request failed (${response.status}).`
            );
        }

        return data || {};
    }

    // case-insensitive property reader  ->  pick(obj, 'quotationId', 'QuotationId')
    function pick(obj, ...keys) {
        if (!obj || typeof obj !== 'object') return undefined;
        for (const key of keys) {
            const actual = Object.keys(obj).find(k => k.toLowerCase() === String(key).toLowerCase());
            if (actual && obj[actual] !== undefined && obj[actual] !== null && obj[actual] !== '') {
                return obj[actual];
            }
        }
        return undefined;
    }

    function toPositiveInt(value) {
        const n = Number(value);
        return Number.isInteger(n) && n > 0 ? n : 0;
    }

    /* ---------------- SHOW / HIDE GRID ---------------- */

    function isOpen() {
        const panel = $('sectionAgelProducts');
        return !!panel && panel.style.display !== 'none';
    }

    function setActiveCard(entity) {
        ENTITIES.forEach(name => {
            const card = $('card' + name);
            if (card) card.classList.toggle('active', name === entity);
        });
    }

    function setOpen(open) {
        const panel = $('sectionAgelProducts');
        if (panel) panel.style.display = open ? '' : 'none';

        if (!open) {
            currentEntity = '';
            setActiveCard('');
        }
    }

    function toggleGrid(entity) {

        // same card clicked again -> hide
        if (isOpen() && currentEntity === entity) {
            setOpen(false);
            return;
        }

        currentEntity = entity;

        if ($('agelProduct')) $('agelProduct').value = '';
        if ($('agelSearch')) $('agelSearch').value = '';

        if ($('agelTitle')) $('agelTitle').textContent = entity + ' - All Products';

        setActiveCard(entity);
        setOpen(true);
        currentEntity = entity;      // setOpen(true) keeps it, set again for clarity

        loadRecords(1);

        const panel = $('sectionAgelProducts');
        if (panel) panel.scrollIntoView({ behavior: 'smooth', block: 'start' });
    }

    /* ---------------- CARD COUNTS ---------------- */

    function setCount(name, value) {
        const el = $('count' + name);
        if (el) el.textContent = value;
    }

    async function loadCounts() {

        try {
            const data = await getJson('/api/dashboard/agel-counts');

            // AGEL = total of all records
            setCount('AGEL', data.total || 0);

            // insured name wise cards
            const map = {};
            (data.entityCounts || []).forEach(x => { map[x.product] = x.count; });

            ENTITIES.forEach(name => {
                if (name === 'AGEL') return;
                setCount(name, map[name] || 0);
            });
        }
        catch (error) {
            console.error('AGEL counts error:', error);

            ENTITIES.forEach(name => setCount(name, '-'));
            if ($('cardAGEL')) $('cardAGEL').title = error.message;
        }
    }

    /* ---------------- GRID ---------------- */

    async function loadRecords(page) {

        const body = $('agelProductBody');
        if (!body) return;

        currentPage = page || 1;

        body.innerHTML =
            '<tr><td colspan="7" class="empty">Loading...</td></tr>';

        try {
            const search = $('agelSearch') ? $('agelSearch').value.trim() : '';
            const product = $('agelProduct') ? $('agelProduct').value : '';
            const entity = currentEntity === 'AGEL' ? '' : currentEntity;

            const url =
                '/api/dashboard/agel-products' +
                `?search=${encodeURIComponent(search)}` +
                `&product=${encodeURIComponent(product)}` +
                `&entity=${encodeURIComponent(entity)}` +
                `&pageNumber=${currentPage}` +
                `&pageSize=${PAGE_SIZE}`;

            const data = await getJson(url);
            const items = data.items || [];

            totalRecords = data.total || 0;

            // QuoteId / QuotationId / ProductId are kept on the button.
            // If the API returns quoteId / quotationId / productId they are used as they are,
            // otherwise they are resolved from the database (product APIs) on click.
            body.innerHTML = items.length
                ? items.map(x => `<tr>
                        <td>${esc(x.rfqNo)}</td>
                        <td>${esc(x.insuredName)}</td>
                        <td>${esc(x.product)}</td>
                        <td>${esc(x.createdDate)}</td>
                        <td>${esc(x.createdBy || '-')}</td>
                        <td>${esc(x.status)}</td>
                        <td>
                            <button type="button" class="agel-view-btn"
                                    data-product="${esc(x.product)}"
                                    data-id="${esc(x.rfqId)}"
                                    data-quote-id="${esc(x.quoteId ?? x.rfqId)}"
                                    data-quotation-id="${esc(x.quotationId ?? '')}"
                                    data-product-id="${esc(x.productId ?? '')}">View</button>
                        </td>
                    </tr>`).join('')
                : '<tr><td colspan="7" class="empty">No records found.</td></tr>';

            renderPager();
        }
        catch (error) {
            console.error('AGEL records error:', error);

            body.innerHTML =
                `<tr><td colspan="7" style="color:#c62828;padding:12px;">
                    ${esc(error.message)}
                 </td></tr>`;

            if ($('agelPager')) $('agelPager').innerHTML = '';
        }
    }

    /* ---------------- PAGINATION ---------------- */

    function renderPager() {

        const box = $('agelPager');
        if (!box) return;

        if (!totalRecords) {
            box.innerHTML = '';
            return;
        }

        const totalPages = Math.max(1, Math.ceil(totalRecords / PAGE_SIZE));
        const from = (currentPage - 1) * PAGE_SIZE + 1;
        const to = Math.min(currentPage * PAGE_SIZE, totalRecords);

        function btn(label, page, disabled, active) {
            return `<button type="button" class="pg-btn${active ? ' active' : ''}"
                            data-page="${page}" ${disabled ? 'disabled' : ''}>${label}</button>`;
        }

        // page numbers: 1 ... current-1 current current+1 ... last
        const pages = [];
        const add = p => { if (p >= 1 && p <= totalPages && !pages.includes(p)) pages.push(p); };

        add(1); add(2);
        add(currentPage - 1); add(currentPage); add(currentPage + 1);
        add(totalPages);
        pages.sort((a, b) => a - b);

        let numbers = '';
        let last = 0;

        pages.forEach(p => {
            if (p - last > 1) numbers += '<span class="pg-dots">...</span>';
            numbers += btn(p, p, false, p === currentPage);
            last = p;
        });

        box.innerHTML =
            `<div class="pg-info">Showing ${from}&ndash;${to} of ${totalRecords}</div>
             <div class="pg-btns">
                ${btn('First', 1, currentPage === 1)}
                ${btn('Previous', currentPage - 1, currentPage === 1)}
                ${numbers}
                ${btn('Next', currentPage + 1, currentPage === totalPages)}
                ${btn('Last', totalPages, currentPage === totalPages)}
             </div>`;
    }

    /* ---------------- VIEW : resolve ids + open slip page ---------------- */

    /* Resolve QuoteId / QuotationId / ProductId per product.
       row = { id, quoteId, quotationId, productId }  (from the grid button)
       - if quotationId already came from the database with the grid row, it is used directly
       - otherwise it is fetched from the product API that the product pages use           */
    const RESOLVERS = {

        // SAT : single table, quote id = quotation id
        SAT: async row => ({
            quoteId: row.quoteId,
            quotationId: row.quotationId || row.quoteId,
            productId: row.productId || DEFAULT_PRODUCT_IDS.SAT
        }),

        // CGL : GET /api/cgl/view-cgl-quotation/{quoteId}  -> quoteId, quotationId
        CGL: async row => {
            if (row.quotationId) return { ...row };

            const d = await getProductJson(
                `/api/cgl/view-cgl-quotation/${encodeURIComponent(row.quoteId)}`);

            return {
                quoteId: toPositiveInt(pick(d, 'quoteId')) || row.quoteId,
                quotationId: toPositiveInt(pick(d, 'quotationId')),
                productId: row.productId || DEFAULT_PRODUCT_IDS.CGL
            };
        },

        // MARINE : GET /api/marine/view-marine-quotation/{quoteId}
        //          -> quotationId, header.ProductID
        MARINE: async row => {
            if (row.quotationId && row.productId) return { ...row };

            const d = await getProductJson(
                `/api/marine/view-marine-quotation/${encodeURIComponent(row.quoteId)}`);

            return {
                quoteId: row.quoteId,
                quotationId: row.quotationId || toPositiveInt(pick(d, 'quotationId')),
                productId: row.productId ||
                    toPositiveInt(pick(d.header, 'ProductID', 'productId')) ||
                    DEFAULT_PRODUCT_IDS.MARINE
            };
        },

        // EAR : GET /EngineeringAboveRiskQuotation/Latest/{quoteId} -> quotationId
        EAR: async row => {
            if (row.quotationId) {
                return { ...row, productId: row.productId || DEFAULT_PRODUCT_IDS.EAR };
            }

            const d = await getProductJson(
                `/EngineeringAboveRiskQuotation/Latest/${encodeURIComponent(row.quoteId)}`);

            return {
                quoteId: row.quoteId,
                quotationId: toPositiveInt(pick(d, 'quotationId')),
                productId: row.productId || toPositiveInt(pick(d, 'productId')) || DEFAULT_PRODUCT_IDS.EAR
            };
        },

        // IAR : no lookup API in the product files.
        //       quotationId must come with the grid row (database); fallback = quoteId
        IAR: async row => ({
            quoteId: row.quoteId,
            quotationId: row.quotationId || row.quoteId,
            productId: row.productId || DEFAULT_PRODUCT_IDS.IAR
        }),

        // PEEI : no lookup API in the product files.
        //        quotationId must come with the grid row (database); fallback = quoteId
        PEEI: async row => ({
            quoteId: row.quoteId,
            quotationId: row.quotationId || row.quoteId,
            productId: row.productId || DEFAULT_PRODUCT_IDS.PEEI
        })
    };

    async function viewRfq(product, row) {

        const key = String(product || '').trim().toUpperCase();
        const resolver = RESOLVERS[key];
        const buildUrl = SLIP_PAGES[key];

        if (!resolver || !buildUrl) {
            alert(`Slip page for ${product} is not configured yet.`);
            return;
        }

        if (!row.quoteId) {
            alert('Invalid quotation ID.');
            return;
        }

        const ids = await resolver(row);

        if (!ids.quoteId || !ids.quotationId) {
            throw new Error(
                'This quotation has no saved details yet. Open Premium Calculation and save first.');
        }

        window.location.assign(buildUrl(ids));
    }

    function readRowFromButton(button) {
        const id = toPositiveInt(button.getAttribute('data-id'));

        return {
            id: id,
            quoteId: toPositiveInt(button.getAttribute('data-quote-id')) || id,
            quotationId: toPositiveInt(button.getAttribute('data-quotation-id')),
            productId: toPositiveInt(button.getAttribute('data-product-id'))
        };
    }

    /* ---------------- EVENTS ---------------- */

    function bind() {

        // every card (AGEL, AEL, APSEZ ...) opens the grid for that entity
        ENTITIES.forEach(name => {
            const card = $('card' + name);
            if (card) card.addEventListener('click', () => toggleGrid(name));
        });

        if ($('agelSearchBtn')) $('agelSearchBtn').addEventListener('click', () => loadRecords(1));

        if ($('agelSearch')) {
            $('agelSearch').addEventListener('keydown', e => {
                if (e.key === 'Enter') loadRecords(1);
            });
        }

        if ($('agelProduct')) $('agelProduct').addEventListener('change', () => loadRecords(1));

        if ($('agelPager')) {
            $('agelPager').addEventListener('click', e => {
                const b = e.target.closest('.pg-btn');
                if (!b || b.disabled) return;

                loadRecords(Number(b.getAttribute('data-page')));
            });
        }

        if ($('agelProductBody')) {
            $('agelProductBody').addEventListener('click', async e => {
                const b = e.target.closest('.agel-view-btn');
                if (!b || b.disabled) return;

                const label = b.textContent;
                b.disabled = true;
                b.textContent = 'Opening...';

                try {
                    await viewRfq(b.getAttribute('data-product'), readRowFromButton(b));
                }
                catch (error) {
                    console.error('View RFQ error:', error);
                    alert(error.message || 'Unable to open the quotation.');
                }
                finally {
                    b.disabled = false;
                    b.textContent = label;
                }
            });
        }
    }

    if (!sessionStorage.getItem('authToken') &&
        !sessionStorage.getItem('loginId')) {
        return; // not logged in - dashboard.js redirects to login
    }

    bind();
    loadCounts();   // card counts only - grid stays hidden until a card is clicked
})();