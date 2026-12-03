// PEEI-specific dynamic rendering for the Insurance Company Portal.
// Follows the IAR module (iar.js): same rfqView page, same response API, same Yes/No + remark flow.
// Reuses the IAR element IDs inside #rfqView (iarRows, iarAddonsRows, iarClausesRows, ...).
window.ProductPEEI = {
    async render(record, detail) {
        this.currentRecord = record;
        const U = PortalUtils;

        if (!detail) {
            throw new Error("PEEI quotation details are not available.");
        }

        const displayValue = (value) => {
            if (value === null || value === undefined || value === "") return "-";
            if (Array.isArray(value)) {
                return value.length ? value.map(x => displayValue(x)).join(", ") : "-";
            }
            if (typeof value === "object") {
                return Object.entries(value)
                    .map(([key, val]) => `${key}: ${displayValue(val)}`)
                    .join(" | ");
            }
            return String(value);
        };
        // escaped text that keeps line breaks
        const multi = (value) => U.esc(displayValue(value)).replace(/\r?\n/g, "<br>");

        // Header strip (RFQ No / Customer / Policy Period)
        const setText = (id, text) => {
            const el = document.getElementById(id);
            if (el) el.textContent = text;
        };
        setText("rfqNo", detail.quoteNumber || record.quoteNumber || "-");
        setText("customerName", detail.insuredName || record.customer || "-");
        setText("iarPolicyPeriod", detail.policyPeriod || record.period || "-");

        // Response items collected for the common response API.
        this.responseItems = [];

        // 1. RFQ-PEEI details
        const occupancy = Array.isArray(detail.occupancy)
            ? detail.occupancy.join(", ")
            : detail.occupancy;

        const items = [
            ["1", "Name of Insured", detail.insuredName],
            ["2", "Address", detail.address],
            ["3", "Additional Insured", "As per policy schedule"],
            ["4", "Occupancy", occupancy],
            ["5", "Type of Policy", detail.policyType],
            ["6", "Policy Period", detail.policyPeriod],
            ["7", "Subject Matter Insured", detail.subjectMatter],
            ["8", "Coverage", detail.coverage],
            ["9", "Sum Insured (Bifurcation in Annexure) Values in INR Cr.", detail.sumInsured],
            ["10", "Theft Deductible", detail.theftDeductible],
            ["11", "Other Claims Deductible", detail.otherClaimsDeductible]
        ];

        document.getElementById("iarRows").innerHTML =
            items.map(x => `
                <tr>
                    <td class="num">${x[0]}</td>
                    <td class="particular">${U.esc(x[1])}</td>
                    <td>${multi(x[2])}</td>
                </tr>
            `).join("");

        // 2. Add-on Covers
        const addons = detail.addons || [];

        this.responseItems.push(...addons.map((addon, i) => ({
            inputName: "peeiAddon",
            index: i,
            sectionCode: "PEEI_ADDON",
            itemKey: `ADDON_${i + 1}`,
            itemDescription: displayValue(addon.addonName)
        })));

        document.getElementById("iarAddonsRows").innerHTML =
            addons.map((addon, i) => `
                <tr>
                    <td class="num">${i + 1}</td>
                    <td>${U.esc(displayValue(addon.addonName))}</td>
                    <td>${multi(addon.addonValue)}</td>
                    ${U.responseCells("peeiAddon", i)}
                </tr>
            `).join("") ||
            `<tr><td colspan="5">No Add-on Covers available.</td></tr>`;

        // 3. Clauses
        const clauses = detail.clauses || [];

        this.responseItems.push(...clauses.map((clause, i) => ({
            inputName: "peeiClause",
            index: i,
            sectionCode: "PEEI_CLAUSE",
            itemKey: `CLAUSE_${i + 1}`,
            itemDescription: displayValue(clause)
        })));

        document.getElementById("iarClausesRows").innerHTML =
            clauses.map((clause, i) => `
                <tr>
                    <td class="num">${i + 1}</td>
                    <td>${multi(clause)}</td>
                    ${U.responseCells("peeiClause", i)}
                </tr>
            `).join("") ||
            `<tr><td colspan="4">No Clauses available.</td></tr>`;

        // 4. Special Conditions (PEEI slip returns a list)
        const specials = detail.specialConditions || [];

        this.responseItems.push(...specials.map((text, i) => ({
            inputName: "peeiSpecial",
            index: i,
            sectionCode: "PEEI_SPECIAL_CONDITION",
            itemKey: `SPECIAL_${i + 1}`,
            itemDescription: displayValue(text)
        })));

        document.getElementById("iarSpecialConditions").innerHTML =
            specials.map((text, i) => `
                <tr>
                    <td>${multi(text)}</td>
                    ${U.responseCells("peeiSpecial", i)}
                </tr>
            `).join("") ||
            `<tr><td colspan="3">No Special Conditions available.</td></tr>`;

        // 5. Notes
        const notes = detail.notes || [];
        document.getElementById("iarNotes").innerHTML =
            notes.length
                ? notes.map(n => `<div>${multi(n)}</div>`).join("")
                : "-";

        // 6. Annexure - Location-wise Sum Insured
        const annexure = detail.annexure || [];

        document.getElementById("annexureTable").querySelector("thead").innerHTML = `
            <tr>
                <th>Sr. No.</th>
                <th>Company Name</th>
                <th>Address</th>
                <th>Current Asset Location</th>
                <th>Sum Insured</th>
                <th>Unit Details</th>
                <th>Installation Date</th>
                <th>Serial Number</th>
                <th>Manufacturing Year</th>
            </tr>
        `;

        document.getElementById("annexureRows").innerHTML =
            annexure.map((x, i) => `
                <tr>
                    <td>${U.esc(displayValue(x.srNo ?? i + 1))}</td>
                    <td>${U.esc(displayValue(x.companyName))}</td>
                    <td>${U.esc(displayValue(x.address))}</td>
                    <td>${U.esc(displayValue(x.currentAssetLocation))}</td>
                    <td>${U.esc(displayValue(x.sumInsured))}</td>
                    <td>${U.esc(displayValue(x.unitDetails))}</td>
                    <td>${U.esc(displayValue(x.installationDate))}</td>
                    <td>${U.esc(displayValue(x.serialNumber))}</td>
                    <td>${U.esc(displayValue(x.manufacturingYear))}</td>
                </tr>
            `).join("") + (annexure.length ? `
                <tr>
                    <td colspan="4"><strong>Total</strong></td>
                    <td><strong>${U.esc(displayValue(detail.annexureTotal))}</strong></td>
                    <td colspan="4"></td>
                </tr>
            ` : "") ||
            `<tr><td colspan="9">No Annexure details available.</td></tr>`;

        // 6A. Premium Summary (same layout as IAR; built from the saved PEEI quotation)
        await this.loadPremiumSummary(record, detail);

        // 7. Claims Experience
        const cards = detail.claimCards || [];

        document.getElementById("claimsSections").innerHTML =
            cards.map(card => `
                <div class="table-wrap">
                    <h4>${U.esc(displayValue(card.companyName))}</h4>
                    <table>
                        <thead>
                            <tr>
                                <th>Year</th>
                                <th>PREMIUM BEFORE GST</th>
                                <th>INCURRED CLAIMS</th>
                                <th>CLAIM RATIO (%)</th>
                                <th>REMARK</th>
                            </tr>
                        </thead>
                        <tbody>
                            ${(card.rows || []).map(row => `
                                <tr${row.isTotal ? ' style="font-weight:700"' : ""}>
                                    <td>${U.esc(displayValue(row.year))}</td>
                                    <td>${U.esc(displayValue(row.premium))}</td>
                                    <td>${U.esc(displayValue(row.incurred))}</td>
                                    <td>${U.esc(displayValue(row.ratio))}</td>
                                    <td>${U.esc(displayValue(row.remark))}</td>
                                </tr>
                            `).join("")}
                        </tbody>
                    </table>
                </div>
            `).join("") ||
            `<div class="notice">No claims experience available.</div>`;

        // 8. Response footer (same fields as IAR: Premium incl. GST, BAGIC Capacity, Overall Remark)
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
    async loadPremiumSummary(record, detail) {
        const host = document.getElementById("iarPremiumSummary");
        if (!host) return;

        this.premiumOriginal = null;
        this.premiumResponseFields = [];
        host.innerHTML = "";

        const quotationId = Number(record.quotationId ?? record.QuotationId ?? detail?.quotationId ?? 0);
        if (!quotationId) {
            host.innerHTML = `<div class="notice">Premium Summary could not be loaded: Quotation ID is missing.</div>`;
            return;
        }

        try {
            const unwrap = x => x?.data ?? x;
            const [quotation, locations] = await Promise.all([
                PortalApi.get(`/api/peei/quotation?quotationId=${encodeURIComponent(quotationId)}`),
                PortalApi.get(`/api/peei/locations?quotationId=${encodeURIComponent(quotationId)}`)
            ]);
            const q = unwrap(quotation) || {};
            const locs = unwrap(locations) || [];

            // Date based rates (STFI, Terror, GST) - used when the saved location premium has no rate.
            let rates = {};
            const asOn = q.inceptionDate || q.InceptionDate;
            if (asOn) {
                try {
                    rates = unwrap(await PortalApi.get(`/api/peei/rates?asOn=${encodeURIComponent(asOn)}`)) || {};
                } catch (rateError) {
                    console.warn("PEEI rates could not be loaded:", rateError);
                }
            }

            this.renderPremiumSummary(q, locs, rates);
        } catch (error) {
            console.error("Unable to load PEEI premium model:", error);
            host.innerHTML = `<div class="notice">Original quotation premium details could not be loaded. Please verify the PEEI quotation and locations API.</div>`;
        }
    },

    renderPremiumSummary(q, locs, rates) {
        const host = document.getElementById("iarPremiumSummary");
        if (!host) return;

        const n = value => {
            if (value === null || value === undefined || value === "") return 0;
            const parsed = Number(String(value).replace(/,/g, ""));
            return Number.isFinite(parsed) ? parsed : 0;
        };
        const money = value => n(value).toLocaleString("en-IN", { maximumFractionDigits: 2 });
        const firstRate = (...values) => values.map(n).find(v => v > 0) || 0;

        const totalSI = locs.reduce((sum, l) => sum + n(l.totalSumInsured ?? l.TotalSumInsured), 0);
        if (!(locs.length > 0 && totalSI > 0)) {
            host.innerHTML = `<div class="notice">Original quotation Sum Insured details could not be loaded. Please verify the PEEI locations API response.</div>`;
            return;
        }

        // Fire rate by policy term (same slab rule as the PEEI premium calculation page).
        const fireRateByTerm = () => {
            const s = q.inceptionDate, e = q.expiryDate;
            if (!s || !e || e < s) return 0;
            const a = new Date(s), b = new Date(e);
            let yrs = b.getFullYear() - a.getFullYear();
            const anniv = new Date(a);
            anniv.setFullYear(a.getFullYear() + yrs);
            if (b < anniv) yrs--;
            return yrs > 10 ? 2.5 : yrs > 5 ? 2.25 : yrs > 2 ? 2.0 : 1.75;
        };
        const locPremium = l => l.premium ?? l.Premium ?? {};

        const rateSet = {
            fire: firstRate(...locs.map(l => locPremium(l).fireRate), fireRateByTerm()),
            eq: firstRate(Math.max(0, ...locs.map(l => n(l.eqRate ?? l.EqRate))),
                ...locs.map(l => locPremium(l).eqRate), rates.eq),
            stfi: firstRate(...locs.map(l => locPremium(l).stfiRate), rates.stfi),
            terror: firstRate(...locs.map(l => locPremium(l).terrorRate), rates.terror)
        };
        const gstRate = n(rates.gst ?? rates.gstPer ?? rates.gstRate) || 18;

        // Cover selections made by the quotation creator.
        const covers = {
            eq: Boolean(q.eq ?? q.Eq),
            stfi: Boolean(q.stfi ?? q.Stfi),
            terror: Boolean(q.terror ?? q.Terror)
        };

        host.innerHTML = `
          <div class="section-title">PREMIUM SUMMARY</div>
          <div class="table-wrap">
            <table class="iar-premium-table">
              <thead><tr>
                <th>Particulars</th><th>Sum Insured</th><th>Discount</th><th>Rate / Per Mille</th><th>Premium</th>
              </tr></thead>
              <tbody>
                <tr><td><b>Total Sum Insured</b></td><td class="text-end">${money(totalSI)}</td><td></td><td class="text-end">${rateSet.fire.toFixed(6)}</td><td id="peeiFirePremium" class="text-end">0</td></tr>
                <tr><td>Discount (%)</td><td></td><td><input id="peeiFireDiscount" class="iar-discount-input" type="number" min="0" max="100" step="0.01" value="0"></td><td></td><td id="peeiFireAfterDiscount" class="text-end">0</td></tr>
                <tr><td><b>Premium after Discount</b></td><td></td><td></td><td></td><td id="peeiFireNet" class="text-end">0</td></tr>
                <tr><td><label><input id="peeiEqChecked" type="checkbox" disabled ${covers.eq ? "checked" : ""}> Earthquake</label></td><td class="text-end">${money(covers.eq ? totalSI : 0)}</td><td><input id="peeiEqDiscount" class="iar-discount-input" type="number" min="0" max="100" step="0.01" value="0"></td><td class="text-end">${rateSet.eq.toFixed(6)}</td><td id="peeiEqPremium" class="text-end">0</td></tr>
                <tr><td><label><input id="peeiStfiChecked" type="checkbox" disabled ${covers.stfi ? "checked" : ""}> Storm Tempest Flood and Inundation</label></td><td class="text-end">${money(covers.stfi ? totalSI : 0)}</td><td><input id="peeiStfiDiscount" class="iar-discount-input" type="number" min="0" max="100" step="0.01" value="0"></td><td class="text-end">${rateSet.stfi.toFixed(6)}</td><td id="peeiStfiPremium" class="text-end">0</td></tr>
                <tr><td><label><input id="peeiTerrorChecked" type="checkbox" disabled ${covers.terror ? "checked" : ""}> Terrorism</label></td><td class="text-end">${money(covers.terror ? totalSI : 0)}</td><td><input id="peeiTerrorDiscount" class="iar-discount-input" type="number" min="0" max="100" step="0.01" value="0"></td><td class="text-end">${rateSet.terror.toFixed(6)}</td><td id="peeiTerrorPremium" class="text-end">0</td></tr>
              </tbody>
              <tfoot>
                <tr class="iar-total-row"><td colspan="4"><b>Net Premium</b></td><td id="peeiNetPremium" class="text-end">0</td></tr>
                <tr><td colspan="4"><b>+ GST ${gstRate.toFixed(2)}%</b></td><td id="peeiGST" class="text-end">0</td></tr>
                <tr class="iar-grand-total"><td colspan="4"><b>Premium Payable</b></td><td id="peeiPayable" class="text-end">0</td></tr>
              </tfoot>
            </table>
          </div>`;

        this.premiumOriginal = { totalSI, rates: rateSet, gstRate };

        this.calculatePremiumSummary();
        ["peeiFireDiscount", "peeiEqDiscount", "peeiStfiDiscount", "peeiTerrorDiscount"]
            .forEach(id => document.getElementById(id)?.addEventListener("input", () => this.calculatePremiumSummary()));
    },

    calculatePremiumSummary() {
        const p = this.premiumOriginal;
        if (!p) return;

        const disc = id => {
            const value = Number(document.getElementById(id)?.value || 0);
            return Number.isFinite(value) ? Math.min(100, Math.max(0, value)) : 0;
        };
        const checked = id => Boolean(document.getElementById(id)?.checked);
        const put = (id, value) => {
            const el = document.getElementById(id);
            if (el) el.textContent = Number(value).toLocaleString("en-IN", { maximumFractionDigits: 2 });
        };
        const r2 = v => Math.round((v + Number.EPSILON) * 100) / 100;
        const perMille = (si, rate, d) => r2(si * rate * (1 - d / 100) / 1000);                       // Fire / EQ / STFI
        const terrorPrem = (si, rate, d) => r2(Math.round(si * rate * (1 - d / 100)) / 100);           // Terror (EEI formula)

        const fireBase = r2(p.totalSI * p.rates.fire / 1000);
        const fire = perMille(p.totalSI, p.rates.fire, disc("peeiFireDiscount"));
        const eq = checked("peeiEqChecked") ? perMille(p.totalSI, p.rates.eq, disc("peeiEqDiscount")) : 0;
        const stfi = checked("peeiStfiChecked") ? perMille(p.totalSI, p.rates.stfi, disc("peeiStfiDiscount")) : 0;
        const terror = checked("peeiTerrorChecked") ? terrorPrem(p.totalSI, p.rates.terror, disc("peeiTerrorDiscount")) : 0;

        const net = r2(fire + eq + stfi + terror);
        const gst = r2(net * p.gstRate / 100);
        const payable = r2(net + gst);

        put("peeiFirePremium", fireBase);
        put("peeiFireAfterDiscount", r2(fireBase - fire));
        put("peeiFireNet", fire);
        put("peeiEqPremium", eq);
        put("peeiStfiPremium", stfi);
        put("peeiTerrorPremium", terror);
        put("peeiNetPremium", net);
        put("peeiGST", gst);
        put("peeiPayable", payable);

        this.premiumResponseFields = [
            ["OD_DISCOUNT", disc("peeiFireDiscount")],
            ["EQ_DISCOUNT", disc("peeiEqDiscount")],
            ["STFI_DISCOUNT", disc("peeiStfiDiscount")],
            ["TERROR_DISCOUNT", disc("peeiTerrorDiscount")],
            ["NET_PREMIUM", net],
            ["GST_AMOUNT", gst],
            ["PREMIUM_PAYABLE", payable]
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

        if (details.length === 0) {
            PortalUtils.showMessage("No PEEI response items available.");
            return;
        }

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

            PortalUtils.showMessage(result?.message || "PEEI response submitted successfully.");
        } catch (error) {
            console.error("PEEI response save error:", error);
            PortalUtils.showMessage("Unable to submit PEEI response. Please try again.");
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

            // Restore insurer-entered discounts, then recalculate the Premium Summary.
            [
                ["peeiFireDiscount", "OD_DISCOUNT"],
                ["peeiEqDiscount", "EQ_DISCOUNT"],
                ["peeiStfiDiscount", "STFI_DISCOUNT"],
                ["peeiTerrorDiscount", "TERROR_DISCOUNT"]
            ].forEach(([elementId, fieldCode]) => {
                const element = document.getElementById(elementId);
                const savedField = findField(fieldCode);
                if (element && savedField?.fieldValue !== undefined) {
                    element.value = savedField.fieldValue;
                }
            });
            this.calculatePremiumSummary();
        } catch (error) {
            console.error("Unable to load saved PEEI response:", error);
            PortalUtils.showMessage("Unable to load previously saved PEEI response.");
        }
    }
};