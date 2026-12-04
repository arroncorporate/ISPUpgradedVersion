/* IAR Deductibles section - self-contained (no jQuery dependency).
   Saved in [Fire_Deductible_Data]. Loaded directly from PremiumCalc.html so it does
   not depend on how iar-bootstrap.js loads iar-premium-calc.js. */
(function () {
    "use strict";

    var DEFAULTS = [
        { DeductibleId: 0, Deductible: "Excess", DeductibleValue: "5% of claim amount. Subj. to a min. of 10 Lakhs, where TSI of the entity is less than 1500 Cr & 25 Lakhs where it is more than 1500Cr." },
        { DeductibleId: 0, Deductible: "MBD", DeductibleValue: "5% of claim amount. Subj. to a min. of 10 Lakhs, where TSI of the entity is less than 1500 Cr & 25 Lakhs where it is more than 1500Cr." },
        { DeductibleId: 0, Deductible: "Material Damage", DeductibleValue: "5% of claim amount. Subj. to a min. of 10 Lakhs, where TSI of the entity is less than 1500 Cr & 25 Lakhs where it is more than 1500Cr." },
        { DeductibleId: 0, Deductible: "FLOP", DeductibleValue: "7 Days of Gross profit of the affected unit/ department, where TSI of the entity is less than 1500 Cr & 14 days of Gross profit of the affected unit/ department, where it is more than 1500Cr.." },
        { DeductibleId: 0, Deductible: "MLOP", DeductibleValue: "7 Days of Gross profit of the affected unit/ department, where TSI of the entity is less than 1500 Cr & 14 days of Gross profit of the affected unit/ department, where it is more than 1500Cr.." }
    ];

    var dirty = false;
    var rowsEl, bodyEl, iconEl;

    function esc(s) {
        return String(s == null ? "" : s).replace(/[&<>"']/g, function (m) {
            return { "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[m];
        });
    }

    function rowHtml(d) {
        d = d || {};
        return '<div class="ded-row" data-id="' + (Number(d.DeductibleId) || 0) + '">' +
            '<div class="ded-col"><label>Deductible</label>' +
            '<input type="text" class="iar-input ded-name" maxlength="500" value="' + esc(d.Deductible) + '" /></div>' +
            '<div class="ded-col ded-col-value"><label>Deductible Value</label>' +
            '<textarea class="iar-textarea ded-value" rows="3">' + esc(d.DeductibleValue) + '</textarea></div>' +
            '<button type="button" class="ded-remove" title="Remove" aria-label="Remove deductible">&times;</button></div>';
    }

    function render(list) {
        rowsEl.innerHTML = (list || []).map(rowHtml).join("");
    }

    function read() {
        var out = [];
        var rows = rowsEl ? rowsEl.querySelectorAll(".ded-row") : [];
        Array.prototype.forEach.call(rows, function (r) {
            var name = (r.querySelector(".ded-name").value || "").trim();
            var val = (r.querySelector(".ded-value").value || "").trim();
            if (!name && !val) return;
            out.push({ DeductibleId: Number(r.getAttribute("data-id")) || 0, Deductible: name, DeductibleValue: val });
        });
        return out;
    }

    function applySaved(model) {
        if (dirty || !model) return;
        var saved = model.Deductibles || model.deductibles;
        if (Array.isArray(saved) && saved.length) {
            render(saved.map(function (x) {
                return {
                    DeductibleId: x.DeductibleId != null ? x.DeductibleId : (x.deductibleId || 0),
                    Deductible: x.Deductible != null ? x.Deductible : (x.deductible || ""),
                    DeductibleValue: x.DeductibleValue != null ? x.DeductibleValue : (x.deductibleValue || "")
                };
            }));
        }
    }

    // Keep hidden field (form post) and iarInitialModel (API save) in sync with the rows.
    function syncOut() {
        var list = read();
        var hidden = document.getElementById("DeductiblesJson");
        if (hidden) hidden.value = JSON.stringify(list);
        if (window.iarInitialModel && typeof window.iarInitialModel === "object") {
            window.iarInitialModel.Deductibles = list;
        }
        return list;
    }

    function isQuotationUrl(u) { return /\/api\/iar\/(quotations|premium-calc)/i.test(String(u || "")); }

    // Inject Deductibles into the JSON that the page posts/puts to /api/iar/quotations,
    // and pick saved deductibles out of the JSON the page loads.
    function patchNetwork() {
        if (window.fetch) {
            var origFetch = window.fetch;
            window.fetch = function (input, init) {
                var url = typeof input === "string" ? input : (input && input.url);
                var method = ((init && init.method) || (input && input.method) || "GET").toUpperCase();
                if (isQuotationUrl(url) && (method === "POST" || method === "PUT") && init && typeof init.body === "string") {
                    try {
                        var obj = JSON.parse(init.body);
                        if (obj && typeof obj === "object") { obj.Deductibles = read(); init = Object.assign({}, init, { body: JSON.stringify(obj) }); }
                    } catch (e) { /* not JSON - leave untouched */ }
                }
                var p = origFetch.call(this, input, init);
                if (isQuotationUrl(url) && method === "GET") {
                    p.then(function (res) { return res.clone().json(); }).then(applySaved).catch(function () { });
                }
                return p;
            };
        }
        if (window.XMLHttpRequest) {
            var oOpen = XMLHttpRequest.prototype.open, oSend = XMLHttpRequest.prototype.send;
            XMLHttpRequest.prototype.open = function (m, u) { this._ded = { m: String(m).toUpperCase(), u: u }; return oOpen.apply(this, arguments); };
            XMLHttpRequest.prototype.send = function (body) {
                var d = this._ded;
                if (d && isQuotationUrl(d.u)) {
                    if ((d.m === "POST" || d.m === "PUT") && typeof body === "string") {
                        try { var o = JSON.parse(body); if (o && typeof o === "object") { o.Deductibles = read(); body = JSON.stringify(o); } } catch (e) { }
                    } else if (d.m === "GET") {
                        this.addEventListener("load", function () { try { applySaved(JSON.parse(this.responseText)); } catch (e) { } });
                    }
                }
                return oSend.call(this, body);
            };
        }
    }

    function init() {
        rowsEl = document.getElementById("deductibleRows");
        bodyEl = document.getElementById("deductibleBody");
        iconEl = document.getElementById("deductibleToggleIcon");
        if (!rowsEl) return;

        render(DEFAULTS);
        applySaved(window.iarInitialModel);

        document.getElementById("deductibleHead").addEventListener("click", function () {
            var open = bodyEl.style.display !== "none";
            bodyEl.style.display = open ? "none" : "block";
            iconEl.innerHTML = open ? "+" : "&minus;";
        });
        document.getElementById("btnAddDeductible").addEventListener("click", function () {
            dirty = true;
            rowsEl.insertAdjacentHTML("beforeend", rowHtml({}));
            var last = rowsEl.lastElementChild.querySelector(".ded-name");
            if (last) last.focus();
        });
        rowsEl.addEventListener("click", function (e) {
            var btn = e.target.closest && e.target.closest(".ded-remove");
            if (!btn) return;
            dirty = true;
            btn.closest(".ded-row").remove();
        });
        rowsEl.addEventListener("input", function () { dirty = true; });

        // Form-post path + safety net on the save buttons (capture phase = runs first).
        var form = document.getElementById("iarQuotationForm");
        if (form) form.addEventListener("submit", syncOut, true);
        document.addEventListener("click", function (e) {
            if (e.target.closest && e.target.closest("#btnSaveQuotation, #btnUpdateQuotation, .btn-save")) syncOut();
        }, true);

        // Also pick up iarInitialModel if the bootstrap sets it later.
        var tries = 0, t = setInterval(function () {
            tries++;
            var m = window.iarInitialModel;
            if (m && (m.Deductibles || m.deductibles)) { applySaved(m); clearInterval(t); }
            else if (tries > 40) clearInterval(t);
        }, 300);

        window.getIarDeductibles = read;
    }

    patchNetwork();
    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", init);
    else init();
})();
