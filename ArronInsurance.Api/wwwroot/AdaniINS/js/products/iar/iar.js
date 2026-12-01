

// IAR-specific dynamic rendering
window.ProductIAR = {
  async  render(record, detail) {
        this.currentRecord = record;
        const U = PortalUtils;

        if (!detail) {
            throw new Error("IAR quotation details are not available.");
        }

        // Helper: safely format API values for display
        const displayValue = (value) => {
            if (value === null || value === undefined || value === "") {
                return "-";
            }

            if (Array.isArray(value)) {
                return value.length
                    ? value.map(x => displayValue(x)).join(", ")
                    : "-";
            }

            if (typeof value === "object") {
                return Object.entries(value)
                    .map(([key, val]) => `${key}: ${displayValue(val)}`)
                    .join(" | ");
            }

            return String(value);
        };

        // 1. RFQ-IAR details
        const items = [
            ["1", "Name of Insured", detail.insuredName],
            ["2", "Address", detail.address],
            ["3", "Additional Insured", detail.additionalInsured || "-"],
            ["4", "Occupancy", detail.occupancy],
            ["5", "Type of Policy", detail.policyType],
            ["6", "Policy Period", detail.policyPeriod],
            ["7", "Subject Matter Insured", detail.subjectMatter],
            ["8", "Coverage", detail.coverage],
            ["9", "Business Interruption cover", detail.businessInterruptionCover || "-"],
            ["10", "Indemnity Period", detail.indemnityPeriod || "-"],
            ["11", "Sum Insured", detail.sumInsured]
        ];


        document.getElementById("iarRows").innerHTML =
            items.map((x, i) => `
        <tr>
            <td class="num">${x[0]}</td>
            <td class="particular">${U.esc(x[1])}</td>
            <td>${U.esc(displayValue(x[2]))}</td>
        </tr>
    `).join("");


        // Response items collected for the common IAR response API.
        this.responseItems = [];

        // 2. Add-on Covers - inside RFQ-IAR tab
        const addons = detail.addons || [];

        this.responseItems.push(...addons.map((addon, i) => ({
            inputName: "iarAddon",
            index: i,
            sectionCode: "IAR_ADDON",
            itemKey: `ADDON_${i + 1}`,
            itemDescription: displayValue(addon.addonName)
        })));

        document.getElementById("iarAddonsRows").innerHTML =
            addons.map((addon, i) => `
                <tr>
                    <td class="num">${i + 1}</td>
                    <td>${U.esc(displayValue(addon.addonName))}</td>
                    <td>${U.esc(displayValue(addon.addonValue))}</td>
                    ${U.responseCells("iarAddon", i)}
                </tr>
            `).join("") ||
            `<tr><td colspan="5">No Add-on Covers available.</td></tr>`;

        // 3. Clauses - inside RFQ-IAR tab
        const clauses = detail.clauses || [];

        this.responseItems.push(...clauses.map((clause, i) => ({
            inputName: "iarClause",
            index: i,
            sectionCode: "IAR_CLAUSE",
            itemKey: `CLAUSE_${i + 1}`,
            itemDescription: displayValue(clause)
        })));

        document.getElementById("iarClausesRows").innerHTML =
            clauses.map((clause, i) => `
                <tr>
                    <td class="num">${i + 1}</td>
                    <td>${U.esc(displayValue(clause))}</td>
                    ${U.responseCells("iarClause", i)}
                </tr>
            `).join("") ||
            `<tr><td colspan="4">No Clauses available.</td></tr>`;

        // 4. Special Conditions - inside RFQ-IAR tab
        // document.getElementById("iarSpecialConditions").textContent =
        //     displayValue(detail.specialConditions);

        const specialConditions = detail.specialConditions;

        this.responseItems.push({
            inputName: "iarSpecialCondition",
            index: 0,
            sectionCode: "IAR_SPECIAL_CONDITION",
            itemKey: "SPECIAL_CONDITION_1",
            itemDescription: displayValue(specialConditions)
        });

        document.getElementById("iarSpecialConditions").innerHTML = `
    <tr>
        <td>${U.esc(displayValue(specialConditions))}</td>
        ${U.responseCells("iarSpecialCondition", 0)}
    </tr>
`;
        // 5. Notes - inside RFQ-IAR tab
        document.getElementById("iarNotes").textContent =
            displayValue(detail.notes);

        // 6. Annexure - Location-wise Sum Insured
        const locations = detail.locations || [];

        const annexureTable = document.getElementById("annexureTable");

        annexureTable.querySelector("thead").innerHTML = `
            <tr>
                <th>Company Name</th>
                <th>Building</th>
                <th>Plant & Machinery</th>
                <th>Stock</th>
                <th>Furniture</th>
                <th>Other</th>
                <th>Total</th>
               
            </tr>
        `;

        document.getElementById("annexureRows").innerHTML =
            locations.map((x, i) => `
                <tr>
                    <td>${U.esc(displayValue(x.companyName))}</td>
                    <td>${U.esc(displayValue(x.building))}</td>
                    <td>${U.esc(displayValue(x.plantAndMachinery))}</td>
                    <td>${U.esc(displayValue(x.stock))}</td>
                    <td>${U.esc(displayValue(x.furniture))}</td>
                    <td>${U.esc(displayValue(x.other))}</td>
                    <td>${U.esc(displayValue(x.total))}</td>
                   
                </tr>
            `).join("") ||
            `<tr><td colspan="7">No Annexure details available.</td></tr>`;


      // 6A. Load the original IAR quotation model for actual SI amounts and rates.
      // RFQ detail.locations is a display/annexure summary and does not contain
      // the original premium-calculation fields required by Premium Summary.
      let originalPremiumModel = null;
      try {
          const quoteId = Number(record.quoteId ?? record.QuoteId ?? 0);
          const quotationId = Number(record.quotationId ?? record.QuotationId ?? 0);
          if (quoteId > 0 && quotationId > 0) {
              const premiumResult = await PortalApi.get(
                  `/api/iar/premium-calc?quotationId=${encodeURIComponent(quotationId)}&quoteId=${encodeURIComponent(quoteId)}`
              );
              originalPremiumModel = premiumResult?.data ?? premiumResult;
          }
      } catch (premiumLoadError) {
          console.error("Unable to load original IAR premium model:", premiumLoadError);
      }
      this.renderPremiumSummary(originalPremiumModel || detail);



        // 7. Claims Experience
        const companies = detail.claimCompanies || [];

        document.getElementById("claimsSections").innerHTML =
            companies.map(company => `
                <div class="table-wrap">
                    <h4>${U.esc(displayValue(company.companyName))}</h4>
                    <table>
                        <thead>
                            <tr>
                                <th>Year</th>
                                <th>PREMIUM BEFORE GST</th>
                                <th>INCURRED CLAIMS</th>
                                <th>CLAIM RATIO (%)</th>
                            </tr>
                        </thead>
                        <tbody>
                            ${(company.rows || []).map(row => `
                                <tr>
                                    <td>${U.esc(displayValue(row.year))}</td>
                                    <td>${U.esc(displayValue(row.premium))}</td>
                                    <td>${U.esc(displayValue(row.incurred))}</td>
                                    <td>${U.esc(displayValue(row.ratio))}</td>
                                </tr>
                            `).join("")}
                        </tbody>
                    </table>
                </div>
            `).join("") ||
            `<div class="notice">No claims experience available.</div>`;


        // 8. IAR Overall Remark and Quotation Upload
        // Create dynamically from iar.js

        // let iarFooter = document.getElementById("iarResponseFooter");

        // if (!iarFooter) {
        //     iarFooter = document.createElement("section");
        //     iarFooter.id = "iarResponseFooter";
        //     iarFooter.className = "response-footer";

        //     iarFooter.innerHTML = `
        //         <div class="overall-remark">
        //             <label for="overallRemark">
        //                 Overall Remark by Insurance Company
        //                 <span class="required">*</span>
        //             </label>
        //             <textarea
        //                 id="overallRemark"
        //                 rows="3"
        //                 placeholder="Enter overall remark..."
        //                 required
        //             ></textarea>
        //         </div>

        //         <div class="upload-box">
        //             <label for="quotationFile">
        //                 Upload Quotation File (Optional)
        //             </label>
        //             <input
        //                 id="quotationFile"
        //                 type="file"
        //                 accept=".pdf,.xls,.xlsx,.doc,.docx"
        //             />
        //             <small>
        //                 Allowed: PDF, Excel, Word.
        //             </small>
        //         </div>
        //     `;

        //     const claimsPanel = document.getElementById("claims");

        //     if (claimsPanel) {
        //         claimsPanel.insertAdjacentElement("afterend", iarFooter);
        //     } else {
        //         document.getElementById("rfqView")
        //             ?.appendChild(iarFooter);
        //     }
        // }



        // 8. IAR Overall Remark
        let iarFooter = document.getElementById("iarResponseFooter");

        if (!iarFooter) {
            iarFooter = document.createElement("section");
            iarFooter.id = "iarResponseFooter";
            iarFooter.className = "response-footer";

    //         iarFooter.innerHTML = `
    //     <div class="overall-remark">
    //         <label for="overallRemark">
    //             Overall Remark by Insurance Company
    //         </label>

    //         <textarea
    //             id="overallRemark"
    //             rows="3"
    //             placeholder="Enter overall remark..."
    //             required
    //         ></textarea>
    //     </div>

    //     <div class="action-row">
    //         <button id="iarSubmitResponseBtn"
    //                 class="btn primary"
    //                 type="button">
    //             Submit Response
    //         </button>
    //     </div>
    // `;


            iarFooter.innerHTML = `
    <div class="response-extra-fields"
         style="display:grid; grid-template-columns:1fr 1fr; gap:15px; margin-bottom:15px;">

        <div>
            <label for="premiumInclGst">
                Premium incl. GST
            </label>
            <input
                type="text"
                id="premiumInclGst"
                placeholder="Enter Premium incl. GST"
            />
        </div>

        <div>
            <label for="bagicCapacity">
                BAGIC Capacity
            </label>
            <input
                type="text"
                id="bagicCapacity"
                placeholder="Enter BAGIC Capacity"
            />
        </div>
    </div><BR>

    <div class="overall-remark">
        <label for="overallRemark">
            Overall Remark by Insurance Company (Optional)
        </label>

        <textarea
            id="overallRemark"
            rows="3"
            placeholder="Enter overall remark (optional)..."
        ></textarea>
    </div>

    <div class="action-row">
        <button id="iarSubmitResponseBtn"
                class="btn primary"
                type="button">
            Submit Response
        </button>
    </div>
`;


            const claimsPanel = document.getElementById("claims");

            if (claimsPanel) {
                claimsPanel.insertAdjacentElement("afterend", iarFooter);
            } else {
                document.getElementById("rfqView")
                    ?.appendChild(iarFooter);
            }
        }

        // Load saved response values (Yes/No, remarks and Overall Remark)
        await this.loadSavedResponse(record.assignmentId);

        // One button saves all response data in one API call.
        document.getElementById("iarSubmitResponseBtn").onclick =
            () => this.submitResponse();


    },

    renderPremiumSummary(original) {
        const host = document.getElementById("iarPremiumSummary");
        if (!host) return;

        const model = original || {};
        const locations = model.locations || model.Locations || [];
        const n = value => {
            if (value === null || value === undefined || value === "") return 0;
            const parsed = Number(String(value).replace(/,/g, ""));
            return Number.isFinite(parsed) ? parsed : 0;
        };
        const get = (obj, pascal, camel) => obj?.[pascal] ?? obj?.[camel] ?? 0;
        const sumLocation = (pascal, camel) => locations.reduce(
            (sum, x) => sum + n(get(x, pascal, camel)), 0
        );
        const money = value => n(value).toLocaleString("en-IN", {
            maximumFractionDigits: 2
        });

        // Use the original IAR model's actual location fields.
        // Main Total SI excludes MBD/FLOP/MLOP, matching the original IAR formula.
        const building = sumLocation("BuildingAmount", "buildingAmount");
        const pnm = sumLocation("PnMAmount", "pnMAmount");
        const fff = sumLocation("FFFAmount", "fffAmount");
        const stock = sumLocation("StockAmount", "stockAmount");
        const other = sumLocation("OtherAmount", "otherAmount");
        const totalSI = building + pnm + fff + stock + other;
        const mbdSI = sumLocation("MBDAmount", "mbdAmount");
        const flopSI = sumLocation("FLOPAmount", "flopAmount");
        const mlopSI = sumLocation("MLOPAmount", "mlopAmount");

        // Rates are stored at quotation level in IarPremiumCalcViewModel.
        const rates = {
            fire: n(get(model, "FireRate", "fireRate")),
            eq: n(get(model, "EqRate", "eqRate")),
            stfi: n(get(model, "StfiRate", "stfiRate")),
            mbd: n(get(model, "MbdRate", "mbdRate")),
            flop: n(get(model, "FlopRate", "flopRate")),
            mlop: n(get(model, "MlopRate", "mlopRate"))
        };

        // Preserve the cover selections made by the original quotation creator.
        // The premium-calc API may expose them at quotation level or per location.
        const anyLocationChecked = (pascal, camel) => locations.some(x =>
            Boolean(x?.[pascal] ?? x?.[camel])
        );
        const readOriginalFlag = (names, locationPascal, locationCamel) => {
            for (const name of names) {
                if (model[name] !== undefined && model[name] !== null) {
                    return Boolean(model[name]);
                }
            }
            return anyLocationChecked(locationPascal, locationCamel);
        };
        const covers = {
            eq: readOriginalFlag(["Earthquake", "EqChecked", "earthquake", "eqChecked"], "EqChecked", "eqChecked"),
            stfi: readOriginalFlag(["Stfi", "StfiChecked", "stfi", "stfiChecked"], "StfiChecked", "stfiChecked"),
            mbd: readOriginalFlag(["Mbd", "MbdChecked", "mbd", "mbdChecked"], "MbdChecked", "mbdChecked"),
            mlop: readOriginalFlag(["Mlop", "MlopChecked", "mlop", "mlopChecked"], "MlopChecked", "mlopChecked"),
            kc: readOriginalFlag(["KCLoadPremium", "KachchaConstructionLoading", "kcLoadPremium", "kachchaConstructionLoading"], "KCLoadPremium", "kcLoadPremium")
        };

        const hasOriginalData = locations.length > 0 && totalSI > 0;
        if (!hasOriginalData) {
            host.innerHTML = `<div class="notice">Original quotation Sum Insured details could not be loaded. Please verify the IAR PremiumCalc API response and quotation IDs.</div>`;
            this.premiumOriginal = null;
            this.premiumResponseFields = [];
            return;
        }

        host.innerHTML = `
          <div class="section-title">PREMIUM SUMMARY</div>
          <div class="table-wrap">
            <table class="iar-premium-table">
              <thead><tr>
                <th>Particulars</th><th>Sum Insured</th><th>Discount</th><th>Rate / Per Mille</th><th>Premium</th>
              </tr></thead>
              <tbody>
                <tr><td><b>Total Sum Insured</b></td><td id="iarTotalSI" class="text-end">${money(totalSI)}</td><td></td><td class="text-end">${rates.fire.toFixed(6)}</td><td id="iarFirePremium" class="text-end">0</td></tr>
                <tr><td>Discount (%)</td><td></td><td><input id="iarFireDiscount" class="iar-discount-input" type="number" min="0" max="100" step="0.01" value="0"></td><td></td><td id="iarFireAfterDiscount" class="text-end">0</td></tr>
                <tr><td><b>Premium after Discount</b></td><td></td><td></td><td></td><td id="iarFireNet" class="text-end">0</td></tr>
                <tr><td><label><input id="iarEqChecked" type="checkbox" disabled ${covers.eq ? "checked" : ""}> Earthquake</label></td><td class="text-end">${money(totalSI)}</td><td><input id="iarEqDiscount" class="iar-discount-input" type="number" min="0" max="100" step="0.01" value="0"></td><td class="text-end">${rates.eq.toFixed(6)}</td><td id="iarEqPremium" class="text-end">0</td></tr>
                <tr><td><label><input id="iarStfiChecked" type="checkbox" disabled ${covers.stfi ? "checked" : ""}> Storm Tempest Flood and Inundation</label></td><td class="text-end">${money(totalSI)}</td><td><input id="iarStfiDiscount" class="iar-discount-input" type="number" min="0" max="100" step="0.01" value="0"></td><td class="text-end">${rates.stfi.toFixed(6)}</td><td id="iarStfiPremium" class="text-end">0</td></tr>
                <tr><td><label><input id="iarMbdChecked" type="checkbox" disabled ${covers.mbd ? "checked" : ""}> MBD</label></td><td class="text-end">${money(mbdSI)}</td><td><input id="iarMbdDiscount" class="iar-discount-input" type="number" min="0" max="100" step="0.01" value="0"></td><td class="text-end">${rates.mbd.toFixed(6)}</td><td id="iarMbdPremium" class="text-end">0</td></tr>
                <tr><td>FLOP</td><td class="text-end">${money(flopSI)}</td><td></td><td class="text-end">${rates.flop.toFixed(6)}</td><td id="iarFlopPremium" class="text-end">0</td></tr>
                <tr><td><label><input id="iarMlopChecked" type="checkbox" disabled ${covers.mlop ? "checked" : ""}> MLOP</label></td><td class="text-end">${money(mlopSI)}</td><td><input id="iarMlopDiscount" class="iar-discount-input" type="number" min="0" max="100" step="0.01" value="0"></td><td class="text-end">${rates.mlop.toFixed(6)}</td><td id="iarMlopPremium" class="text-end">0</td></tr>
              </tbody>
              <tfoot>
                <tr class="iar-total-row"><td colspan="4"><b>Net Premium</b></td><td id="iarNetPremium" class="text-end">0</td></tr>
                <tr><td colspan="4"><label><input id="iarKCLoading" type="checkbox" disabled ${covers.kc ? "checked" : ""}> Kachcha Construction Loading (4%)</label></td><td id="iarKCAmount" class="text-end">0</td></tr>
                <tr><td colspan="4"><b>+ GST ${n(get(model, "ServiceTaxRate", "serviceTaxRate") || 18).toFixed(2)}%</b></td><td id="iarGST" class="text-end">0</td></tr>
                <tr class="iar-grand-total"><td colspan="4"><b>Premium Payable</b></td><td id="iarPayable" class="text-end">0</td></tr>
              </tfoot>
            </table>
          </div>`;

        this.premiumOriginal = {
            totalSI, mbdSI, flopSI, mlopSI, rates,
            gstRate: n(get(model, "ServiceTaxRate", "serviceTaxRate") || 18),
            originalModel: model
        };

        this.calculatePremiumSummary();
        ["iarFireDiscount", "iarEqDiscount", "iarStfiDiscount", "iarMbdDiscount", "iarMlopDiscount"]
            .forEach(id => document.getElementById(id)?.addEventListener("input", () => this.calculatePremiumSummary()));
    },

    calculatePremiumSummary() {
        const p = this.premiumOriginal;
        if (!p) return;

        const n = id => {
            const value = Number(document.getElementById(id)?.value || 0);
            return Number.isFinite(value) ? Math.min(100, Math.max(0, value)) : 0;
        };
        const checked = id => Boolean(document.getElementById(id)?.checked);
        const put = (id, value) => {
            const el = document.getElementById(id);
            if (el) el.textContent = Number(value).toLocaleString("en-IN", { maximumFractionDigits: 2 });
        };
        const calc = (si, rate, discount) => si * rate / 1000 * (1 - discount / 100);

        const fireBase = calc(p.totalSI, p.rates.fire, 0);
        const fire = calc(p.totalSI, p.rates.fire, n("iarFireDiscount"));
        const eq = checked("iarEqChecked") ? calc(p.totalSI, p.rates.eq, n("iarEqDiscount")) : 0;
        const stfi = checked("iarStfiChecked") ? calc(p.totalSI, p.rates.stfi, n("iarStfiDiscount")) : 0;
        const mbd = checked("iarMbdChecked") ? calc(p.mbdSI, p.rates.mbd, n("iarMbdDiscount")) : 0;
        // Original IAR calculation currently does not charge FLOP premium.
        const flop = 0;
        const mlop = checked("iarMlopChecked") ? calc(p.mlopSI, p.rates.mlop, n("iarMlopDiscount")) : 0;

        const net = fire + eq + stfi + mbd + flop + mlop;
        const kc = checked("iarKCLoading") ? net * 0.04 : 0;
        const gst = (net + kc) * p.gstRate / 100;
        const payable = net + kc + gst;

        put("iarFirePremium", fireBase);
        //put("iarFireAfterDiscount", fire - fireBase);
        put("iarFireAfterDiscount", fireBase - fire);
        put("iarFireNet", fire);
        put("iarEqPremium", eq);
        put("iarStfiPremium", stfi);
        put("iarMbdPremium", mbd);
        put("iarFlopPremium", flop);
        put("iarMlopPremium", mlop);
        put("iarNetPremium", net);
        put("iarKCAmount", kc);
        put("iarGST", gst);
        put("iarPayable", payable);

        this.premiumResponseFields = [
            ["OD_DISCOUNT", n("iarFireDiscount")],
            ["EQ_DISCOUNT", n("iarEqDiscount")],
            ["STFI_DISCOUNT", n("iarStfiDiscount")],
            ["MBD_DISCOUNT", n("iarMbdDiscount")],
            ["MLOP_DISCOUNT", n("iarMlopDiscount")],
            ["NET_PREMIUM", net],
            ["KC_AMOUNT", kc],
            ["GST_AMOUNT", gst],
            ["PREMIUM_PAYABLE", payable]
        ].map(([fieldCode, fieldValue]) => ({ fieldCode, fieldValue: String(fieldValue) }));
    },

    async submitResponse() {
        const record = this.currentRecord;

        if (!record?.assignmentId || Number(record.assignmentId) <= 0) {
            PortalUtils.showMessage("Assignment ID is missing. Please reload the RFQ.");
            return;
        }

        const details = (this.responseItems || []).map(item => {
            const agreedName = `${item.inputName}_agreed_${item.index}`;
            const remarkName = `${item.inputName}_remark_${item.index}`;

            const agreed = document.querySelector(
                `input[name="${agreedName}"]:checked`
            )?.value;

            const remark = document.querySelector(
                `input[name="${remarkName}"]`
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
            PortalUtils.showMessage("No IAR response items available.");
            return;
        }

        const overallRemark =
            document.getElementById("overallRemark")?.value?.trim() || "";

        // if (!overallRemark) {
        //     PortalUtils.showMessage("Please enter Overall Remark.");
        //     document.getElementById("overallRemark")?.focus();
        //     return;
        // }

        // const payload = {
        //     details: details,
        //     fields: [],
        //     overallRemark: overallRemark || null
        // };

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

            overallRemark: overallRemark || null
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

            PortalUtils.showMessage(
                result?.message || "IAR response submitted successfully."
            );
        } catch (error) {
            console.error("IAR response save error:", error);
            PortalUtils.showMessage("Unable to submit IAR response. Please try again.");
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

            // API response format: { success: true, data: { ... } }
            const saved = apiResult?.data ?? apiResult;

            if (!saved) return;

            // Restore saved radio selections and remarks by stable SectionCode + ItemKey.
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

                if (remarkInput) {
                    remarkInput.value = savedItem.remark || "";
                }
            });

            const overallRemark = document.getElementById("overallRemark");
            if (overallRemark) {
                overallRemark.value = saved.overallRemark || "";
            }

            // Restore Premium incl. GST and BAGIC Capacity
            const savedFields = Array.isArray(saved.fields) ? saved.fields : [];

            const findField = code => savedFields.find(
                x => String(x.fieldCode || "").toUpperCase() === code
            );

            const premiumField = findField("PREMIUM_INCL_GST");
            const capacityField = findField("BAGIC_CAPACITY");

            const premiumInclGst = document.getElementById("premiumInclGst");
            const bagicCapacity = document.getElementById("bagicCapacity");
            if (premiumInclGst) premiumInclGst.value = premiumField?.fieldValue || "";
            if (bagicCapacity) bagicCapacity.value = capacityField?.fieldValue || "";

            // Restore insurer-entered discounts after the summary has rendered.
            const discountMappings = [
                ["iarFireDiscount", "OD_DISCOUNT"],
                ["iarEqDiscount", "EQ_DISCOUNT"],
                ["iarStfiDiscount", "STFI_DISCOUNT"],
                ["iarMbdDiscount", "MBD_DISCOUNT"],
                ["iarMlopDiscount", "MLOP_DISCOUNT"]
            ];
            discountMappings.forEach(([elementId, fieldCode]) => {
                const element = document.getElementById(elementId);
                const savedField = findField(fieldCode);
                if (element && savedField?.fieldValue !== undefined) {
                    element.value = savedField.fieldValue;
                }
            });
            this.calculatePremiumSummary();
        } catch (error) {
            console.error("Unable to load saved IAR response:", error);
            PortalUtils.showMessage("Unable to load previously saved IAR response.");
        }
    }

};



document.addEventListener("click", function (e) {
    const tab = e.target.closest("#rfqView .tabs .tab");

    if (!tab) return;

    const targetId = tab.getAttribute("data-tab");
    const rfqView = document.getElementById("rfqView");

    if (!rfqView || !targetId) return;

    // Remove active class from all tabs
    rfqView.querySelectorAll(".tabs .tab").forEach(btn => {
        btn.classList.remove("active");
    });

    // Hide all tab panels
    rfqView.querySelectorAll(".tab-panel").forEach(panel => {
        panel.classList.remove("active");
    });

    // Activate selected tab
    tab.classList.add("active");

    const targetPanel = document.getElementById(targetId);

    if (targetPanel && rfqView.contains(targetPanel)) {
        targetPanel.classList.add("active");
    }
});

