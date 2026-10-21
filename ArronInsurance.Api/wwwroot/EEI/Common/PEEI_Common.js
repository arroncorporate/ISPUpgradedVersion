/* ============================================================
   PEEI_Common.js - shared by View_PEEI_PremiumCalc_Detail.html
   and PEEIGenerateSlip.html

   Change ONLY the PEEI_CFG block if your URLs / login storage differ.
   ============================================================ */

var PEEI_CFG = {
    apiBase: '/api/peei',                                   // PEEI_Risk_Calc_Controller route

    pages: {
        //login: '/AdminLogin.html',
        master: '/EEI/PEEI_Risk_Calc_Master.html',          // premium calculation page
        slip: '/EEI/PEEIGenerateSlip.html',
        view: '/EEI/View_PEEI_PremiumCalc_Detail.html'
    },

    defaultProductId: '49',

    session: {
        loginId: ['loginId', 'OTPUserID'],                       
        locationId: ['LocationID', 'locationId', 'TempLocation'],
        loginType: ['loginType', 'TempLoginType']
    }
};


var PEEI = (function () {

    /* ============================================================
       STORAGE
       ============================================================ */

    function stored(keys) {
        keys = [].concat(keys);                       // accepts one key or a list of keys
        for (var i = 0; i < keys.length; i++) {
            var v = sessionStorage.getItem(keys[i]) || localStorage.getItem(keys[i]);
            if (v) return v;
        }
        return '';
    }

    function qs(name) {

        var p = new URLSearchParams(location.search);

        var want = name.toLowerCase();

        var found = '';

        p.forEach(function (v, k) {

            if (!found && k.toLowerCase() === want) {
                found = v;
            }

        });

        return found;
    }


    /* ============================================================
       PRODUCT ID
       ============================================================ */

    function productId() {

        return qs('productId') ||
            qs('Info') ||
            PEEI_CFG.defaultProductId;
    }


    /* ============================================================
       SAFE PAGE URL RESOLVER
       ============================================================ */

    function resolvePageUrl(pageName) {

        var key = String(pageName || '').toLowerCase();

        var pages = PEEI_CFG.pages;


        if (key === 'master' ||
            key === 'premium' ||
            key === 'premiumcalc') {

            return pages.master;
        }


        if (key === 'slip' ||
            key === 'generate-slip') {

            return pages.slip;
        }


        if (key === 'view' ||
            key === 'quotation-list' ||
            key === 'list') {

            return pages.view;
        }


        if (key === 'login') {

            return pages.login;
        }


        return '';
    }


    /* ============================================================
       API HEADERS
       ============================================================ */


    function headers() {
        // const token = stored('authToken');
        const token =
            sessionStorage.getItem('authToken') ||
            localStorage.getItem('authToken') ||
            '';

        return {
            'Content-Type': 'application/json',

            // JWT Authentication
            ...(token ? {
                'Authorization': `Bearer ${token}`
            } : {}),

            // Existing headers — unchanged
            'X-Login-Id':
                stored(PEEI_CFG.session.loginId),

            'X-Location-Id':
                stored(PEEI_CFG.session.locationId),

            'X-Login-Type':
                stored(PEEI_CFG.session.loginType),

            'X-Product-Id':
                productId()
        };
    }

    function headersold() {

        return {

            'Content-Type': 'application/json',

            'X-Login-Id':
                stored(PEEI_CFG.session.loginId),

            'X-Location-Id':
                stored(PEEI_CFG.session.locationId),

            'X-Login-Type':
                stored(PEEI_CFG.session.loginType),

            'X-Product-Id':
                productId()
        };
    }


    /* ============================================================
       LOGIN CHECK
       Same guard as:
       if (Session["loginId"] == null)
           Response.Redirect("~/AdminLogin.aspx")
       ============================================================ */

    // function requireLogin() {

    //     if (!stored(PEEI_CFG.session.loginId)) {

    //         location.href = PEEI_CFG.pages.login;

    //         return false;
    //     }

    //     return true;
    // }


    /* ============================================================
       RAW FETCH
       ============================================================ */

    function raw(method, path, body) {

        return fetch(PEEI_CFG.apiBase + path, {

            method: method,

            headers: headers(),

            body: body === undefined
                ? undefined
                : JSON.stringify(body)

        });
    }


    /* ============================================================
       API CALL
       ============================================================ */

    async function call(method, path, body) {

        var res = await raw(method, path, body);

        var data = null;


        try {

            data = await res.json();

        }
        catch (e) {

            // Ignore invalid/empty JSON response
        }


        if (!res.ok) {

            throw new Error(
                (data && data.message) ||
                ('Request failed (' + res.status + ')')
            );
        }


        return data;
    }


    /* ============================================================
       HTML ESCAPE
       ============================================================ */

    function esc(s) {

        return String(s == null ? '' : s)
            .replace(/[&<>"']/g, function (c) {

                return {
                    '&': '&amp;',
                    '<': '&lt;',
                    '>': '&gt;',
                    '"': '&quot;',
                    "'": '&#39;'

                }[c];

            });
    }


    /* ============================================================
       FIX /EEI/undefined LINKS
       
       This prevents URLs such as:

       https://localhost:54321/EEI/undefined

       If an old menu record contains an empty/undefined URL,
       it will use the PEEI View page instead.
       ============================================================ */

    function fixUndefinedLinks(root) {

        root = root || document;


        if (!root.querySelectorAll) {

            return;
        }


        var links = root.querySelectorAll('a[href]');


        for (var i = 0; i < links.length; i++) {

            var href =
                links[i].getAttribute('href') || '';


            /*
             * Detect:
             *
             * /EEI/undefined
             * /EEI/undefined?Info=49
             * /undefined
             */
            if (
                /\/EEI\/undefined(?:[?#].*)?$/i.test(href) ||
                /(?:^|\/)undefined(?:[?#].*)?$/i.test(href)
            ) {

                links[i].setAttribute(
                    'href',
                    PEEI_CFG.pages.view
                );
            }
        }
    }


    /* ============================================================
       DYNAMIC MENU LINK PROTECTION
       
       This handles menu links that are created AFTER page load.
       ============================================================ */

    function startUndefinedLinkGuard() {

        if (!document ||
            !document.documentElement) {

            return;
        }


        /*
         * Check links already present.
         */
        fixUndefinedLinks(document);


        /*
         * Watch dynamically-created menu links.
         */
        if (window.MutationObserver) {

            new MutationObserver(function (mutations) {

                for (var i = 0; i < mutations.length; i++) {

                    for (
                        var j = 0;
                        j < mutations[i].addedNodes.length;
                        j++
                    ) {

                        var node =
                            mutations[i].addedNodes[j];


                        if (node.nodeType === 1) {

                            fixUndefinedLinks(node);
                        }
                    }
                }

            }).observe(

                document.documentElement,

                {
                    childList: true,
                    subtree: true
                }
            );
        }


        /*
         * Final protection before navigation.
         *
         * If the clicked menu link is /undefined,
         * prevent the 404 and open the PEEI View page.
         */
        document.addEventListener(
            'click',
            function (ev) {

                var a = ev.target;


                while (
                    a &&
                    a !== document &&
                    a.tagName !== 'A'
                ) {

                    a = a.parentNode;
                }


                if (!a ||
                    a === document) {

                    return;
                }


                var href =
                    a.getAttribute('href') || '';


                if (
                    /\/EEI\/undefined(?:[?#].*)?$/i.test(href) ||
                    /(?:^|\/)undefined(?:[?#].*)?$/i.test(href)
                ) {

                    ev.preventDefault();

                    ev.stopPropagation();


                    window.location.href =
                        PEEI_CFG.pages.view;
                }

            },
            true
        );
    }


    /* ============================================================
       PUBLIC METHODS
       ============================================================ */

    return {

        qs: qs,

        productId: productId,

        resolvePageUrl: resolvePageUrl,

        fixUndefinedLinks: fixUndefinedLinks,

        startUndefinedLinkGuard: startUndefinedLinkGuard,

        headers: headers,

        //requireLogin: requireLogin,

        raw: raw,

        esc: esc,


        get: function (p) {

            return call(
                'GET',
                p
            );
        },


        post: function (p, b) {

            return call(
                'POST',
                p,
                b || {}
            );
        }
    };

})();


/* ============================================================
   START UNDEFINED LINK GUARD
   ============================================================ */

document.addEventListener(
    'DOMContentLoaded',
    function () {

        if (
            typeof PEEI !== 'undefined' &&
            PEEI.startUndefinedLinkGuard
        ) {

            PEEI.startUndefinedLinkGuard();
        }

    }
);