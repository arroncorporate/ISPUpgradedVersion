// EAR (Engineering / Erection All Risk) - dynamic rendering for the Insurance Company Portal.
// Follows the PEEI / Marine modules: same #rfqView page, same response API, same Yes/No + remark flow.
// Reuses the shared element IDs inside #rfqView (iarRows, iarAddonsRows, iarClausesRows, iarSpecialConditions, ...).
//
// The quotation comes from the broker portal's EAR slip (GET /EngineeringAboveGenerateSlip/CompareData) and is
// passed in as `detail` by ProductRegistry.EAR (see registry.js).
//
// What this module saves with the insurer's response (read back by the broker's Add To Compare page):
//   details : EAR_ADDON / EAR_CLAUSE / EAR_SPECIAL_CONDITION / EAR_DEDUCTIBLE / EAR_EXCLUSION   (keys ADDON_n, CLAUSE_n, SPECIAL_n, DEDUCTIBLE_n, EXCLUSION_n)
//   fields  : EAR_DISCOUNT, NET_PREMIUM, GST_AMOUNT, PREMIUM_PAYABLE, PREMIUM_INCL_GST, BAGIC_CAPACITY
window.ProductEAR = {
    async render(record, detail) {
        this.currentRecord = record;
        const U = PortalUtils;

        // Missing data never stops the page: every field simply shows blank.
        detail = (detail && typeof detail === "object") ? detail : {};
        const asArray = v => Array.isArray(v) ? v : [];
        const get = (obj, ...keys) => {
            if (!obj || typeof obj !== "object") return null;
            for (const candidate of keys) {
                const key = Object.keys(obj).find(k => k.toLowerCase() === candidate.toLowerCase());
                if (key && obj[key] !== null && obj[key] !== undefined) return obj[key];
            }
            return null;
        };
        const text = value => (value === null || value === undefined || String(value).trim() === "") ? "-" : String(value);
        // escaped text that keeps line breaks
        const multi = value => U.esc(text(value)).replace(/\r?\n/g, "<br>");
        const num = v => {
            const parsed = Number(String(v ?? "").replace(/,/g, ""));
            return Number.isFinite(parsed) ? parsed : 0;
        };
        const money = v => new Intl.NumberFormat("en-IN", { maximumFractionDigits: 2 }).format(num(v));

        const quoteNumber = String(get(detail, "uniqueNumber", "quoteNumber") || record.quoteNumber || "").trim();
        const insuredName = String(get(detail, "insuredName") || record.customer || "").trim();
        const policyPeriod = String(get(detail, "policyPeriod") || record.period || "").trim();

        // Header strip (RFQ No / Customer / Policy Period)
        const setText = (id, value) => {
            const el = document.getElementById(id);
            if (el) el.textContent = value;
        };
        setText("rfqNo", quoteNumber || "-");
        setText("customerName", insuredName || "-");
        setText("iarPolicyPeriod", policyPeriod || "-");

        // Response items collected for the common response API.
        this.responseItems = [];

        const locations = asArray(get(detail, "locations"));
        const totalSI = num(get(detail, "totalSI")) || locations.reduce((s, l) => s + num(get(l, "totalSI")), 0);

        // ---------- 1. RFQ-EAR details ----------
        const occupancy = String(get(detail, "occupancy") || "").split(/\r?\n/).map(x => x.trim()).filter(Boolean).join(", ");
        const items = [
            ["Name of Insured", insuredName],
            ["Address", get(detail, "address")],
            ["Type of Policy", get(detail, "policyType")],
            ["Policy Period", policyPeriod],
            ["Project Period", get(detail, "projectPeriod")],
            ["Project Description", get(detail, "projectDescription")],
            ["Project Cost (INR)", num(get(detail, "projectCost")) > 0 ? money(get(detail, "projectCost")) : ""],
            ["Occupancy", occupancy],
            ["Sum Insured (Bifurcation in Annexure) (INR)", totalSI > 0 ? money(totalSI) : ""]
        ];
        document.getElementById("iarRows").innerHTML =
            items.map((x, i) => `
                <tr>
                    <td class="num">${i + 1}</td>
                    <td class="particular">${U.esc(x[0])}</td>
                    <td>${multi(x[1])}</td>
                </tr>
            `).join("");

        // ---------- 2. Add-on covers ----------
        const addons = asArray(get(detail, "addons")).map(a => ({
            name: String(get(a, "name") || "").trim(),
            value: String(get(a, "value") || "").trim()
        })).filter(a => a.name);

        this.responseItems.push(...addons.map((addon, i) => ({
            inputName: "earAddon",
            index: i,
            sectionCode: "EAR_ADDON",
            itemKey: `ADDON_${i + 1}`,
            itemDescription: addon.name
        })));

        document.getElementById("iarAddonsRows").innerHTML =
            addons.map((addon, i) => `
                <tr>
                    <td class="num">${i + 1}</td>
                    <td>${U.esc(addon.name)}</td>
                    <td>${multi(addon.value)}</td>
                    ${U.responseCells("earAddon", i)}
                </tr>
            `).join("") ||
            `<tr><td colspan="5">No Add-on Covers available.</td></tr>`;

        // ---------- 3. Clauses ----------
        const clauses = asArray(get(detail, "clauses")).map(c => ({
            name: String(get(c, "name") || "").trim(),
            value: String(get(c, "value") || "").trim()
        })).filter(c => c.name);

        this.responseItems.push(...clauses.map((clause, i) => ({
            inputName: "earClause",
            index: i,
            sectionCode: "EAR_CLAUSE",
            itemKey: `CLAUSE_${i + 1}`,
            itemDescription: clause.name
        })));

        document.getElementById("iarClausesRows").innerHTML =
            clauses.map((clause, i) => `
                <tr>
                    <td class="num">${i + 1}</td>
                    <td>${U.esc(clause.name)}${clause.value ? `<div class="muted">${multi(clause.value)}</div>` : ""}</td>
                    ${U.responseCells("earClause", i)}
                </tr>
            `).join("") ||
            `<tr><td colspan="4">No Clauses available.</td></tr>`;

        // ---------- 4. Special conditions + deductibles + exclusions ----------
        // The shared view has one table for these; deductibles and exclusions follow the special conditions
        // under their own sub-heading and are saved under their own section codes.
        const specials = asArray(get(detail, "specialConditions")).map(x => String(x ?? "").trim()).filter(Boolean);
        const deductibles = asArray(get(detail, "deductibles")).map(d => ({
            description: String(get(d, "description") || "").trim(),
            value: String(get(d, "value") || "").trim()
        })).filter(d => d.description);
        const exclusions = asArray(get(detail, "exclusions")).map(x => String(x ?? "").trim()).filter(Boolean);

        this.responseItems.push(
            ...specials.map((line, i) => ({
                inputName: "earSpecial", index: i, sectionCode: "EAR_SPECIAL_CONDITION",
                itemKey: `SPECIAL_${i + 1}`, itemDescription: line
            })),
            ...deductibles.map((d, i) => ({
                inputName: "earDeductible", index: i, sectionCode: "EAR_DEDUCTIBLE",
                itemKey: `DEDUCTIBLE_${i + 1}`, itemDescription: d.description
            })),
            ...exclusions.map((line, i) => ({
                inputName: "earExclusion", index: i, sectionCode: "EAR_EXCLUSION",
                itemKey: `EXCLUSION_${i + 1}`, itemDescription: line
            })));

        const subHeading = label => `<tr><td colspan="3"><strong>${U.esc(label)}</strong></td></tr>`;
        let conditionRows = "";
        if (specials.length) {
            conditionRows += subHeading("Special Conditions") + specials.map((line, i) => `
                <tr>
                    <td>${multi(line)}</td>
                    ${U.responseCells("earSpecial", i)}
                </tr>`).join("");
        }
        if (deductibles.length) {
            conditionRows += subHeading("Deductibles") + deductibles.map((d, i) => `
                <tr>
                    <td>${U.esc(d.description)}${d.value ? ` - ${U.esc(d.value)}` : ""}</td>
                    ${U.responseCells("earDeductible", i)}
                </tr>`).join("");
        }
        if (exclusions.length) {
            conditionRows += subHeading("Exclusions") + exclusions.map((line, i) => `
                <tr>
                    <td>${multi(line)}</td>
                    ${U.responseCells("earExclusion", i)}
                </tr>`).join("");
        }
        document.getElementById("iarSpecialConditions").innerHTML =
            conditionRows || `<tr><td colspan="3">No Special Conditions available.</td></tr>`;

        // ---------- 5. Notes ----------
        const notes = String(get(detail, "notes") || "").split(/\r?\n/).map(x => x.trim()).filter(Boolean);
        document.getElementById("iarNotes").innerHTML =
            notes.length ? notes.map(n => `<div>${U.esc(n)}</div>`).join("") : "-";

        // ---------- 6. Annexure - location-wise sum insured + project details ----------
        document.getElementById("annexureTable").querySelector("thead").innerHTML = `
            <tr>
                <th>Sr. No.</th>
                <th>Company / Insured</th>
                <th>Occupancy</th>
                <th>State</th>
                <th>EQ Zone</th>
                <th>Total Sum Insured (&#8377;)</th>
            </tr>
        `;
        document.getElementById("annexureRows").innerHTML = locations.length
            ? locations.map((l, i) => `
                <tr>
                    <td>${U.esc(text(get(l, "locationNo") ?? i + 1))}</td>
                    <td>${U.esc(text(get(l, "companyName")))}</td>
                    <td>${U.esc(text(get(l, "occupancy")))}</td>
                    <td>${U.esc(text(get(l, "stateName")))}</td>
                    <td>${U.esc(text(get(l, "eqZone")))}</td>
                    <td>${money(get(l, "totalSI"))}</td>
                </tr>`).join("") + `
                <tr>
                    <td colspan="5"><strong>TOTAL</strong></td>
                    <td><strong>${money(totalSI)}</strong></td>
                </tr>`
            : `<tr><td colspan="6">No insured locations are recorded for this quotation.</td></tr>`;

        this.renderProjects(asArray(get(detail, "projects")), money, text);

        // ---------- 6A. Premium Summary ----------
        this.renderPremiumSummary(detail, totalSI);

        // ---------- 7. Claims experience (the EAR slip carries none) ----------
        document.getElementById("claimsSections").innerHTML =
            `<div class="notice">No claims experience available.</div>`;

        // ---------- 8. Response footer (Premium incl. GST, Capacity, Overall Remark) ----------
        this.ensureFooter();
        ["premiumInclGst", "bagicCapacity", "overallRemark"].forEach(id => {
            const el = document.getElementById(id);
            if (el) el.value = "";
        });

        await this.loadSavedResponse(record.assignmentId);

        document.getElementById("iarSubmitResponseBtn").onclick = () => this.submitResponse();
    },

    // "Details for EAR policy": the project cost breakup, shown under the annexure table.
    renderProjects(projects, money, text) {
        const U = PortalUtils;
        let host = document.getElementById("earProjects");
        if (!host) {
            host = document.createElement("div");
            host.id = "earProjects";
            const anchor = document.getElementById("iarPremiumSummary");
            if (anchor) anchor.insertAdjacentElement("beforebegin", host);
            else document.getElementById("annexure")?.appendChild(host);
        }
        const get = (obj, key) => {
            if (!obj || typeof obj !== "object") return null;
            const k = Object.keys(obj).find(x => x.toLowerCase() === key.toLowerCase());
            return k ? obj[k] : null;
        };
        host.innerHTML = projects.map(group => `
            <div class="section-title">DETAILS FOR EAR POLICY - ${U.esc(text(get(group, "projectName")))}</div>
            <div class="table-wrap">
                <table>
                    <thead><tr><th>Sr. No.</th><th>Heading</th><th>Amount (INR Cr.)</th><th>Remarks</th></tr></thead>
                    <tbody>
                        ${(get(group, "rows") || []).map(r => `
                            <tr${get(r, "isTotal") ? ' style="font-weight:700"' : ""}>
                                <td>${U.esc(String(get(r, "srNo") ?? ""))}</td>
                                <td>${U.esc(String(get(r, "heading") ?? ""))}</td>
                                <td>${money(get(r, "amount"))}</td>
                                <td>${U.esc(String(get(r, "remarks") ?? ""))}</td>
                            </tr>`).join("")}
                    </tbody>
                </table>
            </div>`).join("");
    },

    // ---------- Premium Summary ----------
    // Built from the saved EAR quotation (the figures the broker's calculation produced). The insurer enters one
    // discount % that reduces the premium before GST; GST is then charged at the quotation's rate.
    renderPremiumSummary(detail, totalSI) {
        const host = document.getElementById("iarPremiumSummary");
        if (!host) return;

        this.premiumOriginal = null;
        this.premiumResponseFields = [];
        host.innerHTML = "";

        const num = v => {
            const parsed = Number(String(v ?? "").replace(/,/g, ""));
            return Number.isFinite(parsed) ? parsed : 0;
        };
        const money = v => num(v).toLocaleString("en-IN", { maximumFractionDigits: 2 });
        const get = (key) => {
            const k = Object.keys(detail || {}).find(x => x.toLowerCase() === key.toLowerCase());
            return k ? detail[k] : null;
        };

        const net = num(get("totalPremiumBeforeGST"));
        const gst = num(get("totalGST"));
        const basic = num(get("totalBasicPremium"));
        const stfi = num(get("totalSTFI"));
        const eq = num(get("totalEQ"));
        const terror = num(get("totalTerrorism"));

        if (!(totalSI > 0) || !(net > 0)) {
            host.innerHTML = `<div class="notice">Original quotation premium details could not be loaded. Please verify the EAR quotation.</div>`;
            return;
        }

        const gstRate = Math.round((gst / net * 100 + Number.EPSILON) * 100) / 100 || 18;
        const row = (label, value) => value > 0
            ? `<tr><td>${label}</td><td></td><td></td><td></td><td class="text-end">${money(value)}</td></tr>` : "";

        host.innerHTML = `
          <div class="section-title">PREMIUM SUMMARY</div>
          <div class="table-wrap">
            <table class="iar-premium-table">
              <thead><tr>
                <th>Particulars</th><th>Sum Insured</th><th>Discount</th><th></th><th>Premium</th>
              </tr></thead>
              <tbody>
                <tr><td><b>Total Sum Insured</b></td><td class="text-end">${money(totalSI)}</td><td></td><td></td><td></td></tr>
                ${row("Basic Premium (EAR)", basic)}
                ${row("Storm Tempest Flood and Inundation", stfi)}
                ${row("Earthquake", eq)}
                ${row("Terrorism", terror)}
                <tr><td><b>Premium before Discount</b></td><td></td><td></td><td></td><td id="earPremium" class="text-end">0</td></tr>
                <tr><td>Discount (%)</td><td></td><td><input id="earDiscount" class="iar-discount-input" type="number" min="0" max="100" step="0.01" value="0"></td><td></td><td id="earDiscountAmount" class="text-end">0</td></tr>
              </tbody>
              <tfoot>
                <tr class="iar-total-row"><td colspan="4"><b>Net Premium</b></td><td id="earNetPremium" class="text-end">0</td></tr>
                <tr><td colspan="4"><b>+ GST ${gstRate.toFixed(2)}%</b></td><td id="earGst" class="text-end">0</td></tr>
                <tr class="iar-grand-total"><td colspan="4"><b>Premium Payable</b></td><td id="earPayable" class="text-end">0</td></tr>
              </tfoot>
            </table>
          </div>`;

        this.premiumOriginal = { net, gstRate };

        this.calculatePremiumSummary();
        document.getElementById("earDiscount")
            ?.addEventListener("input", () => this.calculatePremiumSummary());
    },

    calculatePremiumSummary() {
        const p = this.premiumOriginal;
        if (!p) return;

        const put = (id, value) => {
            const el = document.getElementById(id);
            if (el) el.textContent = Number(value).toLocaleString("en-IN", { maximumFractionDigits: 2 });
        };
        const r2 = v => Math.round((v + Number.EPSILON) * 100) / 100;

        const raw = Number(document.getElementById("earDiscount")?.value || 0);
        const discount = Number.isFinite(raw) ? Math.min(100, Math.max(0, raw)) : 0;

        const net = r2(p.net * (1 - discount / 100));
        const gst = r2(net * p.gstRate / 100);
        const payable = r2(net + gst);

        put("earPremium", p.net);
        put("earDiscountAmount", r2(p.net - net));
        put("earNetPremium", net);
        put("earGst", gst);
        put("earPayable", payable);

        this.premiumResponseFields = [
            ["EAR_DISCOUNT", discount],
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

            PortalUtils.showMessage(result?.message || "EAR response submitted successfully.");
        } catch (error) {
            console.error("EAR response save error:", error);
            PortalUtils.showMessage("Unable to submit EAR response. Please try again.");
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
            const discountField = findField("EAR_DISCOUNT");
            const discountInput = document.getElementById("earDiscount");
            if (discountInput && discountField?.fieldValue !== undefined) {
                discountInput.value = discountField.fieldValue;
            }
            this.calculatePremiumSummary();
        } catch (error) {
            // No saved response yet (or it could not be read): leave the fields blank, no error shown.
            console.warn("Saved EAR response not loaded:", error);
        }
    }
};