// =====================================================
// Crime Insurance - Master page (client-side logic)
// Same approach as PEEI: locations are kept in this page and saved TOGETHER with the quotation
// in one call: POST /api/crime/quotation/save.   No premium / rate / claim logic (not in the Crime RFQ).
// =====================================================
(function () {
    "use strict";
    var MAX_LOCATIONS = 25;
    var EXPIRY_MINUS_ONE_DAY = true;      // RFQ example: 4/12/2025 - 3/12/2026 (Expiry = Inception + 1 year - 1 day)
    var DEFAULT_TERRITORY = "Worldwide";
    var DEFAULT_BASIS = "per claims & in aggregate";
    // Business Description pre-filled on every new location (text from the Crime RFQ) - the user can still edit it
    var DEFAULT_BUSINESS = "All activities of the Insured now; in the past including their predecessors in business and prior activities which have ceased or have been disposed of to the extent the Insured retains a legal liability; and in the future; Principally including but not limited to Manufacturing, Distribution, Supply, sale & marketing of, and trade in Cement and related building material such as Ready Mix Concrete, clinker, lime, brick, stone etc.; exploitation of quarries; Co-processing of waste material (hazardous & non-hazardous) and associated services; and project engineering & other consultancy services offered";

    var byId = function (id) { return document.getElementById(id); };
    var esc = CRIME.esc;

    var locations = [];
    var cloneSourceId = 0;                                 // CLONE MODE: id of the quotation being copied (0 = normal new/edit mode)
    var tempId = 0;
    var nextTempId = function () { return --tempId; };

    function safe(fn) { try { return fn(); } catch (e) { console.error(e); } }
    var num = function (v) { var n = parseFloat(v); return isNaN(n) ? 0 : n; };
    var fmt = function (v) { return num(v).toLocaleString("en-IN", { minimumFractionDigits: 2, maximumFractionDigits: 2 }); };

    // ---------- init ----------
    async function initPage() {
        safe(function () { byId("year").textContent = new Date().getFullYear(); });
        safe(bindEvents);
        safe(buildLocationNo);
        safe(setDefaults);
        await loadListedEntities();
        await loadCoverageMaster();
        await loadQuotation();          // edit mode (?QuotationID=..&QuoteID=..)
        await loadLocations();
    }

    function bindEvents() {
        byId("btnSave").addEventListener("click", saveQuotation);
        byId("btnReset").addEventListener("click", resetAll);
        byId("btnGenerateSlip").addEventListener("click", generateSlip);
        byId("btnSaveLoc").addEventListener("click", saveLocation);
        byId("btnCancelLoc").addEventListener("click", function () { clearLocation(); });
        byId("btnAddRow").addEventListener("click", function () { addAnnexureRow(); });
        byId("btnPrevLoc").addEventListener("click", function () { stepLocation(-1); });
        byId("btnNextLoc").addEventListener("click", function () { stepLocation(1); });
        byId("toggleLoc").addEventListener("click", function () { byId("locPanel").classList.toggle("hidden"); });
        byId("btnMessageOk").addEventListener("click", function () { byId("messageModal").classList.add("hidden"); });
        byId("btnAddNote").addEventListener("click", function () { addNoteRow("", true); });

        // Client Information : Entity -> companies multi-select
        byId("listedEntity").addEventListener("change", function () { loadCompanyCodes(false); });
        byId("companyCode").addEventListener("change", syncCompanyDropdowns);
        byId("companyMsBox").addEventListener("click", function (e) {
            e.stopPropagation();
            if (e.target.classList.contains("ms-x")) return;
            byId("companyMsList").classList.toggle("hidden");
        });
        document.addEventListener("click", function (e) { if (!e.target.closest(".ms")) byId("companyMsList").classList.add("hidden"); });
        byId("locCompany").addEventListener("change", function () {
            if (byId("locCompany").value && !byId("locInsured").value.trim()) byId("locInsured").value = byId("locCompany").value;
        });

        document.querySelectorAll(".acc-head").forEach(function (h) {
            h.addEventListener("click", function () {
                var b = h.nextElementSibling; b.classList.toggle("hidden");
                h.querySelector(".plus").textContent = b.classList.contains("hidden") ? "+" : "\u2212";
            });
        });

        byId("policyFrom").addEventListener("change", onFromChange);
        byId("policyFrom").addEventListener("input", onFromChange);
        byId("policyTo").addEventListener("change", onToChange);
        ["locLoi", "locBasis"].forEach(function (id) { byId(id).addEventListener("input", updateLoiPreview); });

        // red border goes away as soon as the user types / selects
        ["input", "change"].forEach(function (ev) {
            document.addEventListener(ev, function (e) { if (e.target.classList) e.target.classList.remove("field-error"); });
        });
        // decimal filter (digits + one ".", max 2 decimals) - capture phase so totals see the cleaned value
        document.addEventListener("input", function (e) {
            var t = e.target; if (!t.classList || !t.classList.contains("dec-input")) return;
            var v = t.value.replace(/[^0-9.]/g, ""), i = v.indexOf(".");
            if (i >= 0) v = v.slice(0, i + 1) + v.slice(i + 1).replace(/\./g, "").slice(0, 2);
            if (v !== t.value) t.value = v;
        }, true);
    }

    // ---------- dates ----------
    function addYearMinusDay(iso) {
        var p = iso.split("-").map(Number), y = p[0], m = p[1], d = p[2];
        var dim = new Date(y + 1, m, 0).getDate();
        var t = new Date(y + 1, m - 1, Math.min(d, dim));
        if (EXPIRY_MINUS_ONE_DAY) t.setDate(t.getDate() - 1);
        return t.getFullYear() + "-" + String(t.getMonth() + 1).padStart(2, "0") + "-" + String(t.getDate()).padStart(2, "0");
    }
    function onFromChange() {
        var s = byId("policyFrom").value;
        if (s && Number(s.slice(0, 4)) >= 1900) byId("policyTo").value = addYearMinusDay(s);
    }
    function onToChange() {
        var s = byId("policyFrom").value, e = byId("policyTo").value;
        if (s && e && e < s) showMessage("Policy Period 'To' date cannot be before 'From' date.", false);
    }
    function toDateInput(v) {
        if (!v) return "";
        var s = String(v).trim(), m = s.match(/^(\d{1,2})[\/-](\d{1,2})[\/-](\d{4})/);
        return m ? m[3] + "-" + m[2].padStart(2, "0") + "-" + m[1].padStart(2, "0") : s.substring(0, 10);
    }

    function setDefaults() {
        byId("policyType").value = "Crime Insurance";
        byId("policyFrom").value = ""; byId("policyTo").value = "";
        byId("notesList").innerHTML = ""; addNoteRow("");
        clearLocation();
    }

    // ---------- Client Information : Entity + Company code / Company Name ----------
    var lastEntityName = "";

    async function loadListedEntities() {
        var dd = byId("listedEntity");
        try {
            var d = await CRIME.get("/listed-entities");
            dd.innerHTML = '<option value="">-- Select Entity --</option>' +
                d.map(function (x) { return '<option value="' + Number(x.id) + '">' + esc(x.listedEntity) + "</option>"; }).join("");
        } catch (e) { showMessage("Entities could not be loaded: " + e.message, false); }
    }

    // Runs when the Entity is changed (and in edit mode): fills the company list of the entity
    async function loadCompanyCodes(keepInsured) {
        var id = byId("listedEntity").value, t = byId("listedEntity").selectedOptions[0];
        var entityName = id && t ? t.textContent : "";
        // Insured Name follows the Entity unless the user already typed something else
        if (!keepInsured) {
            var cur = byId("insuredName").value.trim();
            if (!cur || cur === lastEntityName) byId("insuredName").value = entityName;
        }
        lastEntityName = entityName;

        byId("companyCode").innerHTML = "";
        if (id) {
            try {
                var d = await CRIME.get("/company-codes?entityId=" + Number(id));
                byId("companyCode").innerHTML = d.map(function (x) {
                    var code = x.id, name = x.companyName || code;
                    return '<option value="' + esc(code) + '">' + esc(name) + (String(code) !== String(name) ? " (" + esc(code) + ")" : "") + "</option>";
                }).join("");
                if (!d.length) showMessage("No companies found for the selected entity.", false);
            } catch (e) { showMessage(e.message, false); }
        }
        buildMulti(); syncCompanyDropdowns();
    }

    function buildMulti() {
        var sel = byId("companyCode"), list = byId("companyMsList"), box = byId("companyMsBox");
        list.innerHTML = [...sel.options].map(function (o, i) {
            return '<label class="ms-item"><input type="checkbox" data-i="' + i + '"' + (o.selected ? " checked" : "") + "> " + esc(o.textContent) + "</label>";
        }).join("") || '<div class="empty">Select an entity first</div>';

        var upd = function () {
            var chosen = [...sel.options].filter(function (o) { return o.selected; });
            box.classList.toggle("has-companies", chosen.length > 0);
            box.innerHTML = chosen.length
                ? chosen.map(function (o) { return '<span class="ms-chip" title="' + esc(o.textContent) + '"><b class="ms-x" data-i="' + o.index + '">&times;</b><span class="ms-chip-text">' + esc(o.textContent) + "</span></span>"; }).join("")
                : '<span class="ms-ph">Select or type a Company Code / Name</span>';
        };
        list.querySelectorAll("input").forEach(function (c) {
            c.addEventListener("change", function () { sel.options[c.dataset.i].selected = c.checked; upd(); syncCompanyDropdowns(); });
        });
        box.onclick = function (e) {
            var x = e.target.closest(".ms-x");
            if (!x) return;
            sel.options[x.dataset.i].selected = false;
            var cb = list.querySelector('input[data-i="' + x.dataset.i + '"]'); if (cb) cb.checked = false;
            upd(); syncCompanyDropdowns();
        };
        upd();
    }

    // Location "Company Name" lists ONLY the companies ticked above (code suffix removed) - same as PEEI
    var stripCode = function (t) { return String(t || "").replace(/\s*\([^)]*\)\s*$/, "").trim(); };
    function selectedCompanyNames() {
        var names = [...byId("companyCode").selectedOptions].map(function (o) { return stripCode(o.textContent); }).filter(Boolean);
        return [...new Set(names)];
    }
    function syncCompanyDropdowns() {
        var names = selectedCompanyNames(), el = byId("locCompany"), cur = el.value;
        el.innerHTML = '<option value="">Select</option>' + names.map(function (t) { return '<option value="' + esc(t) + '">' + esc(t) + "</option>"; }).join("");
        el.value = names.indexOf(cur) >= 0 ? cur : "";
    }
    function setCompanyValue(value) {          // select a company even if it is no longer ticked (edit of an old row)
        var el = byId("locCompany"); value = value || "";
        if (value && ![...el.options].some(function (o) { return o.value === value; }))
            el.insertAdjacentHTML("beforeend", '<option value="' + esc(value) + '">' + esc(value) + "</option>");
        el.value = value;
    }

    // ---------- coverage (from Crime_Coverage_Master) - same table as the PEEI "Clauses" ----------
    async function loadCoverageMaster() {
        try {
            var d = await CRIME.get("/coverage-master");
            if (d.length) byId("coverageRows").innerHTML = d.map(function (c) {
                return '<tr data-id="' + Number(c.id) + '" data-parent="' + Number(c.parentId || 0) + '"><td><input type="checkbox" class="cov-chk"></td><td class="cov-text">' + esc(c.name) + "</td></tr>";
            }).join("");
        } catch (e) { showMessage("Coverage could not be loaded: " + e.message, false); }
    }
    function coverageRows() { return [...byId("coverageRows").querySelectorAll("tr[data-id]")]; }
    function collectCoverage() {
        return coverageRows().filter(function (r) { return r.querySelector(".cov-chk").checked; }).map(function (r, i) {
            return { coverageId: Number(r.dataset.id) || null, parentId: Number(r.dataset.parent) || null, text: r.querySelector(".cov-text").textContent.trim(), sortOrder: i + 1 };
        });
    }
    function applyCoverage(lines) {          // edit mode : tick the saved coverage
        var ids = new Set((lines || []).map(function (l) { return Number(l.coverageId); }).filter(Boolean));
        coverageRows().forEach(function (r) { r.querySelector(".cov-chk").checked = ids.has(Number(r.dataset.id)); });
    }

    // ---------- notes (quotation level) ----------
    function addNoteRow(text, focus) {
        var d = document.createElement("div"); d.className = "list-row sc-row";
        d.innerHTML = '<textarea class="note-in" rows="2" placeholder="Enter note...">' + esc(text || "") + '</textarea><button type="button" class="btn red small" title="Remove">&times;</button>';
        d.querySelector("button").addEventListener("click", function () {
            d.remove(); if (!byId("notesList").children.length) addNoteRow("");
        });
        byId("notesList").appendChild(d);
        if (focus) d.querySelector("textarea").focus();
    }
    var getNotes = function () { return [...document.querySelectorAll(".note-in")].map(function (i) { return i.value.trim(); }).filter(Boolean); };

    // ---------- edit mode ----------
    // CLONE MODE (?clone=1): the existing quotation is loaded into the form but kept as a NEW record
    // (quotationId = 0, quoteId = 0, temp location ids), so "Save Quotation" inserts a new quotation.
    function isCloneMode() {
        var c = String(CRIME.param("clone") || "").toLowerCase();
        return c === "1" || c === "true";
    }
    // after a cloned quotation is saved, point the address bar to the NEW quotation (a refresh must not clone again)
    function setUrlToSavedQuotation(id, quoteId) {
        var u = new URL(window.location.href);
        Array.from(u.searchParams.keys()).forEach(function (k) { if (["clone", "quotationid", "quoteid"].indexOf(k.toLowerCase()) >= 0) u.searchParams.delete(k); });
        u.searchParams.set("QuotationID", id);
        if (quoteId) u.searchParams.set("QuoteID", quoteId);
        window.history.replaceState(null, "", u);
    }
    async function loadQuotation() {
        var qid = parseInt(CRIME.param("QuotationID"), 10) || 0;
        if (!qid) return;
        try {
            var q = await CRIME.get("/quotation?quotationId=" + qid, true);
            if (isCloneMode()) {                           // CLONE = INSERT mode
                cloneSourceId = qid;
                byId("quotationId").value = 0;
                byId("quoteId").value = 0;
                byId("btnSave").textContent = "Save Quotation";
            } else {
                byId("quotationId").value = q.id;
                byId("quoteId").value = q.quoteId || CRIME.param("QuoteID") || 0;
                byId("btnSave").textContent = "Update Quotation";
            }
            // 1. client information
            byId("listedEntity").value = String(q.listedEntityId || "");
            await loadCompanyCodes(true);                              // company list of the entity
            var codes = new Set((q.companyCodes || []).map(String));
            [...byId("companyCode").options].forEach(function (o) { o.selected = codes.has(o.value); });
            buildMulti(); syncCompanyDropdowns();
            // 2. policy details
            byId("insuredName").value = q.insuredName || "";
            if (q.policyType) byId("policyType").value = q.policyType;
            byId("policyFrom").value = toDateInput(q.policyFrom);
            byId("policyTo").value = toDateInput(q.policyTo);
            applyCoverage(q.coverage);
            byId("notesList").innerHTML = "";
            (q.notes && q.notes.length ? q.notes : [""]).forEach(function (t) { addNoteRow(t); });
            if (isCloneMode()) {
                showMessage("Clone mode: values are copied from the existing quotation. Click Save Quotation to create a NEW quotation; the original will not be changed.", true);
                clearTimeout(window._msgTimer);            // keep the green line visible until the next action
            }
        } catch (e) { showMessage("Quotation could not be loaded: " + e.message, false); }
    }

    // ---------- save quotation ----------
    function requireField(id, msg) {
        var el = byId(id), empty = !String(el.value == null ? "" : el.value).trim();
        el.classList.toggle("field-error", empty);
        if (empty) { el.focus(); showMessage(msg, false); }
        return !empty;
    }
    function quotationPayload() {
        return {
            id: Number(byId("quotationId").value), quoteId: Number(byId("quoteId").value),
            listedEntityId: Number(byId("listedEntity").value) || 0,
            companyCodes: [...byId("companyCode").selectedOptions].map(function (o) { return o.value; }),
            insuredName: byId("insuredName").value.trim(), policyType: byId("policyType").value.trim(),
            policyFrom: byId("policyFrom").value, policyTo: byId("policyTo").value,
            coverage: collectCoverage(), notes: getNotes(), locations: locations
        };
    }
    async function saveQuotation() {
        if (!requireField("listedEntity", "Entity is mandatory.")) return;
        if (![...byId("companyCode").selectedOptions].length) return showMessage("Select at least one Company Code.", false);
        if (!requireField("insuredName", "Insured Name is mandatory.")) return;
        if (!requireField("policyType", "Policy Type is mandatory.")) return;
        if (!requireField("policyFrom", "Policy Period 'From' date is mandatory.")) return;
        if (!requireField("policyTo", "Policy Period 'To' date is mandatory.")) return;
        var p = quotationPayload();
        if (p.policyTo < p.policyFrom) return showMessage("Policy Period 'To' date cannot be before 'From' date.", false);
        if (!p.coverage.length) return showMessage("Select at least one Coverage.", false);
        if (!locations.length) return showMessage("Add at least one location before saving.", false);
        var wasClone = cloneSourceId > 0 && !p.id;           // this save creates the cloned quotation
        try {
            var r = await CRIME.post("/quotation/save", p);
            byId("quotationId").value = r.id != null ? r.id : p.id;
            if (r.quoteId) byId("quoteId").value = r.quoteId;
            byId("btnSave").textContent = "Update Quotation";
            if (wasClone) {                                  // the clone is now a normal quotation
                cloneSourceId = 0;
                setUrlToSavedQuotation(byId("quotationId").value, byId("quoteId").value);
            }
            showMessage((r.message || "Quotation saved successfully.") + (r.quoteNumber ? " Quote Number: " + r.quoteNumber + "." : ""), true);
            await loadLocations();                       // show what is really stored (DB ids)
        } catch (e) { showMessage(e.message, false); }
    }
    async function generateSlip() {
        var id = Number(byId("quotationId").value);
        if (!id) return showMessage("Please save the quotation first.", false);
        try {
            var r = await CRIME.post("/quotation/slip", { id: id });
            if (r.url) { window.location.href = r.url; return; }
            showMessage(r.message || "Done.", true);
        } catch (e) { showMessage(e.message, false); }
    }

    // ---------- locations ----------
    function buildLocationNo() {
        byId("locationNo").innerHTML = Array.from({ length: MAX_LOCATIONS }, function (_, i) { return '<option value="' + (i + 1) + '">Location ' + (i + 1) + "</option>"; }).join("");
    }
    function nextLocationNo() {
        var used = new Set(locations.map(function (l) { return Number(l.locationNo); }));
        for (var i = 1; i <= MAX_LOCATIONS; i++) if (!used.has(i)) return i;
        return MAX_LOCATIONS;
    }
    // "LOI :INR 25 Cr per claims & in aggregate"  (display text only - no calculation)
    function loiText(amount, basis) {
        var a = num(amount); if (!a) return "";
        var amt = a >= 10000000 ? (Math.round(a / 10000000 * 100) / 100) + " Cr" : a.toLocaleString("en-IN");
        return ("LOI :INR " + amt + " " + (basis || "")).trim();
    }
    function updateLoiPreview() { byId("loiPreview").textContent = loiText(byId("locLoi").value, byId("locBasis").value.trim()); }

    function addAnnexureRow(r) {
        r = r || {};
        var tr = document.createElement("tr");
        tr.innerHTML = '<td class="a-sr"></td>' +
            '<td><input class="a-desc" autocomplete="off" value="' + esc(r.description) + '"></td>' +
            '<td><input class="a-rem" autocomplete="off" value="' + esc(r.remarks) + '"></td>' +
            '<td><button class="btn danger small" type="button">&times;</button></td>';
        tr.querySelector("button").addEventListener("click", function () { tr.remove(); numberAnnexure(); });
        byId("annexureRows").appendChild(tr);
        numberAnnexure();
    }
    function numberAnnexure() { [...byId("annexureRows").rows].forEach(function (tr, i) { tr.querySelector(".a-sr").textContent = i + 1; }); }
    function annexRows() {
        return [...byId("annexureRows").rows].map(function (tr) {
            return { description: tr.querySelector(".a-desc").value.trim(), remarks: tr.querySelector(".a-rem").value.trim() };
        }).filter(function (r) { return r.description || r.remarks; });
    }

    async function loadLocations() {
        var qid = Number(byId("quotationId").value);
        var srcId = qid > 0 ? qid : cloneSourceId;          // clone: read the SOURCE quotation's locations
        if (srcId > 0) {
            try {
                locations = await CRIME.get("/locations?quotationId=" + srcId);
                if (qid <= 0) {                              // clone: detach every row from the source record (new temp ids)
                    locations = locations.map(function (l) {
                        var c = Object.assign({}, l);
                        delete c.quotationId;
                        c.id = nextTempId();
                        c.annexure = (l.annexure || []).map(function (a) { var r = Object.assign({}, a); delete r.id; delete r.locationId; delete r.quotationId; return r; });
                        return c;
                    });
                }
            }
            catch (e) { showMessage(e.message, false); }
        }
        renderLocations();
    }
    function renderLocations() {
        byId("locGridCount").textContent = locations.length + " Locations";
        byId("locCount").textContent = locations.length + " of " + MAX_LOCATIONS;
        if (!Number(byId("locationId").value)) byId("locationNo").value = nextLocationNo();
        byId("locationBody").innerHTML = locations.length ? locations.map(function (l) {
            var an = l.annexure || [];
            return "<tr><td>" + esc(l.locationNo) + "</td><td>" + esc(l.companyName) + "</td><td>" + esc(l.insuredName) + "</td>" +
                '<td class="entity-name-cell" title="' + esc(l.businessDescription) + '">' + esc(l.businessDescription) + "</td>" +
                '<td class="entity-name-cell" title="' + esc(l.address) + '">' + esc(l.address) + "</td>" +
                "<td>" + esc(l.territory) + "</td>" +
                '<td title="' + esc(l.limitText || loiText(l.limitOfIndemnity, l.limitBasis)) + '">' + esc(l.limitText || loiText(l.limitOfIndemnity, l.limitBasis)) + "</td>" +
                "<td>" + an.length + '</td><td><div class="action-links">' +
                '<button class="btn secondary small" onclick="editLocation(' + Number(l.id) + ')">Edit</button>' +
                '<button class="btn danger small" onclick="deleteLocation(' + Number(l.id) + ')">Delete</button></div></td></tr>';
        }).join("") : '<tr><td colspan="9" class="empty">No locations added yet.</td></tr>';
    }

    // Adds / updates the location in this page only. It is stored when "Save Quotation" is clicked.
    function saveLocation() {
        if (!requireField("locCompany", "Company Name is mandatory.")) return;
        if (!requireField("locInsured", "Insured Name is mandatory.")) return;
        if (!requireField("locTerritory", "Territory is mandatory.")) return;
        if (!requireField("locBusiness", "Business Description is mandatory.")) return;
        if (!requireField("locAddress", "Address is mandatory.")) return;
        if (!requireField("locLoi", "Limit of Indemnity is mandatory.")) return;
        if (num(byId("locLoi").value) <= 0) { byId("locLoi").classList.add("field-error"); byId("locLoi").focus(); return showMessage("Limit of Indemnity must be greater than zero.", false); }

        var basis = byId("locBasis").value.trim();
        var p = {
            id: Number(byId("locationId").value), locationNo: String(byId("locationNo").value),
            companyName: byId("locCompany").value,
            insuredName: byId("locInsured").value.trim(), businessDescription: byId("locBusiness").value.trim(),
            address: byId("locAddress").value.trim(), territory: byId("locTerritory").value.trim(),
            limitOfIndemnity: num(byId("locLoi").value), limitBasis: basis, limitText: loiText(byId("locLoi").value, basis),
            note: byId("locNote").value.trim(), annexure: annexRows()
        };
        if (!p.id && locations.length >= MAX_LOCATIONS) return showMessage("Maximum " + MAX_LOCATIONS + " locations allowed.", false);
        if (locations.some(function (x) { return Number(x.id) !== p.id && String(x.locationNo) === p.locationNo; }))
            return showMessage("Location No. " + p.locationNo + " already exists.", false);

        if (p.id) locations = locations.map(function (x) { return Number(x.id) === p.id ? Object.assign({}, x, p) : x; });
        else { p.id = nextTempId(); locations.push(p); }
        locations.sort(function (a, b) { return Number(a.locationNo) - Number(b.locationNo); });

        showMessage("Location added. Click Save Quotation to store it.", true);
        clearLocation();
    }
    function editLocation(id) {
        var l = locations.find(function (x) { return Number(x.id) === id; }); if (!l) return;
        byId("locationId").value = l.id; byId("locationNo").value = l.locationNo; setCompanyValue(l.companyName);
        byId("locInsured").value = l.insuredName || ""; byId("locTerritory").value = l.territory || "";
        byId("locBusiness").value = l.businessDescription || ""; byId("locAddress").value = l.address || "";
        byId("locLoi").value = l.limitOfIndemnity ? String(l.limitOfIndemnity) : ""; byId("locBasis").value = l.limitBasis || "";
        byId("locNote").value = l.note || "";
        byId("annexureRows").innerHTML = ""; (l.annexure && l.annexure.length ? l.annexure : [{}]).forEach(addAnnexureRow);
        updateLoiPreview();
        byId("btnSaveLoc").textContent = "Update Location";
        byId("locPanel").classList.remove("hidden");
        window.scrollTo({ top: 0, behavior: "smooth" });
    }
    function deleteLocation(id) {
        if (!confirm("Delete this location?")) return;
        locations = locations.filter(function (x) { return Number(x.id) !== id; });
        if (Number(byId("locationId").value) === id) clearLocation(); else renderLocations();
    }
    function stepLocation(dir) {
        if (!locations.length) return;
        var cur = locations.findIndex(function (l) { return Number(l.id) === Number(byId("locationId").value); });
        var next = Math.min(Math.max((cur < 0 ? (dir > 0 ? -1 : locations.length) : cur) + dir, 0), locations.length - 1);
        editLocation(Number(locations[next].id));
    }
    function clearLocation() {
        byId("locationId").value = 0;
        byId("locCompany").value = "";
        byId("locInsured").value = ""; byId("locBusiness").value = DEFAULT_BUSINESS; byId("locAddress").value = "";
        byId("locLoi").value = ""; byId("locNote").value = "";
        byId("locTerritory").value = DEFAULT_TERRITORY; byId("locBasis").value = DEFAULT_BASIS;
        ["locCompany", "locInsured", "locTerritory", "locBusiness", "locAddress", "locLoi"].forEach(function (id) { byId(id).classList.remove("field-error"); });
        byId("annexureRows").innerHTML = ""; addAnnexureRow();
        byId("btnSaveLoc").textContent = "Save Location";
        updateLoiPreview();
        renderLocations();
    }

    // ---------- reset ----------
    function resetAll() {
        byId("quotationId").value = 0; byId("quoteId").value = 0; cloneSourceId = 0;
        byId("insuredName").value = ""; lastEntityName = "";
        byId("listedEntity").value = ""; byId("companyCode").innerHTML = ""; buildMulti(); syncCompanyDropdowns();
        byId("btnSave").textContent = "Save Quotation";
        coverageRows().forEach(function (r) { r.querySelector(".cov-chk").checked = false; });   // nothing is ticked by default
        locations = [];
        setDefaults(); hideMessage();
    }

    // ---------- messages ----------
    function showMessage(m, ok) {
        var el = byId("message"); el.textContent = m; el.className = "message " + (ok ? "success" : "error");
        window.scrollTo({ top: 0, behavior: "smooth" });
        clearTimeout(window._msgTimer); window._msgTimer = setTimeout(hideMessage, 4000);
    }
    function hideMessage() { byId("message").className = "message hidden"; }

    window.addEventListener("error", function (e) {
        var m = byId("message"); if (!m) return;
        m.textContent = "Script error: " + (e.message || "unknown") + (e.lineno ? " (line " + e.lineno + ")" : "");
        m.className = "message error";
    });

    // inline onclick handlers need these on window
    Reflect.set(window, "editLocation", editLocation); Reflect.set(window, "deleteLocation", deleteLocation);

    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", initPage); else initPage();
})();