// Product registry: every product has an isolated renderer module.
// Add a product by creating js/products/<code>.js and registering it here.

// The IAR, PEEI, SAT and MARINE products share the #rfqView page. This switches its product-specific labels.
// options.annexureLabel : name of the annexure tab (default "Annexure 1")
// options.hideSections  : section headings (and their table) this product does not use, e.g. ["ADD-ON COVERS"]
function setRfqViewLabels(code, title, options = {}) {
    const view = document.getElementById("rfqView");
    if (!view) return;
    const annexureLabel = options.annexureLabel || "Annexure 1";
    const hideSections = (options.hideSections || []).map(x => x.toUpperCase());

    const h1 = view.querySelector(".page-heading h1");
    if (h1) h1.textContent = `RFQ Details – ${title}`;

    const tabNames = [`1. RFQ-${code}`, `2. ${code} ${annexureLabel}`, `3. ${code} Claim exp.`];
    const tabs = view.querySelectorAll(".tabs .tab");
    tabs.forEach((tab, i) => {
        if (tabNames[i]) tab.textContent = tabNames[i];
        tab.classList.toggle("active", i === 0);
    });
    view.querySelectorAll(".tab-panel").forEach((panel, i) => {
        panel.classList.toggle("active", i === 0);
    });

    const annexureTitle = view.querySelector("#annexure .section-title");
    if (annexureTitle) annexureTitle.textContent = `${code} ${annexureLabel.toUpperCase()} - Location Wise Sum Insured`;

    // Show every section again, then hide the ones this product does not use.
    ["ADD-ON COVERS", "SPECIAL CONDITIONS"].forEach(name => {
        view.querySelectorAll(".section-title").forEach(heading => {
            if (heading.textContent.trim().toUpperCase() !== name) return;
            const hide = hideSections.includes(name);
            heading.style.display = hide ? "none" : "";
            const body = heading.nextElementSibling;
            if (body) body.style.display = hide ? "none" : "";
        });
    });
}

// ---------------------------------------------------------------------------
// EMBEDDED_MARINE - the MARINE RFQ view is part of this file, so the portal works even when a separate
// js/products/marine/marine.js is not deployed. If that file is loaded too, it simply takes precedence.
// ---------------------------------------------------------------------------
(function () {
    if (window.ProductMarine) return;

    window.ProductMarine = {
        async render(record, quotation, allClauses) {
            this.currentRecord = record;
            const U = PortalUtils;

            // Missing data never stops the page: every field simply shows blank.
            quotation = quotation || {};
            const asObject = v => (v && typeof v === "object" && !Array.isArray(v)) ? v : {};
            const asArray = v => Array.isArray(v) ? v : [];

            const header = asObject(quotation.header);
            const details = asObject(quotation.details);
            const locations = asArray(quotation.locations);
            const claims = asArray(quotation.claims);
            const conditions = asArray(quotation.specialConditions);
            const freeform = asArray(quotation.freeformSpecialConditions);

            // ---------- helpers ----------
            const getValue = (obj, ...keys) => {
                if (!obj || typeof obj !== "object") return null;
                for (const candidate of keys) {
                    const key = Object.keys(obj).find(k => k.toLowerCase() === candidate.toLowerCase());
                    if (key && obj[key] !== null && obj[key] !== undefined) return obj[key];
                }
                return null;
            };
            const text = (value) => {
                if (value === null || value === undefined || String(value).trim() === "") return "-";
                return String(value);
            };
            // escaped text that keeps line breaks
            const multi = (value) => U.esc(text(value)).replace(/\r?\n/g, "<br>");
            const isTrue = (v) => v === true || String(v).toLowerCase() === "true" || v === 1 || v === "1";
            const money = (value) => {
                const n = Number(value);
                return Number.isFinite(n)
                    ? new Intl.NumberFormat("en-IN", { maximumFractionDigits: 0 }).format(n)
                    : "-";
            };
            const formatDate = (value) => {
                if (!value) return "";
                const d = new Date(value);
                return Number.isNaN(d.getTime())
                    ? String(value)
                    : new Intl.DateTimeFormat("en-IN", { day: "2-digit", month: "short", year: "numeric" }).format(d);
            };
            const joinTextAndOther = (a, b) => (!a ? (b || "") : !b ? a : `${a} - ${b}`);

            const startDate = getValue(details, "Marine_policy_period");
            const endDate = getValue(details, "Marine_policy_period_too");
            let policyPeriod = "";
            if (startDate) {
                const end = new Date(endDate);
                policyPeriod = (!endDate || (!Number.isNaN(end.getTime()) && end <= new Date("1800-01-01")))
                    ? `${formatDate(startDate)} to Till the end of transit`
                    : `${formatDate(startDate)} to ${formatDate(endDate)} (Both Days Inclusive)`;
            }

            const quoteNumber = String(getValue(header, "Marine_QuoteNumber") || record.quoteNumber || "").trim();
            const insuredName = String(getValue(header, "Marine_InsuredName") || record.customer || "").trim();

            // Header strip (RFQ No / Customer / Policy Period)
            const setText = (id, value) => {
                const el = document.getElementById(id);
                if (el) el.textContent = value;
            };
            setText("rfqNo", quoteNumber || "-");
            setText("customerName", insuredName || "-");
            setText("iarPolicyPeriod", policyPeriod || record.period || "-");

            // Response items collected for the common response API.
            this.responseItems = [];

            // ---------- 1. RFQ-MARINE details ----------
            // (broker-side information - e-mail, selected insurer, quoted premium - is not shown to insurers)
            const policyType = getValue(details, "Marine_Type_of_policy");
            const additional = String(getValue(details, "Additional_Insured") || "")
                .split("|").map(x => x.trim()).filter(Boolean).join(", ");

            const rows = [
                ["Quote Number", quoteNumber],
                ["Insured Name", insuredName],
                ["Address", getValue(header, "Marine_Address")],
                ["Additional Insured", additional],
                ["Policy Period", policyPeriod],
                ["Type of Policy", policyType]
            ];
            if (String(policyType || "").toLowerCase() === "sales turn over policy" &&
                getValue(details, "Marine_STOPApply")) {
                rows.push(["STOP Applicability", getValue(details, "Marine_STOPApply")]);
            }
            rows.push(["Sum Insured", money(getValue(details, "Marine_Total_Sum_Insured", "Marine_Amount"))]);

            rows.push(
                ["Subject Matters", getValue(details, "Marine_Description_of_Commodity")],
                ["Conveyance", joinTextAndOther(
                    getValue(details, "Marine_Conveyance"), getValue(details, "Marine_Conveyance_Other"))]
            );
            if (isTrue(getValue(details, "Chk_Purchase"))) {
                rows.push(["Inland (Purchase)", getValue(details, "Domestic_Purchase")]);
            }
            rows.push(
                ["Exports", getValue(details, "Exports")],
                ["Imports", getValue(details, "Imports")]
            );
            if (isTrue(getValue(details, "Chk_Cif"))) {
                rows.push(["CIF Import", getValue(details, "CIF_Import")]);
            }
            rows.push(
                ["Stock Transfer", getValue(details, "Stock_Transfer")],
                ["Carrier", getValue(details, "Carrier_Info")],
                ["Packing", joinTextAndOther(
                    getValue(details, "Marine_Details_of_Packing"), getValue(details, "Marine_Details_of_Paking_Other"))]
            );

            const deductible = ["Excess", "Marine_Duty1", "Marine_Duty"]
                .map(k => getValue(details, k))
                .find(v => v !== null && String(v).trim() !== "")
                ?? getValue(header, "Marine_Duty");
            rows.push(["Deductible(s)", deductible]);

            document.getElementById("iarRows").innerHTML =
                rows.map((x, i) => `
                    <tr>
                        <td class="num">${i + 1}</td>
                        <td class="particular">${U.esc(x[0])}</td>
                        <td>${multi(x[1])}</td>
                    </tr>
                `).join("");

            // Marine has no add-on covers (their section is hidden by registry.js)
            document.getElementById("iarAddonsRows").innerHTML = "";

            // ---------- 2. Clauses (Marine_Clauses is a CSV of clause ids) ----------
            const selectedIds = String(getValue(details, "Marine_Clauses") || "")
                .split(",").map(x => x.trim()).filter(Boolean);
            const clauses = (Array.isArray(allClauses) ? allClauses : [])
                .filter(c => selectedIds.includes(String(getValue(c, "id"))))
                .map(c => String(getValue(c, "itemText") || ""));

            this.responseItems.push(...clauses.map((clause, i) => ({
                inputName: "marineClause",
                index: i,
                sectionCode: "MARINE_CLAUSE",
                itemKey: `CLAUSE_${i + 1}`,
                itemDescription: clause
            })));

            document.getElementById("iarClausesRows").innerHTML =
                clauses.map((clause, i) => `
                    <tr>
                        <td class="num">${i + 1}</td>
                        <td>${multi(clause)}</td>
                        ${U.responseCells("marineClause", i)}
                    </tr>
                `).join("") ||
                `<tr><td colspan="4">No Clauses available.</td></tr>`;

            // ---------- 3. Special requirements / conditions ----------
            const specials = [];
            conditions.forEach(c => {
                const condition = getValue(c, "Condition");
                if (!condition) return;
                const requirement = getValue(c, "Special_Requirements");
                specials.push(requirement && String(requirement).trim() !== String(condition).trim()
                    ? `${condition} - ${requirement}`
                    : String(condition));
            });
            freeform.forEach(c => {
                const name = getValue(c, "condition");
                const value = getValue(c, "value");
                const line = value ? `${name}: ${value}` : name;
                if (line) specials.push(String(line));
            });
            const specialList = [...new Set(specials)];

            this.responseItems.push(...specialList.map((line, i) => ({
                inputName: "marineSpecial",
                index: i,
                sectionCode: "MARINE_SPECIAL_CONDITION",
                itemKey: `SPECIAL_${i + 1}`,
                itemDescription: line
            })));

            document.getElementById("iarSpecialConditions").innerHTML =
                specialList.map((line, i) => `
                    <tr>
                        <td>${multi(line)}</td>
                        ${U.responseCells("marineSpecial", i)}
                    </tr>
                `).join("") ||
                `<tr><td colspan="3">No Special Conditions available.</td></tr>`;

            // ---------- 4. Notes ----------
            const notes = String(getValue(header, "Marine_Notes") || "")
                .split(/\r?\n/).map(x => x.trim()).filter(Boolean);
            document.getElementById("iarNotes").innerHTML =
                notes.length ? notes.map(n => `<div>${U.esc(n)}</div>`).join("") : "-";

            // ---------- 5. Annexure - Location Wise Sum Insured ----------
            document.getElementById("annexureTable").querySelector("thead").innerHTML = `
                <tr>
                    <th>Sr. No.</th>
                    <th>Company Name</th>
                    <th>Insured Name</th>
                    <th>Address</th>
                    <th>Import (&#8377;)</th>
                    <th>Domestic (&#8377;)</th>
                    <th>Export Sales (&#8377;)</th>
                    <th>Domestic Sales (&#8377;)</th>
                    <th>Total (&#8377;)</th>
                </tr>
            `;

            const totals = [0, 0, 0, 0, 0];
            const annexureHtml = locations.map((loc, i) => {
                const amounts = [
                    Number(getValue(loc, "Marine_Import")) || 0,
                    Number(getValue(loc, "Marine_Domestic")) || 0,
                    Number(getValue(loc, "Marine_Exports_sales")) || 0,
                    Number(getValue(loc, "Marine_Domestic_sales")) || 0
                ];
                amounts.push(amounts.reduce((a, b) => a + b, 0));
                amounts.forEach((a, k) => { totals[k] += a; });
                return `
                    <tr>
                        <td>${i + 1}</td>
                        <td>${U.esc(text(getValue(loc, "Marine_Company_Name")))}</td>
                        <td>${U.esc(text(getValue(loc, "Marine_Insured_Name")))}</td>
                        <td>${U.esc(text(getValue(loc, "Address")))}</td>
                        ${amounts.map(a => `<td>${money(a)}</td>`).join("")}
                    </tr>`;
            }).join("");

            document.getElementById("annexureRows").innerHTML = locations.length
                ? annexureHtml + `
                    <tr>
                        <td colspan="4"><strong>TOTAL</strong></td>
                        ${totals.map(t => `<td><strong>${money(t)}</strong></td>`).join("")}
                    </tr>`
                : `<tr><td colspan="9">No insured locations are recorded for this quotation.</td></tr>`;

            // ---------- 6. Premium Summary (same layout as PEEI) ----------
            this.renderPremiumSummary(details, locations);

            // ---------- 7. Claims experience ----------
            const groups = new Map();
            claims.forEach(claim => {
                const company = String(getValue(claim, "Company_Name") || "Unknown company");
                if (!groups.has(company)) groups.set(company, []);
                groups.get(company).push(claim);
            });

            const claimCard = (title, rowsOfCard) => {
                const body = rowsOfCard.map(r => {
                    const ratio = r.premium > 0 ? r.incurred / r.premium * 100 : 0;
                    return `
                        <tr${r.isTotal ? ' style="font-weight:700"' : ""}>
                            <td>${U.esc(text(r.year))}</td>
                            <td>${money(r.premium)}</td>
                            <td>${money(r.incurred)}</td>
                            <td>${!r.isTotal && r.premium === 0 ? "0%" : ratio.toFixed(2) + "%"}</td>
                        </tr>`;
                }).join("");
                return `
                    <div class="table-wrap">
                        <h4>${U.esc(title)}</h4>
                        <table>
                            <thead>
                                <tr>
                                    <th>Year</th>
                                    <th>PREMIUM PAID TILL (&#8377;)</th>
                                    <th>INCURRED CLAIMS (&#8377;)</th>
                                    <th>CLAIM EXPERIENCE</th>
                                </tr>
                            </thead>
                            <tbody>${body}</tbody>
                        </table>
                    </div>`;
            };

            const claimHtml = [];
            [...groups.entries()].sort(([a], [b]) => a.localeCompare(b)).forEach(([company, list]) => {
                const mapped = [...list]
                    .sort((a, b) => String(getValue(a, "Year") || "").localeCompare(String(getValue(b, "Year") || "")))
                    .map(c => ({
                        year: getValue(c, "Year"),
                        premium: Number(getValue(c, "Premium_paid_till")) || 0,
                        incurred: Number(getValue(c, "Incurred_Claims")) || 0
                    }));
                mapped.push({
                    year: "TOTAL",
                    premium: mapped.reduce((s, r) => s + r.premium, 0),
                    incurred: mapped.reduce((s, r) => s + r.incurred, 0),
                    isTotal: true
                });
                claimHtml.push(claimCard(company, mapped));
            });
            if (claims.length) {
                const byYear = new Map();
                claims.forEach(c => {
                    const year = String(getValue(c, "Year") || "");
                    const row = byYear.get(year) || { year, premium: 0, incurred: 0 };
                    row.premium += Number(getValue(c, "Premium_paid_till")) || 0;
                    row.incurred += Number(getValue(c, "Incurred_Claims")) || 0;
                    byYear.set(year, row);
                });
                const consolidated = [...byYear.values()].sort((a, b) => a.year.localeCompare(b.year));
                consolidated.push({
                    year: "TOTAL",
                    premium: consolidated.reduce((s, r) => s + r.premium, 0),
                    incurred: consolidated.reduce((s, r) => s + r.incurred, 0),
                    isTotal: true
                });
                claimHtml.push(claimCard("TOTAL (Consolidated)", consolidated));
            }
            document.getElementById("claimsSections").innerHTML =
                claimHtml.join("") || `<div class="notice">No claims experience available.</div>`;

            // ---------- 8. Response footer (Premium incl. GST, Capacity, Overall Remark) ----------
            this.ensureFooter();
            ["premiumInclGst", "bagicCapacity", "overallRemark"].forEach(id => {
                const el = document.getElementById(id);
                if (el) el.value = "";
            });

            await this.loadSavedResponse(record.assignmentId);

            document.getElementById("iarSubmitResponseBtn").onclick =
                () => this.submitResponse();
        },

        // ---------- Premium Summary ----------
        // Same layout and behaviour as the PEEI Premium Summary. Formulas are the Marine premium calculation:
        //   premium        = round(SumInsured x Rate / 100)
        //   after discount = round(SumInsured x Rate / 100 x (1 - discount / 100))
        //   gross premium  = premium after discount + stamp duty (Rs 1 when stamp duty is applied)
        //   tax            = round(SumInsured x Rate / 100 x (1 - discount / 100) x taxRate / 100)
        //   payable        = gross premium + tax
        renderPremiumSummary(details, locations) {
            const host = document.getElementById("iarPremiumSummary");
            if (!host) return;

            this.premiumOriginal = null;
            this.premiumResponseFields = [];
            host.innerHTML = "";

            const getValue = (obj, key) => {
                if (!obj || typeof obj !== "object") return null;
                const k = Object.keys(obj).find(x => x.toLowerCase() === key.toLowerCase());
                return k ? obj[k] : null;
            };
            const n = (v) => {
                const parsed = Number(String(v ?? "").replace(/,/g, ""));
                return Number.isFinite(parsed) ? parsed : 0;
            };
            const money = (v) => new Intl.NumberFormat("en-IN", { maximumFractionDigits: 0 }).format(n(v));

            // Sum insured: the quotation total, else the sum of the location rows.
            const locationTotal = (locations || []).reduce((sum, loc) =>
                sum + n(getValue(loc, "Marine_Import")) + n(getValue(loc, "Marine_Domestic")) +
                n(getValue(loc, "Marine_Exports_sales")) + n(getValue(loc, "Marine_Domestic_sales")), 0);
            const totalSI = n(getValue(details, "Marine_Total_Sum_Insured")) ||
                n(getValue(details, "Marine_Amount")) || locationTotal;
            const rate = n(getValue(details, "Marine_Rate"));

            if (!(totalSI > 0)) {
                host.innerHTML = `<div class="notice">Original quotation Sum Insured details could not be loaded. Please verify the Marine quotation.</div>`;
                return;
            }

            const stampApplied = n(getValue(details, "Marine_Stamp_Duty")) > 0;
            const taxRate = n(getValue(details, "Marine_STaxPercent"));
            const taxApplied = taxRate > 0;

            host.innerHTML = `
              <div class="section-title">PREMIUM SUMMARY</div>
              <div class="table-wrap">
                <table class="iar-premium-table">
                  <thead><tr>
                    <th>Particulars</th><th>Sum Insured</th><th>Discount</th><th>Rate (%)</th><th>Premium</th>
                  </tr></thead>
                  <tbody>
                    <tr><td><b>Total Sum Insured</b></td><td class="text-end">${money(totalSI)}</td><td></td><td class="text-end">${rate.toFixed(4)}</td><td id="marinePremium" class="text-end">0</td></tr>
                    <tr><td>Discount (%)</td><td></td><td><input id="marineDiscount" class="iar-discount-input" type="number" min="0" max="100" step="0.01" value="0"></td><td></td><td id="marineDiscountAmount" class="text-end">0</td></tr>
                    <tr><td><b>Premium after Discount</b></td><td></td><td></td><td></td><td id="marinePremiumNet" class="text-end">0</td></tr>
                    <tr><td><label><input id="marineStampChecked" type="checkbox" disabled ${stampApplied ? "checked" : ""}> Stamp Duty</label></td><td></td><td></td><td></td><td id="marineStamp" class="text-end">0</td></tr>
                  </tbody>
                  <tfoot>
                    <tr class="iar-total-row"><td colspan="4"><b>Gross Premium</b></td><td id="marineGross" class="text-end">0</td></tr>
                    <tr><td colspan="4"><label><input id="marineTaxChecked" type="checkbox" disabled ${taxApplied ? "checked" : ""}> <b>+ GST ${taxRate.toFixed(2)}%</b></label></td><td id="marineTax" class="text-end">0</td></tr>
                    <tr class="iar-grand-total"><td colspan="4"><b>Premium Payable</b></td><td id="marinePayable" class="text-end">0</td></tr>
                  </tfoot>
                </table>
              </div>`;

            this.premiumOriginal = { totalSI, rate, taxRate: taxApplied ? taxRate : 0, stampApplied };

            this.calculatePremiumSummary();
            document.getElementById("marineDiscount")
                ?.addEventListener("input", () => this.calculatePremiumSummary());
        },

        calculatePremiumSummary() {
            const p = this.premiumOriginal;
            if (!p) return;

            const put = (id, value) => {
                const el = document.getElementById(id);
                if (el) el.textContent = Number(value).toLocaleString("en-IN", { maximumFractionDigits: 0 });
            };
            // Same rounding as the Marine premium calculation (.NET banker's rounding on exact halves)
            const roundLikeDotNet = (value) => {
                const lower = Math.floor(value);
                const fraction = value - lower;
                const tolerance = Number.EPSILON * Math.max(1, Math.abs(value)) * 2;
                if (Math.abs(fraction - 0.5) <= tolerance) return lower % 2 === 0 ? lower : lower + 1;
                return Math.round(value);
            };

            const raw = Number(document.getElementById("marineDiscount")?.value || 0);
            const discount = Number.isFinite(raw) ? Math.min(100, Math.max(0, raw)) : 0;

            const rawPremium = p.totalSI * p.rate / 100;
            const premium = roundLikeDotNet(rawPremium);
            const rawAfterDiscount = rawPremium * (1 - discount / 100);
            const afterDiscount = roundLikeDotNet(rawAfterDiscount);
            const stamp = p.stampApplied ? 1 : 0;
            const gross = afterDiscount + stamp;
            const tax = roundLikeDotNet(rawAfterDiscount * p.taxRate / 100);
            const payable = gross + tax;

            put("marinePremium", premium);
            put("marineDiscountAmount", premium - afterDiscount);
            put("marinePremiumNet", afterDiscount);
            put("marineStamp", stamp);
            put("marineGross", gross);
            put("marineTax", tax);
            put("marinePayable", payable);

            this.premiumResponseFields = [
                ["MARINE_DISCOUNT", discount],
                ["MARINE_PREMIUM", afterDiscount],
                ["MARINE_STAMP_DUTY", stamp],
                ["MARINE_GROSS_PREMIUM", gross],
                ["MARINE_TAX_AMOUNT", tax],
                ["MARINE_PREMIUM_PAYABLE", payable]
            ].map(([fieldCode, fieldValue]) => ({ fieldCode, fieldValue: String(fieldValue) }));
        },

        ensureFooter() {
            if (document.getElementById("iarResponseFooter")) return;

            const footer = document.createElement("section");
            footer.id = "iarResponseFooter";
            footer.className = "response-footer";
            footer.innerHTML = `
                <div class="response-extra-fields"
                     style="display:grid; grid-template-columns:1fr 1fr; gap:15px; margin-bottom:15px;">
                    <div>
                        <label for="premiumInclGst">Premium incl. GST</label>
                        <input type="text" id="premiumInclGst" placeholder="Enter Premium incl. GST" />
                    </div>
                    <div>
                        <label for="bagicCapacity">BAGIC Capacity</label>
                        <input type="text" id="bagicCapacity" placeholder="Enter BAGIC Capacity" />
                    </div>
                </div><br>

                <div class="overall-remark">
                    <label for="overallRemark">Overall Remark by Insurance Company (Optional)</label>
                    <textarea id="overallRemark" rows="3"
                              placeholder="Enter overall remark (optional)..."></textarea>
                </div>

                <div class="action-row">
                    <button id="iarSubmitResponseBtn" class="btn primary" type="button">
                        Submit Response
                    </button>
                </div>
            `;

            const claimsPanel = document.getElementById("claims");
            if (claimsPanel) {
                claimsPanel.insertAdjacentElement("afterend", footer);
            } else {
                document.getElementById("rfqView")?.appendChild(footer);
            }
        },

        async submitResponse() {
            const record = this.currentRecord;

            if (!record?.assignmentId || Number(record.assignmentId) <= 0) {
                PortalUtils.showMessage("Assignment ID is missing. Please reload the RFQ.");
                return;
            }

            const details = (this.responseItems || []).map(item => {
                const agreed = document.querySelector(
                    `input[name="${item.inputName}_agreed_${item.index}"]:checked`
                )?.value;

                const remark = document.querySelector(
                    `input[name="${item.inputName}_remark_${item.index}"]`
                )?.value?.trim() || "";

                return {
                    sectionCode: item.sectionCode,
                    itemKey: item.itemKey,
                    itemDescription: item.itemDescription,
                    agreed: agreed === "Yes",
                    remark: remark
                };
            });

            const payload = {
                details: details,
                fields: [
                    ...(this.premiumResponseFields || []),
                    {
                        fieldCode: "PREMIUM_INCL_GST",
                        fieldValue: document.getElementById("premiumInclGst")?.value?.trim() || ""
                    },
                    {
                        fieldCode: "BAGIC_CAPACITY",
                        fieldValue: document.getElementById("bagicCapacity")?.value?.trim() || ""
                    }
                ],
                overallRemark: document.getElementById("overallRemark")?.value?.trim() || null
            };

            const button = document.getElementById("iarSubmitResponseBtn");

            try {
                if (button) {
                    button.disabled = true;
                    button.textContent = "Submitting...";
                }

                const result = await PortalApi.post(
                    `/api/insurance-company-rfq/rfqs/${record.assignmentId}/response`,
                    payload
                );

                PortalUtils.showMessage(result?.message || "Marine response submitted successfully.");
            } catch (error) {
                console.error("Marine response save error:", error);
                PortalUtils.showMessage("Unable to submit Marine response. Please try again.");
            } finally {
                if (button) {
                    button.disabled = false;
                    button.textContent = "Submit Response";
                }
            }
        },

        async loadSavedResponse(assignmentId) {
            if (!assignmentId) return;

            try {
                const apiResult = await PortalApi.get(
                    `/api/insurance-company-rfq/rfqs/${assignmentId}/response`
                );

                const saved = apiResult?.data ?? apiResult;
                if (!saved) return;

                const savedDetails = Array.isArray(saved.details) ? saved.details : [];

                (this.responseItems || []).forEach(item => {
                    const savedItem = savedDetails.find(x =>
                        String(x.sectionCode || "").toUpperCase() === item.sectionCode.toUpperCase() &&
                        String(x.itemKey || "").toUpperCase() === item.itemKey.toUpperCase()
                    );
                    if (!savedItem) return;

                    if (savedItem.agreed !== null && savedItem.agreed !== undefined) {
                        const radioValue = savedItem.agreed ? "Yes" : "No";
                        const radio = document.querySelector(
                            `input[name="${item.inputName}_agreed_${item.index}"][value="${radioValue}"]`
                        );
                        if (radio) radio.checked = true;
                    }

                    const remarkInput = document.querySelector(
                        `input[name="${item.inputName}_remark_${item.index}"]`
                    );
                    if (remarkInput) remarkInput.value = savedItem.remark || "";
                });

                const overallRemark = document.getElementById("overallRemark");
                if (overallRemark) overallRemark.value = saved.overallRemark || "";

                const savedFields = Array.isArray(saved.fields) ? saved.fields : [];
                const findField = code => savedFields.find(
                    x => String(x.fieldCode || "").toUpperCase() === code
                );

                const premiumInclGst = document.getElementById("premiumInclGst");
                const bagicCapacity = document.getElementById("bagicCapacity");
                if (premiumInclGst) premiumInclGst.value = findField("PREMIUM_INCL_GST")?.fieldValue || "";
                if (bagicCapacity) bagicCapacity.value = findField("BAGIC_CAPACITY")?.fieldValue || "";

                // Restore the insurer-entered discount, then recalculate the Premium Summary.
                const discountField = findField("MARINE_DISCOUNT");
                const discountInput = document.getElementById("marineDiscount");
                if (discountInput && discountField?.fieldValue !== undefined) {
                    discountInput.value = discountField.fieldValue;
                }
                this.calculatePremiumSummary();
            } catch (error) {
                // No saved response yet (or it could not be read): leave the fields blank, no error shown.
                console.warn("Saved Marine response not loaded:", error);
            }
        }
    };
})();

// Loads a product script on demand when the page did not include it, so a missing <script> tag
// no longer breaks the RFQ view. Resolves either way; callers check the global afterwards.
function loadProductScript(globalName, src) {
    if (window[globalName]) return Promise.resolve();
    return new Promise(resolve => {
        const script = document.createElement("script");
        script.src = src;
        script.onload = () => resolve();
        script.onerror = () => {
            console.error(`Could not load ${src} (is the file in that folder?)`);
            resolve();
        };
        document.head.appendChild(script);
    });
}

window.ProductRegistry = {
    IAR: {
        async render(record) {
            const quoteId = record.quoteId;
            const quotationId = record.quotationId;

            if (!quoteId || !quotationId) {
                throw new Error("IAR Quote ID or Quotation ID is missing.");
            }

            const url =
                `/api/generate-slip?quoteId=${encodeURIComponent(quoteId)}` +
                `&quotationId=${encodeURIComponent(quotationId)}` +
                `&productId=0`;

            const detail = await PortalApi.get(url);

            if (!detail || detail.errorMessage) {
                throw new Error(detail?.errorMessage || "Unable to load IAR quotation.");
            }

            setRfqViewLabels("IAR", "Industrial All Risk (IAR)");

            document.getElementById("rfqNo").textContent =
                detail.uniqueNumber || record.quoteNumber;

            document.getElementById("customerName").textContent =
                detail.insuredName || record.customer;

            await ProductIAR.render(record, detail);
            // rfq.js navigates to "rfqDetail" after render.
        }
    },

    PEEI: {
        async render(record) {
            const quoteId = record.quoteId;
            const quotationId = record.quotationId;

            if (!quoteId || !quotationId) {
                throw new Error("PEEI Quote ID or Quotation ID is missing.");
            }

            const url =
                `/api/peei/slip?quoteId=${encodeURIComponent(quoteId)}` +
                `&quotationId=${encodeURIComponent(quotationId)}`;

            const detail = await PortalApi.get(url);

            if (!detail || detail.errorMessage || detail.message && !detail.insuredName) {
                throw new Error(detail?.errorMessage || detail?.message || "Unable to load PEEI quotation.");
            }

            setRfqViewLabels("PEEI", "PEEI");

            await ProductPEEI.render(record, detail);
            // rfq.js navigates to "rfqDetail" after render.
        }
    },

    SAT: {
        async render(record) {
            const quotationId = record.quotationId || record.quoteId;

            if (!quotationId) {
                throw new Error("SAT Quotation ID is missing.");
            }

            const [detail, clauses] = await Promise.all([
                PortalApi.get(`/api/sat/quotes/${encodeURIComponent(quotationId)}`),
                PortalApi.get("/api/sat/lookups/clauses").catch(error => {
                    console.warn("SAT clauses could not be loaded:", error);
                    return [];
                })
            ]);

            if (!detail || detail.errorMessage || detail.message && !detail.insuredName) {
                throw new Error(detail?.errorMessage || detail?.message || "Unable to load SAT quotation.");
            }

            setRfqViewLabels("SAT", "Stand-Alone Terrorism (SAT)", {
                annexureLabel: "Annexure A",
                hideSections: ["ADD-ON COVERS", "SPECIAL CONDITIONS"]
            });

            await ProductSAT.render(record, detail, clauses);
            // rfq.js navigates to "rfqDetail" after render.
        }
    },

    MARINE: {
        async render(record) {
            setRfqViewLabels("MARINE", "Marine", {
                annexureLabel: "Annexure",
                hideSections: ["ADD-ON COVERS"]
            });

            await loadProductScript("ProductMarine", "js/products/marine/marine.js");
            if (!window.ProductMarine) {
                PortalUtils.showMessage(
                    "Marine view script (js/products/marine/marine.js) could not be loaded. Showing blank fields.");
                return;
            }

            // Whatever cannot be loaded stays blank; nothing here throws.
            let detail = {};
            let clauses = [];

            const quoteId = record.quoteId;
            const quotationId = record.quotationId;

            if (quoteId && quotationId) {
                const [quotationResult, clauseResult] = await Promise.allSettled([
                    PortalApi.get(
                        `/api/marine/view-marine-quotation/${encodeURIComponent(quoteId)}` +
                        `?quotationId=${encodeURIComponent(quotationId)}`),
                    PortalApi.get("/api/marine/lookups/clauses?type=Clause")
                ]);

                if (quotationResult.status === "fulfilled" && quotationResult.value &&
                    quotationResult.value.success !== false && !quotationResult.value.errorMessage) {
                    detail = quotationResult.value;
                } else {
                    console.warn("Marine quotation could not be loaded:", quotationResult.reason ?? quotationResult.value);
                    PortalUtils.showMessage("Marine quotation details could not be loaded. Showing blank fields.");
                }

                if (clauseResult.status === "fulfilled" && Array.isArray(clauseResult.value)) {
                    clauses = clauseResult.value;
                } else {
                    console.warn("Marine clauses could not be loaded:", clauseResult.reason);
                }
            } else {
                console.warn("MARINE RFQ row has no quoteId/quotationId:", record);
            }

            await ProductMarine.render(record, detail, clauses);
            // rfq.js navigates to "rfqDetail" after render.
        }
    },

    EAR: {
        async render(record) {
            setRfqViewLabels("EAR", "Engineering / Erection All Risk (EAR)", {
                annexureLabel: "Annexure"
            });

            await loadProductScript("ProductEAR", "js/products/ear/ear.js");
            if (!window.ProductEAR) {
                PortalUtils.showMessage(
                    "EAR view script (js/products/ear/ear.js) could not be loaded. Showing blank fields.");
                return;
            }

            // Whatever cannot be loaded stays blank; nothing here throws.
            let detail = {};
            const quoteId = record.quoteId;
            const quotationId = record.quotationId;

            if (quoteId && quotationId) {
                try {
                    // Read-only EAR slip data (does not mark the slip as generated).
                    const result = await PortalApi.get(
                        `/EngineeringAboveGenerateSlip/CompareData?quoteId=${encodeURIComponent(quoteId)}` +
                        `&quotationId=${encodeURIComponent(quotationId)}&productId=0`);
                    if (result && !result.errorMessage) detail = result;
                } catch (error) {
                    console.warn("EAR quotation could not be loaded:", error);
                    PortalUtils.showMessage("EAR quotation details could not be loaded. Showing blank fields.");
                }
            } else {
                console.warn("EAR RFQ row has no quoteId/quotationId:", record);
            }

            await ProductEAR.render(record, detail);
            // rfq.js navigates to "rfqDetail" after render.
        }
    },

    CGL: ProductCGL
    // Example future registrations:
    // (none)
};