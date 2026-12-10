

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
            ["4", "Type of Policy", detail.policyType],
            ["5", "Policy Period", detail.policyPeriod],
            ["6", "Subject Matter Insured", detail.subjectMatter],
            ["7", "Coverage", detail.coverage],
            ["8", "Business Interruption cover", detail.businessInterruptionCover || "-"],
            ["9", "Indemnity Period", detail.indemnityPeriod || "-"],
            ["10", "Sum Insured", detail.sumInsured]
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
      this.renderDeductibles(detail, originalPremiumModel);
      await this.renderOccupancyControl(originalPremiumModel || detail, detail);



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
    placeholder="Auto calculated from Premium Payable"
    readonly
    style="width:100%; height:38px; box-sizing:border-box; padding:6px 12px;"
/>
        </div>

        <div>
            <label for="bagicCapacity">
                 Capacity
            </label>
            <input
                type="number"
                id="bagicCapacity"
                placeholder="Enter Capacity"
                min="0"
                max="100"
                step="0.01"
                style="display:block; width:100%; max-width:100%; box-sizing:border-box; height:38px; padding:8px 10px; border:1px solid #ced4da; border-radius:4px; font:inherit;"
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

        // BAGIC Capacity must remain within 0-100%, including pasted values.
        const bagicCapacityInput = document.getElementById("bagicCapacity");
        if (bagicCapacityInput) {
            bagicCapacityInput.oninput = function () {
                if (this.value === "") return;

                const value = Number(this.value);
                if (!Number.isFinite(value)) {
                    this.value = "";
                } else if (value > 100) {
                    this.value = "100";
                } else if (value < 0) {
                    this.value = "0";
                }
            };
        }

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
                <tr><td><b>Total Sum Insured</b></td><td id="iarTotalSI" class="text-end">${money(totalSI)}</td><td></td><td id="iarFireRate" class="text-end">${rates.fire.toFixed(6)}</td><td id="iarFirePremium" class="text-end">0</td></tr>
                <tr><td>Discount (%)</td><td></td><td><input id="iarFireDiscount" class="iar-discount-input" type="number" min="0" max="100" step="0.01" value="0"></td><td></td><td id="iarFireAfterDiscount" class="text-end">0</td></tr>
                <tr><td><b>Premium after Discount</b></td><td></td><td></td><td></td><td id="iarFireNet" class="text-end">0</td></tr>
                <tr><td><label><input id="iarEqChecked" type="checkbox" disabled ${covers.eq ? "checked" : ""}> Earthquake</label></td><td class="text-end">${money(totalSI)}</td><td><input id="iarEqDiscount" class="iar-discount-input" type="number" min="0" max="100" step="0.01" value="0"></td><td id="iarEqRate" class="text-end">${rates.eq.toFixed(6)}</td><td id="iarEqPremium" class="text-end">0</td></tr>
                <tr><td><label><input id="iarStfiChecked" type="checkbox" disabled ${covers.stfi ? "checked" : ""}> Storm Tempest Flood and Inundation</label></td><td class="text-end">${money(totalSI)}</td><td><input id="iarStfiDiscount" class="iar-discount-input" type="number" min="0" max="100" step="0.01" value="0"></td><td id="iarStfiRate" class="text-end">${rates.stfi.toFixed(6)}</td><td id="iarStfiPremium" class="text-end">0</td></tr>
                <tr><td><label><input id="iarMbdChecked" type="checkbox" disabled ${covers.mbd ? "checked" : ""}> MBD</label></td><td class="text-end">${money(mbdSI)}</td><td><input id="iarMbdDiscount" class="iar-discount-input" type="number" min="0" max="100" step="0.01" value="0"></td><td id="iarMbdRate" class="text-end">${rates.mbd.toFixed(6)}</td><td id="iarMbdPremium" class="text-end">0</td></tr>
                <tr><td>FLOP</td><td class="text-end">${money(flopSI)}</td><td></td><td id="iarFlopRate" class="text-end">${rates.flop.toFixed(6)}</td><td id="iarFlopPremium" class="text-end">0</td></tr>
                <tr><td><label><input id="iarMlopChecked" type="checkbox" disabled ${covers.mlop ? "checked" : ""}> MLOP</label></td><td class="text-end">${money(mlopSI)}</td><td><input id="iarMlopDiscount" class="iar-discount-input" type="number" min="0" max="100" step="0.01" value="0"></td><td id="iarMlopRate" class="text-end">${rates.mlop.toFixed(6)}</td><td id="iarMlopPremium" class="text-end">0</td></tr>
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

    async renderOccupancyControl(model, detail) {
        const select = document.getElementById("iarOccupancySelect");
        if (!select) return;

        const locations = model?.Locations || model?.locations || [];
        const firstLocation = locations[0] || {};
        const selectedId = firstLocation.OccupancyId ?? firstLocation.occupancyId ??
            firstLocation.Occupancy?.Value ?? firstLocation.occupancy?.value ?? "";
        const selectedName = firstLocation.OccupancyName ?? firstLocation.Occupancy ??
            firstLocation.occupancyName ?? firstLocation.occupancy?.Text ?? detail?.occupancy ?? "";
        const status = document.getElementById("iarOccupancyStatus");
        const setStatus = message => { if (status) status.textContent = message || ""; };

        // Read the master list. APIs in different deployments may wrap the array
        // in data/result/items, or return MVC SelectListItem / master-table fields.
        let payload = null;
        try {
            payload = await PortalApi.get("/api/iar/occupancies");
        } catch (error) {
            console.warn("Occupancy master endpoint unavailable; using quotation lookup data.", error);
        }

        const unwrap = value => {
            let current = value;
            for (let i = 0; i < 5 && current && !Array.isArray(current); i++) {
                const next = current.data ?? current.Data ?? current.result ?? current.Result ??
                    current.items ?? current.Items ?? current.occupancies ?? current.Occupancies ??
                    current.records ?? current.Records;
                if (next === undefined || next === current) break;
                current = next;
            }
            return Array.isArray(current) ? current : [];
        };
        let rawRows = unwrap(payload);
        if (!rawRows.length) rawRows = unwrap(model?.Occupancies ?? model?.occupancies);

        const firstText = (obj, keys) => {
            for (const key of keys) {
                const v = obj?.[key];
                if (typeof v === "string" || typeof v === "number") {
                    const text = String(v).trim();
                    if (text) return text;
                }
            }
            return "";
        };
        const normalized = [];
        const seen = new Set();
        rawRows.forEach(row => {
            const value = (typeof row === "string" || typeof row === "number") ? String(row).trim() :
                firstText(row, ["Value", "value", "OccupancyId", "occupancyId", "PK_OccupancyID", "PK_OccupancyId", "Id", "id", "Code", "code"]);
            const label = (typeof row === "string" || typeof row === "number") ? String(row).trim() :
                firstText(row, ["Text", "text", "OccupancyName", "occupancyName", "Occupancy", "occupancy", "OccupancyDescription", "occupancyDescription", "Occupancy_Description", "Description", "description", "Name", "name", "DisplayName", "displayName"]);
            if (!value || !label || seen.has(value)) return;
            seen.add(value);
            normalized.push({ value, label });
        });

        // Keep the quotation's current occupancy selected even if it is absent
        // from the active master list.
        if (selectedId !== "" && !normalized.some(x => x.value === String(selectedId))) {
            const label = (typeof selectedName === "string" || typeof selectedName === "number") ? String(selectedName).trim() : "";
            normalized.unshift({ value: String(selectedId), label: label || `Current Occupancy (${selectedId})` });
        }

        select.innerHTML = "";
        const placeholder = document.createElement("option");
        placeholder.value = "";
        placeholder.textContent = "Select Occupancy";
        select.appendChild(placeholder);
        normalized.forEach(item => {
            const option = document.createElement("option");
            option.value = item.value;
            option.textContent = item.label;
            select.appendChild(option);
        });
        select.size = 1;
        select.multiple = false;
        select.disabled = normalized.length === 0;

        if (selectedId !== "") select.value = String(selectedId);
        if (!select.value && selectedName && typeof selectedName === "string") {
            const match = [...select.options].find(o => o.text.trim().toLowerCase() === selectedName.trim().toLowerCase());
            if (match) select.value = match.value;
        }
        if (select.value) {
            this.selectedOccupancy = { id: String(select.value), name: select.options[select.selectedIndex]?.text || "" };
        }

        // Use a custom searchable list instead of the native Windows/Chrome
        // select popup, which can render a large option list as a blank panel.
        let combo = document.getElementById("iarOccupancyCombo");
        if (!combo) {
            // Older/already-opened RFQs may not have the occupancy widget in the
            // current tab DOM. Do not fail the complete RFQ render in that case.
            if (!select.parentElement) {
                setStatus("Occupancy control is not available for this RFQ.");
                return;
            }
            combo = document.createElement("div");
            combo.id = "iarOccupancyCombo";
            combo.className = "iar-occupancy-combo";
            combo.innerHTML = `
                <input id="iarOccupancySearch" type="text" autocomplete="off" role="combobox"
                       aria-label="Search occupancy" aria-expanded="false" aria-controls="iarOccupancyOptions"
                       placeholder="Select or search occupancy..." />`;
            select.parentElement.insertBefore(combo, select);
        }
        let optionsPanel = document.getElementById("iarOccupancyOptions");
        if (!optionsPanel) {
            optionsPanel = document.createElement("div");
            optionsPanel.id = "iarOccupancyOptions";
            optionsPanel.className = "iar-occupancy-options";
            optionsPanel.setAttribute("role", "listbox");
            optionsPanel.hidden = true;
        }
        // Keep the original select in the DOM as the canonical value for the
        // existing save/rate logic, but do not expose its native popup.
        select.style.position = "absolute";
        select.style.width = "1px";
        select.style.height = "1px";
        select.style.opacity = "0";
        select.style.pointerEvents = "none";
        select.style.left = "-10000px";
        const search = combo.querySelector("#iarOccupancySearch");
        if (!search || !optionsPanel) {
            setStatus("Unable to initialize occupancy selector.");
            return;
        }
        // The options panel is moved to <body> to avoid clipping. On the next
        // RFQ open it is no longer a child of combo, so always retrieve it by ID
        // (above) and safely reattach it here.
        if (optionsPanel.parentElement !== document.body) document.body.appendChild(optionsPanel);
        const positionOptions = () => {
            if (optionsPanel.hidden || !search.isConnected) return;
            const rect = search.getBoundingClientRect();
            const gap = 4;
            const below = window.innerHeight - rect.bottom - gap;
            const above = rect.top - gap;
            const openAbove = below < 180 && above > below;
            const available = Math.max(120, (openAbove ? above : below) - 8);
            optionsPanel.style.position = "fixed";
            optionsPanel.style.left = `${Math.max(8, rect.left)}px`;
            optionsPanel.style.width = `${rect.width}px`;
            optionsPanel.style.maxHeight = `${Math.min(260, available)}px`;
            optionsPanel.style.top = openAbove ? "auto" : `${rect.bottom + gap}px`;
            optionsPanel.style.bottom = openAbove ? `${Math.max(8, window.innerHeight - rect.top + gap)}px` : "auto";
            optionsPanel.style.zIndex = "2147483000";
        };
        const selectedOption = select.options[select.selectedIndex];
        search.value = selectedOption && selectedOption.value ? selectedOption.text : "";
        search.disabled = normalized.length === 0;

        const closeOptions = () => {
            optionsPanel.hidden = true;
            search.setAttribute("aria-expanded", "false");
        };
        const renderOptions = filter => {
            const term = String(filter || "").trim().toLowerCase();
            const matches = [...select.options].filter(option => option.value && option.text.toLowerCase().includes(term));
            optionsPanel.innerHTML = matches.length ? matches.map(option =>
                `<button type="button" class="iar-occupancy-option" role="option" data-value="${PortalUtils.esc(option.value)}">${PortalUtils.esc(option.text)}</button>`
            ).join("") : `<div class="iar-occupancy-empty">No matching occupancy found</div>`;
            positionOptions();
        };
        search.onfocus = () => {
            renderOptions(search.value === (select.options[select.selectedIndex]?.text || "") ? "" : search.value);
            optionsPanel.hidden = false;
            search.setAttribute("aria-expanded", "true");
            positionOptions();
        };
        search.oninput = () => {
            renderOptions(search.value);
            optionsPanel.hidden = false;
            search.setAttribute("aria-expanded", "true");
            positionOptions();
        };
        optionsPanel.onclick = async event => {
            const optionButton = event.target.closest(".iar-occupancy-option");
            if (!optionButton) return;
            select.value = optionButton.dataset.value;
            search.value = select.options[select.selectedIndex]?.text || "";
            closeOptions();
            this.selectedOccupancy = { id: String(select.value), name: search.value };
            await this.applyOccupancyRates(select.value, search.value);
        };
        search.onkeydown = event => {
            if (event.key === "Escape") closeOptions();
            if (event.key === "Enter") {
                event.preventDefault();
                const first = optionsPanel.querySelector(".iar-occupancy-option");
                if (first) first.click();
            }
        };
        document.addEventListener("click", event => {
            if (!combo.contains(event.target) && !optionsPanel.contains(event.target)) closeOptions();
        });
        window.addEventListener("scroll", positionOptions, true);
        window.addEventListener("resize", positionOptions);

        if (!normalized.length) {
            setStatus("Occupancy list is empty. Verify the /api/iar/occupancies response and backend master lookup.");
            return;
        }
        setStatus(`${normalized.length} occupancy option(s) loaded.`);
    },

    renderDeductibles(detail, originalModel) {
        const tbody = document.getElementById("iarDeductiblesRows");
        if (!tbody) return;

        const parseRows = value => {
            if (Array.isArray(value)) return value;
            if (typeof value === "string" && value.trim()) {
                try { const parsed = JSON.parse(value); return Array.isArray(parsed) ? parsed : []; }
                catch (_) { return []; }
            }
            return [];
        };

        const candidates = [
            detail?.deductibles, detail?.Deductibles, detail?.deductibleDetails, detail?.DeductibleDetails,
            originalModel?.Deductibles, originalModel?.deductibles, originalModel?.DeductibleDetails,
            originalModel?.deductibleDetails, detail?.deductiblesJson, detail?.DeductiblesJson,
            originalModel?.DeductiblesJson, originalModel?.deductiblesJson
        ];
        let rows = [];
        for (const candidate of candidates) {
            rows = parseRows(candidate);
            if (rows.length) break;
        }

        const getText = (row, keys) => {
            for (const key of keys) {
                const value = row?.[key];
                if (value !== undefined && value !== null && String(value).trim() !== "") return String(value);
            }
            return "";
        };

        rows = rows.map((row, index) => {
            if (typeof row === "string") row = { DeductibleName: row };
            const description = getText(row, ["DeductibleName", "deductibleName", "Name", "name", "Description", "description", "Deductible", "deductible", "Particulars", "particulars"]);
            const value = getText(row, ["DeductibleValue", "deductibleValue", "Value", "value", "Amount", "amount", "Percentage", "percentage", "Excess", "excess", "DeductibleAmount", "deductibleAmount"]);
            const key = getText(row, ["DeductibleId", "deductibleId", "Id", "id", "Code", "code", "ItemKey", "itemKey"]) || `DEDUCTIBLE_${index + 1}`;
            return { description: description || `Deductible ${index + 1}`, value, key };
        }).filter(x => x.description || x.value);

        this.responseItems = this.responseItems || [];
        this.responseItems = this.responseItems.filter(x => x.sectionCode !== "IAR_DEDUCTIBLE");
        rows.forEach((row, index) => this.responseItems.push({
            inputName: "iarDeductible",
            index,
            sectionCode: "IAR_DEDUCTIBLE",
            itemKey: row.key,
            itemDescription: row.description
        }));

        tbody.innerHTML = rows.map((row, index) => `
            <tr>
                <td>${index + 1}</td>
                <td>${PortalUtils.esc(row.description)}</td>
                <td>${PortalUtils.esc(row.value || "-")}</td>
                ${PortalUtils.responseCells("iarDeductible", index)}
            </tr>
        `).join("") || `<tr><td colspan="5">No deductible details were returned with this quotation.</td></tr>`;
    },

    async applyOccupancyRates(occupancyId, occupancyName) {
        const status = document.getElementById("iarOccupancyStatus");
        const select = document.getElementById("iarOccupancySelect");
        const model = this.premiumOriginal?.originalModel || {};
        const locations = model.Locations || model.locations || [];
        const inceptionDate = model.InceptionDate || model.inceptionDate || "";

        if (!locations.length) {
            if (status) status.textContent = " Original location data is unavailable; rates were not changed.";
            return;
        }

        const setStatus = message => { if (status) status.textContent = message; };
        if (select) select.disabled = true;
        setStatus(" Updating rates and premium...");

        try {
            // The original IAR quotation rate API requires geography per location.
            // Keep one Occupancy selector in the UI, but apply that occupancy to every
            // original location and aggregate the returned rates by the relevant SI.
            const rateRows = await Promise.all(locations.map(async location => {
                const stateId = location.State ?? location.state ?? "";
                const districtId = location.District ?? location.district ?? "";
                if (!stateId || !districtId) {
                    throw new Error("State or District is missing in one of the original quotation locations.");
                }
                const query = new URLSearchParams({
                    occupancyId: String(occupancyId),
                    inceptionDate: String(inceptionDate),
                    countryId: String(location.Country ?? location.CountryId ?? 1),
                    stateId: String(stateId),
                    districtId: String(districtId)
                });
                const response = await PortalApi.get(`/api/iar/location-rates?${query.toString()}`);
                const r = response?.data ?? response;
                const amount = (a, b) => Number(a ?? b ?? 0) || 0;
                return {
                    fire: amount(r.fireRate, r.FireRate),
                    eq: amount(r.eqRate, r.EqRate),
                    stfi: amount(r.stfiRate, r.StfiRate),
                    mbd: amount(r.mbdRate, r.MbdRate),
                    mlop: amount(r.mlopRate, r.MlopRate),
                    gst: amount(r.serviceTaxRate, r.ServiceTaxRate),
                    totalSI: amount(location.BuildingAmount, location.buildingAmount) +
                        amount(location.PnMAmount, location.pnMAmount) +
                        amount(location.FFFAmount, location.fffAmount) +
                        amount(location.StockAmount, location.stockAmount) +
                        amount(location.OtherAmount, location.otherAmount),
                    mbdSI: amount(location.MBDAmount, location.mbdAmount),
                    mlopSI: amount(location.MLOPAmount, location.mlopAmount)
                };
            }));

            const weightedRate = (key, weightKey, fallback) => {
                const denominator = rateRows.reduce((sum, x) => sum + x[weightKey], 0);
                return denominator > 0
                    ? rateRows.reduce((sum, x) => sum + x[key] * x[weightKey], 0) / denominator
                    : fallback;
            };

            const p = this.premiumOriginal;
            p.rates.fire = weightedRate("fire", "totalSI", p.rates.fire);
            p.rates.eq = weightedRate("eq", "totalSI", p.rates.eq);
            p.rates.stfi = weightedRate("stfi", "totalSI", p.rates.stfi);
            p.rates.mbd = weightedRate("mbd", "mbdSI", p.rates.mbd);
            p.rates.mlop = weightedRate("mlop", "mlopSI", p.rates.mlop);
            const gstRows = rateRows.filter(x => x.gst > 0);
            if (gstRows.length) p.gstRate = gstRows[0].gst;

            locations.forEach(location => {
                location.OccupancyId = String(occupancyId);
                location.Occupancy = occupancyName;
                location.OccupancyName = occupancyName;
            });

            const setRate = (id, value) => {
                const el = document.getElementById(id);
                if (el) el.textContent = Number(value || 0).toFixed(6);
            };
            setRate("iarFireRate", p.rates.fire);
            setRate("iarEqRate", p.rates.eq);
            setRate("iarStfiRate", p.rates.stfi);
            setRate("iarMbdRate", p.rates.mbd);
            setRate("iarMlopRate", p.rates.mlop);
            setRate("iarFlopRate", p.rates.flop);

            const gstHeading = document.querySelector("#iarPremiumSummary tfoot tr:nth-child(3) td:first-child");
            if (gstHeading) gstHeading.innerHTML = `<b>+ GST ${Number(p.gstRate).toFixed(2)}%</b>`;

            this.calculatePremiumSummary();
            this.selectedOccupancy = { id: String(occupancyId), name: occupancyName };
            setStatus(" Rates and Premium Summary updated successfully.");
        } catch (error) {
            console.error("IAR occupancy rate update failed:", error);
            setStatus(` Unable to update rates: ${error.message || "Please try again."}`);
            // Keep the last valid selection if the API fails.
            if (select && this.selectedOccupancy?.id) select.value = this.selectedOccupancy.id;
        } finally {
            if (select) select.disabled = false;
        }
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

        // Premium incl. GST must always match the calculated Premium Payable.
        const premiumInclGstInput = document.getElementById("premiumInclGst");
        if (premiumInclGstInput) {
            premiumInclGstInput.value = payable.toFixed(2);
        }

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

        const capacityInput = document.getElementById("bagicCapacity");
        const capacityValue = capacityInput?.value?.trim() || "";

        // Final submit-side validation (HTML max alone can be bypassed).
        if (capacityValue !== "" &&
            (!Number.isFinite(Number(capacityValue)) ||
             Number(capacityValue) < 0 || Number(capacityValue) > 100)) {
            PortalUtils.showMessage("BAGIC Capacity must be between 0 and 100%.");
            capacityInput?.focus();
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
                },
                {
                    fieldCode: "IAR_OCCUPANCY_ID",
                    fieldValue: this.selectedOccupancy?.id || document.getElementById("iarOccupancySelect")?.value || ""
                },
                {
                    fieldCode: "IAR_OCCUPANCY_NAME",
                    fieldValue: this.selectedOccupancy?.name || document.getElementById("iarOccupancySelect")?.selectedOptions?.[0]?.text || ""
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
            // Premium incl. GST is recalculated from Premium Payable below.
            if (premiumInclGst) premiumInclGst.value = premiumField?.fieldValue || "";
            if (bagicCapacity) {
                const savedCapacity = capacityField?.fieldValue ?? "";
                const parsedCapacity = savedCapacity === "" ? null : Number(savedCapacity);
                bagicCapacity.value = parsedCapacity !== null && Number.isFinite(parsedCapacity)
                    ? String(Math.min(100, Math.max(0, parsedCapacity)))
                    : "";
            }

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
            const savedOccupancyId = findField("IAR_OCCUPANCY_ID")?.fieldValue;
            const occupancySelect = document.getElementById("iarOccupancySelect");
            if (savedOccupancyId && occupancySelect) {
                occupancySelect.value = savedOccupancyId;
                const savedOccupancyName = findField("IAR_OCCUPANCY_NAME")?.fieldValue || occupancySelect.options[occupancySelect.selectedIndex]?.text || "";
                if (occupancySelect.value) {
                    await this.applyOccupancyRates(savedOccupancyId, savedOccupancyName);
                }
            }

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

