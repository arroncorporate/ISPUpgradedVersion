// EAR (Engineering / Erection All Risk) - dynamic rendering for the Insurance Company Portal.
// Follows the PEEI / Marine modules: same #rfqView page, same response API, same Yes/No + remark flow.
// Reuses the shared element IDs inside #rfqView (iarRows, iarAddonsRows, iarClausesRows, iarSpecialConditions, ...).
//
// Slip data comes from /EngineeringAboveGenerateSlip/Data; premium inputs come from
// /EngineeringAboveRisk/Quotation and are recalculated with Engineering's own premium formula.
//
// What this module saves with the insurer's response (read back by the broker's Add To Compare page):
//   details : EAR_ADDON / EAR_CLAUSE / EAR_SPECIAL_CONDITION / EAR_DEDUCTIBLE / EAR_EXCLUSION   (keys ADDON_n, CLAUSE_n, SPECIAL_n, DEDUCTIBLE_n, EXCLUSION_n)
//   fields  : EAR_DISCOUNT, NET_PREMIUM, GST_AMOUNT, PREMIUM_PAYABLE, PREMIUM_INCL_GST, BAGIC_CAPACITY,
//             EAR_OCCUPANCY_ID_n / EAR_OCCUPANCY_NAME_n (the occupancy the insurer selected for location n - same idea as IAR_OCCUPANCY_ID / _NAME)
window.ProductEAR = {
    async render(record, detail) {
        this.currentRecord = record;
        const U = PortalUtils;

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
        const multi = value => U.esc(text(value)).replace(/\r?\n/g, "<br>");
        const num = v => {
            const parsed = Number(String(v ?? "").replace(/,/g, ""));
            return Number.isFinite(parsed) ? parsed : 0;
        };
        const money = v => new Intl.NumberFormat("en-IN", { maximumFractionDigits: 2 }).format(num(v));
        const unwrap = response => response?.data ?? response?.Data ?? response;

        let originalModel = null;
        let calculationWarning = "";
        try {
            const params = new URLSearchParams({
                quoteId: String(record.quoteId || 0),
                quotationId: String(record.quotationId || 0),
                productId: String(record.productId || 0)
            });
            originalModel = unwrap(await PortalApi.get(`/EngineeringAboveRisk/Quotation?${params}`));
            const modelError = get(originalModel, "errorMessage") ||
                (get(originalModel, "success") === false ? get(originalModel, "message") : "");
            if (!originalModel || modelError || get(originalModel, "success") === false) {
                throw new Error(modelError || "Engineering quotation inputs were not returned.");
            }
        } catch (error) {
            calculationWarning = error?.message || "Engineering premium calculation inputs could not be loaded.";
            console.error("Engineering quotation inputs could not be loaded:", error);
        }
        this.currentDetail = detail;
        this.originalModel = originalModel;

        const slipLocations = asArray(get(detail, "locations"));
        const modelLocations = asArray(get(originalModel, "locations"));
        const locations = modelLocations.length ? modelLocations : slipLocations;
        const locationPremiumRows = modelLocations.map((location, index) => ({
            source: location,
            slip: slipLocations[index] || {},
            calc: this.calculateLocationPremium(location, num(get(originalModel, "policyPeriod")), num(get(originalModel, "gstRate")) || 18)
        }));
        this.locationPremiumRows = locationPremiumRows;
        const totalSI = num(get(originalModel, "totalSumInsured")) || num(get(detail, "totalSI")) ||
            locations.reduce((sum, location) => sum + num(get(location, "totalSI")), 0);
        const gstRate = num(get(originalModel, "gstRate")) || 18;
        this.currentSlipLocations = slipLocations;
        this.currentTotalSI = totalSI;
        this.currentGstRate = gstRate;

        const quoteNumber = String(get(detail, "uniqueNumber", "quoteNumber") || record.quoteNumber || "").trim();
        const insuredName = String(get(detail, "insuredName") || get(originalModel, "insuredName") || record.customer || "").trim();
        const policyPeriod = String(get(detail, "policyPeriod") || record.period || "").trim();

        const setText = (id, value) => {
            const el = document.getElementById(id);
            if (el) el.textContent = value;
        };
        setText("rfqNo", quoteNumber || "-");
        setText("customerName", insuredName || "-");
        setText("iarReceivedDate", record.received || get(detail, "sentDate") || "-");
        setText("iarPolicyPeriod", policyPeriod || "-");
        document.getElementById("iarOccupancySection")?.setAttribute("hidden", "");

        const notice = document.getElementById("earCalculationNoticeView");
        if (notice) {
            notice.textContent = locationPremiumRows.length ? "" : (calculationWarning || "Engineering location calculation inputs are unavailable; showing saved quotation details where provided.");
            notice.hidden = locationPremiumRows.length > 0;
        }

        this.responseItems = [];
        const occupancyEntries = locations.length
            ? locations.map((location, index) => ({
                label: locations.length > 1 ? `Location ${get(location, "locationNo") || index + 1}` : "Occupancy",
                value: String(get(location, "occupancy") || "").trim()
            }))
            : String(get(detail, "occupancy") || "").split(/\r?\n/).map(value => value.trim()).filter(Boolean)
                .map((value, index, values) => ({ label: values.length > 1 ? `Location ${index + 1}` : "Occupancy", value }));
        if (!occupancyEntries.length) occupancyEntries.push({ label: "Occupancy", value: "" });
        const occupancySection = document.getElementById("earOccupancySection");
        const occupancyControls = document.getElementById("earOccupancyControls");
        document.querySelectorAll('[id^="earOccupancyOptions"]').forEach(panel => {
            panel._earCleanup?.();
            panel.remove();
        });
        if (occupancyControls) {
            occupancyControls.innerHTML = occupancyEntries.map((entry, index) => {
                const suffix = String(index + 1);
                const selectId = `earOccupancySelect${suffix}`;
                const searchId = `earOccupancySearch${suffix}`;
                const label = occupancyEntries.length === 1 ? "Select Occupancy" : `Select Occupancy - ${entry.label}`;
                return `
                    <div style="margin-bottom:8px;">
                        <label for="${searchId}" style="display:block;font-weight:600;margin-bottom:6px;">${U.esc(label)}</label>
                        <select id="${selectId}" class="iar-discount-input ear-occupancy-select" size="1"
                                data-selected-occupancy="${U.esc(entry.value)}">
                            <option value="">Loading occupancy list...</option>
                        </select>
                    </div>`;
            }).join("");
        }

        // ---------- 1. RFQ-EAR details ----------
        const items = [
            ["Name of Insured", insuredName],
            ["Address", get(detail, "address") || get(originalModel, "address")],
            ["Type of Policy", get(detail, "policyType")],
            ["Policy Period", policyPeriod],
            ["Project Period", get(detail, "projectPeriod") || get(originalModel, "policyPeriod")],
            ["Project Description", get(detail, "projectDescription") || get(originalModel, "projectDescription")],
            ["Project Cost (INR)", num(get(detail, "projectCost")) > 0 ? money(get(detail, "projectCost")) : ""],
            ["Sum Insured (Bifurcation in Annexure) (INR)", totalSI > 0 ? money(totalSI) : ""]
        ];
        document.getElementById("iarRows").innerHTML =
            items.map((item, index) => `
                <tr>
                    <td class="num">${index + 1}</td>
                    <td class="particular">${U.esc(item[0])}</td>
                    <td>${item[2] ? item[1] : multi(item[1])}</td>
                </tr>
            `).join("");
        await this.loadOccupancyDropdown();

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
        const specials = asArray(get(detail, "specialConditions")).map(x => String(x ?? "").trim()).filter(Boolean);
        const normalizeDeductibles = values => asArray(values).map(d => {
            if (typeof d === "string") return { description: d.trim(), value: "" };
            return {
                description: String(get(d, "description", "deductible", "name") || "").trim(),
                value: String(get(d, "value", "deductibleValue") || "").trim()
            };
        }).filter(d => d.description);
        const deductibles = normalizeDeductibles(get(detail, "deductibles"));
        if (!deductibles.length) {
            deductibles.push(...normalizeDeductibles(get(originalModel, "deductibles")));
        }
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

        document.getElementById("iarDeductiblesRows").innerHTML =
            deductibles.map((deductible, i) => `
                <tr>
                    <td class="num">${i + 1}</td>
                    <td>${U.esc(deductible.description)}</td>
                    <td>${U.esc(deductible.value || "-")}</td>
                    ${U.responseCells("earDeductible", i)}
                </tr>`).join("") ||
            `<tr><td colspan="5">No deductible details were returned with this quotation.</td></tr>`;

        const subHeading = label => `<tr><td colspan="3"><strong>${U.esc(label)}</strong></td></tr>`;
        let conditionRows = "";
        if (specials.length) {
            conditionRows += subHeading("Special Conditions") + specials.map((line, i) => `
                <tr>
                    <td>${multi(line)}</td>
                    ${U.responseCells("earSpecial", i)}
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

        // ---------- 6. Annexure - Engineering locations, detail rows and premium calculations ----------
        const annexureTable = document.getElementById("annexureTable");
        annexureTable?.querySelector("thead")?.replaceChildren();
        if (annexureTable?.querySelector("thead")) {
            annexureTable.querySelector("thead").innerHTML = `
                <tr>
                    <th>Sr. No.</th>
                    <th>Company / Insured</th>
                    <th>Occupancy</th>
                    <th>State</th>
                    <th>EQ Zone</th>
                    <th>Total Sum Insured (&#8377;)</th>
                </tr>`;
        }
        const displayLocations = locations.map((location, index) => ({ location, slip: slipLocations[index] || {} }));
        document.getElementById("annexureRows").innerHTML = displayLocations.length
            ? displayLocations.map(({ location, slip }, index) => `
                <tr>
                    <td>${U.esc(text(get(location, "locationNo") ?? get(slip, "locationNo") ?? index + 1))}</td>
                    <td>${U.esc(text(get(location, "companyName") || get(slip, "companyName")))}</td>
                    <td>${U.esc(text(get(location, "occupancy") || get(slip, "occupancy")))}</td>
                    <td>${U.esc(text(get(location, "stateName") || get(slip, "stateName")))}</td>
                    <td>${U.esc(text(get(location, "eqZone") || get(slip, "eqZone")))}</td>
                    <td>${money(get(location, "totalSI") ?? get(slip, "totalSI"))}</td>
                </tr>`).join("") + `
                <tr>
                    <td colspan="5"><strong>TOTAL</strong></td>
                    <td><strong>${money(totalSI)}</strong></td>
                </tr>`
            : `<tr><td colspan="6">No insured locations are recorded for this quotation.</td></tr>`;

        this.renderLocationPremiumDetails(locationPremiumRows, asArray(get(originalModel, "occupancies")));
        const projectGroups = asArray(get(detail, "projects")).filter(group => {
            const projectName = String(get(group, "projectName") || "").trim().toLowerCase();
            return !projectName || !locationPremiumRows.some(({ source }) =>
                String(get(source, "projectName") || "").trim().toLowerCase() === projectName &&
                asArray(get(source, "detailRows")).length > 0);
        });
        this.renderProjects(projectGroups, money, text);
        const premiumSummary = document.getElementById("iarPremiumSummary");
        if (premiumSummary && occupancySection) {
            premiumSummary.insertAdjacentElement("beforebegin", occupancySection);
            occupancySection.removeAttribute("hidden");
        }

        // ---------- 6A. Premium Summary ----------
        this.renderPremiumSummary(detail, totalSI, locationPremiumRows, gstRate);

        // ---------- 7. Response footer (Premium incl. GST, Capacity, Overall Remark) ----------
        this.ensureFooter();
        ["premiumInclGst", "bagicCapacity", "overallRemark"].forEach(id => {
            const el = document.getElementById(id);
            if (el) el.value = "";
        });
        const premiumInclGstInput = document.getElementById("premiumInclGst");
        if (premiumInclGstInput) premiumInclGstInput.readOnly = false;     // editable only when the summary could not be calculated

        await this.loadSavedResponse(record.assignmentId);
        this.calculatePremiumSummary();     // Premium incl. GST = Premium Payable (as in IAR)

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
                                <td>${U.esc(String(get(r, "heading") || get(r, "particulars") || get(r, "description") || get(r, "name") || get(group, "projectName") || "-"))}</td>
                                <td>${money(get(r, "amount"))}</td>
                                <td>${U.esc(String(get(r, "remarks") ?? ""))}</td>
                            </tr>`).join("")}
                    </tbody>
                </table>
            </div>`).join("");
    },

    calculateLocationPremium(location, policyPeriod, gstRate) {
        const get = (obj, ...keys) => {
            if (!obj || typeof obj !== "object") return null;
            for (const candidate of keys) {
                const key = Object.keys(obj).find(name => name.toLowerCase() === candidate.toLowerCase());
                if (key && obj[key] !== null && obj[key] !== undefined) return obj[key];
            }
            return null;
        };
        const num = value => {
            const parsed = Number(String(value ?? "").replace(/,/g, ""));
            return Number.isFinite(parsed) ? parsed : 0;
        };
        const enabled = value => value === true || value === 1 || String(value).toLowerCase() === "true";
        const period = num(policyPeriod);
        const totalSI = num(get(location, "totalSI"));
        const pc10Months = period > 12 ? 10 : period > 2 ? period - 2 : 0;
        const pc24Months = period > 12 ? period - 12 : 0;
        const rateFMonth = num(get(location, "rateFMonth"));
        const rateTenMonth = num(get(location, "rateTenMonth"));
        const rate24Month = num(get(location, "rate24Month"));
        const discount = num(get(location, "discount"));
        const fMonthTotal = rateFMonth;
        const tenMonthTotal = pc10Months * rateTenMonth;
        const t24MonthTotal = pc24Months * rate24Month;
        const basicRate = fMonthTotal + tenMonthTotal + t24MonthTotal;
        const discountAmt = basicRate * discount / 100;
        const rateAfterDiscount = basicRate - discountAmt;
        const basicPremium = totalSI * rateAfterDiscount / 100;
        const stfiChecked = get(location, "stfiChecked") === null
            ? num(get(location, "stfiAmt")) > 0
            : enabled(get(location, "stfiChecked"));
        const eqChecked = get(location, "eqChecked") === null
            ? num(get(location, "eqAmt")) > 0
            : enabled(get(location, "eqChecked"));
        const stfiRate = num(get(location, "stfiRate"));
        const eqRate = num(get(location, "eqRate"));
        const stfiAmt = totalSI * (stfiChecked ? stfiRate : 0) / 1000;
        const eqAmt = totalSI * (eqChecked ? eqRate : 0) / 1000;
        const natcatTotal = basicPremium + stfiAmt + eqAmt;
        const natcatDiscount = num(get(location, "natcatDiscount"));
        const natcatDiscountAmt = natcatTotal * natcatDiscount / 100;
        const afterNatcat = natcatTotal - natcatDiscountAmt;
        const escalation = num(get(location, "escalation"));
        const escalationAmt = totalSI * escalation / 100;
        const escalationTotal = totalSI + escalationAmt;
        const terrorismEnabled = get(location, "terrorism500") === null
            ? num(get(location, "terrorismAmt")) > 0
            : enabled(get(location, "terrorism500"));
        const terrorismSlabs = [[0, 500, 0.21], [500, 1000, 0.18], [1000, 1500, 0.18], [1500, 2500, 0.13], [2500, 5000, 0.09], [5000, 10000, 0.07], [10000, Infinity, 0.05]];
        const escalationCr = escalationTotal / 10000000;
        const terrorismRate = (0.21 / 12) * period;
        let terrorismAmt = 0;
        if (terrorismEnabled) {
            terrorismSlabs.forEach(slab => {
                if (escalationCr > slab[0]) {
                    const rupees = (Math.min(escalationCr, slab[1]) - slab[0]) * 10000000;
                    const rate = (slab[2] / 12) * period;
                    terrorismAmt += Math.round(rupees * rate / 1000);
                }
            });
        }
        const longTermDiscount = num(get(location, "longTermDiscount"));
        const longTermAmt = terrorismAmt * longTermDiscount / 100;
        const totalPremium = afterNatcat + terrorismAmt - longTermAmt;
        const taxRate = num(gstRate) || 18;
        const gstAmt = totalPremium * taxRate / 100;
        const finalPremium = totalPremium + gstAmt;
        const installOption = String(get(location, "installOption") || "no-installment");
        const noOfInstallment = installOption === "quarterly" ? 4 : installOption === "half-yearly" ? 2 : 1;
        const firstInstallment = finalPremium / noOfInstallment;

        return {
            period, totalSI, pc10Months, pc24Months, rateFMonth, rateTenMonth, rate24Month,
            fMonthTotal, tenMonthTotal, t24MonthTotal, basicRate, discount, discountAmt,
            rateAfterDiscount, basicPremium, stfiChecked, stfiRate, stfiAmt,
            eqChecked, eqRate, eqAmt, natcatTotal, natcatDiscount, natcatDiscountAmt,
            afterNatcat, escalation, escalationAmt, escalationTotal, terrorismEnabled,
            terrorismRate, terrorismAmt, longTermDiscount, longTermAmt, totalPremium, taxRate, gstAmt,
            finalPremium, installOption, noOfInstallment, firstInstallment,
            otherInstallment: noOfInstallment > 1 ? firstInstallment : 0
        };
    },

    renderLocationPremiumDetails(locationRows, occupancyLookups) {
        const host = document.getElementById("earLocationPremiumDetails");
        if (!host) return;

        const U = PortalUtils;
        const get = (obj, ...keys) => {
            if (!obj || typeof obj !== "object") return null;
            for (const candidate of keys) {
                const key = Object.keys(obj).find(name => name.toLowerCase() === candidate.toLowerCase());
                if (key && obj[key] !== null && obj[key] !== undefined) return obj[key];
            }
            return null;
        };
        const num = value => {
            const parsed = Number(String(value ?? "").replace(/,/g, ""));
            return Number.isFinite(parsed) ? parsed : 0;
        };
        const money = value => num(value).toLocaleString("en-IN", { maximumFractionDigits: 2 });
        const rate = value => num(value).toLocaleString("en-IN", { maximumFractionDigits: 3 });
        const optionValues = (Array.isArray(occupancyLookups) ? occupancyLookups : []).map(item => {
            if (typeof item === "string") return { value: item, label: item };
            const value = get(item, "value", "id", "text", "name") ?? "";
            const label = get(item, "text", "name") ?? value;
            return { value: String(value), label: String(label) };
        }).filter(option => option.value && option.label);

        if (!locationRows.length) {
            host.innerHTML = "";
            host.hidden = true;
            return;
        }

        host.hidden = false;
        host.innerHTML = locationRows.map(({ source, slip, calc }, index) => {
            const locationNo = get(source, "locationNo") ?? get(slip, "locationNo") ?? index + 1;
            const occupancy = String(get(source, "occupancy") ?? get(slip, "occupancy") ?? "").trim();
            const hasOccupancyOption = optionValues.some(option => option.value === occupancy || option.label === occupancy);
            const options = optionValues.map(option => `
                <option value="${U.esc(option.value)}"${option.value === occupancy || option.label === occupancy ? " selected" : ""}>${U.esc(option.label)}</option>`).join("");
            const occupancyControl = occupancy
                ? `<select class="iar-input" disabled aria-label="Saved Engineering occupancy">
                       ${hasOccupancyOption ? options : `<option value="${U.esc(occupancy)}" selected>${U.esc(occupancy)}</option>${options}`}
                   </select>`
                : `<span>-</span>`;
            const detailRows = Array.isArray(get(source, "detailRows")) ? get(source, "detailRows") : [];
            const projectName = get(source, "projectName") || get(slip, "projectName") || "-";
            const inputRows = [
                ["Sum Insured", money(calc.totalSI)],
                ["Project Period (months)", calc.period],
                ["Rate for First Month", rate(calc.rateFMonth)],
                ["First Month Rate Total", rate(calc.fMonthTotal)],
                ["10-Month Count", calc.pc10Months],
                ["Rate for 10-Month Period", rate(calc.rateTenMonth)],
                ["10-Month Rate Total", rate(calc.tenMonthTotal)],
                ["24-Month Count", calc.pc24Months],
                ["Rate for 24-Month Period", rate(calc.rate24Month)],
                ["24-Month Rate Total", rate(calc.t24MonthTotal)],
                ["Basic Rate", rate(calc.basicRate)],
                ["Discount (%)", rate(calc.discount)],
                ["Discount Amount", money(calc.discountAmt)],
                ["Rate After Discount", rate(calc.rateAfterDiscount)],
                ["Basic Premium (EAR)", money(calc.basicPremium)],
                ["STFI Selected / Rate / Premium", `${calc.stfiChecked ? "Yes" : "No"} / ${rate(calc.stfiRate)} / ${money(calc.stfiAmt)}`],
                ["Earthquake Selected / Rate / Premium", `${calc.eqChecked ? "Yes" : "No"} / ${rate(calc.eqRate)} / ${money(calc.eqAmt)}`],
                ["NatCat Premium", money(calc.natcatTotal)],
                ["NatCat Discount (%)", rate(calc.natcatDiscount)],
                ["NatCat Discount Amount", money(calc.natcatDiscountAmt)],
                ["Premium After NatCat Discount", money(calc.afterNatcat)],
                ["Escalation (%)", rate(calc.escalation)],
                ["Escalation Amount", money(calc.escalationAmt)],
                ["Sum Insured for Terrorism Calculation", money(calc.escalationTotal)],
                ["Terrorism Rate for Project Period", rate(calc.terrorismRate)],
                ["Terrorism Selected / Premium", `${calc.terrorismEnabled ? "Yes" : "No"} / ${money(calc.terrorismAmt)}`],
                ["Long-Term Discount (%)", rate(calc.longTermDiscount)],
                ["Long-Term Discount Amount", money(calc.longTermAmt)],
                ["Premium Before GST", money(calc.totalPremium)],
                [`GST (${rate(calc.taxRate)}%)`, money(calc.gstAmt)],
                ["Final Premium", money(calc.finalPremium)],
                ["Installment Option / Count", `${calc.installOption} / ${calc.noOfInstallment}`],
                ["First Installment", money(calc.firstInstallment)],
                ["Other Installment", money(calc.otherInstallment)]
            ];
            return `
                <section class="ear-location-card">
                    <div class="section-title">LOCATION ${U.esc(String(locationNo))} - ${U.esc(String(projectName))}</div>
                    <div style="display:grid;grid-template-columns:repeat(auto-fit,minmax(180px,1fr));gap:10px;padding:12px;">
                        <div><strong>Company / Insured</strong><br>${U.esc(String(get(source, "companyName") || get(slip, "companyName") || "-"))}</div>
                        <div><strong>Occupancy</strong><br>${occupancyControl}</div>
                        <div><strong>State</strong><br>${U.esc(String(get(source, "stateName") || get(slip, "stateName") || "-"))}</div>
                        <div><strong>District</strong><br>${U.esc(String(get(source, "districtName") || get(slip, "districtName") || "-"))}</div>
                        <div><strong>EQ Zone</strong><br>${U.esc(String(get(source, "eqZone") || get(slip, "eqZone") || "-"))}</div>
                    </div>
                    <div class="table-wrap">
                        <table class="iar-premium-table">
                            <thead><tr><th>Engineering Premium Calculation</th><th class="text-end">Value</th></tr></thead>
                            <tbody>${inputRows.map(([label, value]) => `<tr><td>${U.esc(String(label))}</td><td class="text-end">${U.esc(String(value))}</td></tr>`).join("")}</tbody>
                        </table>
                    </div>
                    ${detailRows.length ? `
                    <div class="section-title">LOCATION ${U.esc(String(locationNo))} PROJECT DETAILS</div>
                    <div class="table-wrap"><table class="iar-premium-table">
                        <thead><tr><th>Sr. No.</th><th>Heading</th><th>Amount (INR Cr.)</th><th>Remarks</th></tr></thead>
                        <tbody>${detailRows.map(row => `
                            <tr${get(row, "isTotal") ? ' style="font-weight:700"' : ""}>
                                <td>${U.esc(String(get(row, "sr") ?? ""))}</td>
                                <td>${U.esc(String(get(row, "heading") ?? ""))}</td>
                                <td class="text-end">${money(get(row, "amount"))}</td>
                                <td>${U.esc(String(get(row, "remarks") ?? ""))}</td>
                            </tr>`).join("")}</tbody>
                    </table></div>` : ""}
                </section>`;
        }).join("");
    },

    // The insurer-entered discount is applied to Engineering's calculated premium before GST.
    renderPremiumSummary(detail, totalSI, locationRows, gstRate) {
        const host = document.getElementById("iarPremiumSummary");
        if (!host) return;

        this.premiumOriginal = null;
        this.premiumResponseFields = [];
        host.innerHTML = "";

        const num = value => {
            const parsed = Number(String(value ?? "").replace(/,/g, ""));
            return Number.isFinite(parsed) ? parsed : 0;
        };
        const get = (obj, key) => {
            const property = Object.keys(obj || {}).find(name => name.toLowerCase() === key.toLowerCase());
            return property ? obj[property] : null;
        };
        const rows = Array.isArray(locationRows) ? locationRows : [];
        const firstLoc = rows[0] || {};
        const firstCalc = firstLoc.calc || {};
        const firstSrc = firstLoc.source || {};
        const total = field => rows.reduce((sum, row) => sum + num(row.calc?.[field]), 0);
        const fallbackNet = num(get(detail, "totalPremiumBeforeGST"));
        const fallbackGst = num(get(detail, "totalGST"));
        const net = rows.length ? total("totalPremium") : fallbackNet;
        const effectiveGstRate = num(gstRate) || (fallbackNet > 0 ? Math.round((fallbackGst / fallbackNet * 100 + Number.EPSILON) * 100) / 100 : 18) || 18;

        if (!(totalSI > 0) || !(net > 0)) {
            host.innerHTML = `<div class="notice">Original Engineering premium details could not be loaded. Please verify the quotation.</div>`;
            return;
        }

        const si = rows.length ? total("totalSI") : totalSI;
        const period = num(firstCalc.period) || num(get(this.originalModel, "policyPeriod")) || 12;
        const pc10Months = num(firstCalc.pc10Months);
        const pc24Months = num(firstCalc.pc24Months);
        const rateFMonth = num(firstCalc.rateFMonth);
        const rateTenMonth = num(firstCalc.rateTenMonth);
        const rate24Month = num(firstCalc.rate24Month);
        const discount = num(firstCalc.discount);
        const stfiChecked = rows.length ? rows.some(r => r.calc?.stfiChecked) : num(get(detail, "totalSTFI")) > 0;
        const eqChecked = rows.length ? rows.some(r => r.calc?.eqChecked) : num(get(detail, "totalEQ")) > 0;
        const stfiRate = num(firstCalc.stfiRate);
        const eqRate = num(firstCalc.eqRate);
        const zone = String(get(firstSrc, "eqZone") || get(firstLoc.slip, "eqZone") || "").trim();
        const natcatDiscount = num(firstCalc.natcatDiscount);
        const escalation = num(firstCalc.escalation);
        const terrorismEnabled = rows.length ? rows.some(r => r.calc?.terrorismEnabled) : num(get(detail, "totalTerrorism")) > 0;
        const terrorismRate = num(firstCalc.terrorismRate);
        const longTermDiscount = num(firstCalc.longTermDiscount);

        const inpStyle = 'style="width:92px;text-align:right;padding:4px 8px;border:1px solid #cbd5e1;border-radius:4px;"';
        host.innerHTML = `
          <div class="section-title">PREMIUM CALCULATION</div>
          <div class="table-wrap">
            <table class="iar-premium-table">
              <thead>
                <tr>
                  <th>Errection All Risk</th>
                  <th class="text-end">Month</th>
                  <th class="text-end">Rate Per Month</th>
                  <th class="text-end">Rate As per Project Period</th>
                </tr>
              </thead>
              <tbody>
                <tr>
                  <td>Rate for 1st Month + 1 month testing</td>
                  <td class="text-end">1 + 1</td>
                  <td class="text-end"><input id="earRateFMonth" type="number" step="0.001" min="0" value="${rateFMonth.toFixed(3)}" ${inpStyle}></td>
                  <td id="earFMonthTotal" class="text-end">0.000</td>
                </tr>
                <tr>
                  <td>Rate for 1 month or part thereof, for subsequent 10 months</td>
                  <td class="text-end">${pc10Months}</td>
                  <td class="text-end"><input id="earRateTenMonth" type="number" step="0.001" min="0" value="${rateTenMonth.toFixed(3)}" ${inpStyle}></td>
                  <td id="earTenMonthTotal" class="text-end">0.000</td>
                </tr>
                <tr>
                  <td>Rate for 1 month or part thereof, for period exceeding 12 months</td>
                  <td class="text-end">${pc24Months}</td>
                  <td class="text-end"><input id="earRate24Month" type="number" step="0.001" min="0" value="${rate24Month.toFixed(3)}" ${inpStyle}></td>
                  <td id="ear24MonthTotal" class="text-end">0.000</td>
                </tr>
                <tr>
                  <td colspan="3"><b>Basic EAR rate for months</b></td>
                  <td id="earBasicRate" class="text-end"><b>0.000</b></td>
                </tr>
                <tr>
                  <td colspan="2"><b>Discount</b></td>
                  <td class="text-end"><input id="earDiscount" class="iar-discount-input" type="number" min="0" max="100" step="0.01" value="${discount}" ${inpStyle}> %</td>
                  <td id="earDiscountAmount" class="text-end">0.000</td>
                </tr>
                <tr>
                  <td colspan="3"><b>Rate After Discount</b></td>
                  <td id="earRateAfterDiscount" class="text-end"><b>0.000</b></td>
                </tr>
                <tr style="background:#f8fafc;font-weight:700;">
                  <td></td>
                  <td class="text-end">Sum Insured</td>
                  <td class="text-end">Rate/Per Mille</td>
                  <td class="text-end">Premium Amt</td>
                </tr>
                <tr>
                  <td><b>Basic EAR Premium</b></td>
                  <td class="text-end">${si.toFixed(2)}</td>
                  <td id="earBasicPremiumRate" class="text-end">0.000</td>
                  <td id="earBasicPremium" class="text-end">0.00</td>
                </tr>
                <tr>
                  <td colspan="3"><b>Total EAR Premium</b></td>
                  <td id="earTotalEarPremium" class="text-end"><b>0.00</b></td>
                </tr>
                <tr>
                  <td colspan="2">STFI Premium</td>
                  <td class="text-end"><input id="earStfiRate" type="number" step="0.001" min="0" value="${stfiRate.toFixed(3)}" ${inpStyle}></td>
                  <td id="earStfiPremium" class="text-end">0.00</td>
                </tr>
                <tr>
                  <td colspan="2">Earthquake - Zone${zone ? " " + PortalUtils.esc(zone) : ""}</td>
                  <td id="earEqRate" class="text-end">${eqRate.toFixed(3)}</td>
                  <td id="earEqPremium" class="text-end">0.00</td>
                </tr>
                <tr>
                  <td colspan="3"><b>Total Premium NATCAT</b></td>
                  <td id="earNatcatTotal" class="text-end"><b>0.00</b></td>
                </tr>
                <tr>
                  <td colspan="2"><b>Discount on NATCAT</b></td>
                  <td class="text-end"><input id="earNatcatDiscount" type="number" min="0" max="100" step="0.01" value="${natcatDiscount}" ${inpStyle}> %</td>
                  <td id="earNatcatDiscountAmt" class="text-end">0.00</td>
                </tr>
                <tr>
                  <td colspan="3"><b>Premium After NATCAT discount</b></td>
                  <td id="earAfterNatcat" class="text-end"><b>0.00</b></td>
                </tr>
                <tr style="background:#f8fafc;font-weight:700;">
                  <td></td>
                  <td class="text-end">Escalation</td>
                  <td class="text-end">Amount</td>
                  <td class="text-end">Total</td>
                </tr>
                <tr>
                  <td><b>Terrorism Sum Insured Including Escalation @ :</b></td>
                  <td class="text-end">${escalation} %</td>
                  <td id="earEscalationAmt" class="text-end">0.00</td>
                  <td id="earEscalationTotal" class="text-end">0.00</td>
                </tr>
                <tr>
                  <td colspan="4"><b>Terrorism Premium Calculation</b></td>
                </tr>
                <tr>
                  <td colspan="2">Terrorism Premium Up to INR 500 crores</td>
                  <td id="earTerrorismRate" class="text-end">${terrorismRate.toFixed(3)}</td>
                  <td id="earTerrorismAmt" class="text-end">0.00</td>
                </tr>
                <tr>
                  <td colspan="2"><b>Less : Long Term Discount</b></td>
                  <td class="text-end"><input id="earLongTermDiscount" type="number" min="0" max="100" step="0.01" value="${longTermDiscount}" ${inpStyle}> %</td>
                  <td id="earLongTermAmt" class="text-end">0.00</td>
                </tr>
              </tbody>
              <tfoot>
                <tr class="iar-total-row"><td colspan="3"><b>Total Premium</b></td><td id="earNetPremium" class="text-end"><b>0.00</b></td></tr>
                <tr><td colspan="3">Add: GST ${effectiveGstRate.toFixed(0)}%</td><td id="earGst" class="text-end">0.00</td></tr>
                <tr class="iar-grand-total"><td colspan="3"><b>Final Premium</b></td><td id="earPayable" class="text-end"><b>0.00</b></td></tr>
              </tfoot>
            </table>
          </div>`;

        this.premiumOriginal = {
            totalSI: si, period, pc10Months, pc24Months,
            stfiChecked, eqChecked, eqRate,
            escalation, terrorismEnabled, terrorismRate,
            gstRate: effectiveGstRate
        };
        this.calculatePremiumSummary();
        ["earRateFMonth", "earRateTenMonth", "earRate24Month", "earDiscount", "earStfiRate", "earNatcatDiscount", "earLongTermDiscount"]
            .forEach(id => document.getElementById(id)?.addEventListener("input", () => this.calculatePremiumSummary()));
    },

    calculatePremiumSummary() {
        const p = this.premiumOriginal;
        if (!p) return;

        const r2 = v => Math.round((v + Number.EPSILON) * 100) / 100;
        const put2 = (id, v) => { const el = document.getElementById(id); if (el) el.textContent = r2(v).toFixed(2); };
        const put3 = (id, v) => { const el = document.getElementById(id); if (el) el.textContent = Number(v).toFixed(3); };
        const getVal = (id, fallback = 0) => {
            const v = Number(document.getElementById(id)?.value);
            return Number.isFinite(v) && v >= 0 ? v : fallback;
        };

        const rateFMonth = getVal("earRateFMonth");
        const rateTenMonth = getVal("earRateTenMonth");
        const rate24Month = getVal("earRate24Month");
        const discount = Math.min(100, getVal("earDiscount"));
        const stfiRate = getVal("earStfiRate");
        const natcatDiscount = Math.min(100, getVal("earNatcatDiscount"));
        const longTermDiscount = Math.min(100, getVal("earLongTermDiscount"));

        const fMonthTotal = rateFMonth;
        const tenMonthTotal = p.pc10Months * rateTenMonth;
        const t24MonthTotal = p.pc24Months * rate24Month;
        const basicRate = fMonthTotal + tenMonthTotal + t24MonthTotal;
        const discountAmt = basicRate * discount / 100;
        const rateAfterDiscount = basicRate - discountAmt;
        const basicPremium = r2(p.totalSI * rateAfterDiscount / 100);

        const stfiAmt = r2(p.totalSI * (p.stfiChecked ? stfiRate : 0) / 1000);
        const eqAmt = r2(p.totalSI * (p.eqChecked ? p.eqRate : 0) / 1000);
        const natcatTotal = r2(basicPremium + stfiAmt + eqAmt);
        const natcatDiscountAmt = r2(natcatTotal * natcatDiscount / 100);
        const afterNatcat = r2(natcatTotal - natcatDiscountAmt);

        const escalationAmt = r2(p.totalSI * p.escalation / 100);
        const escalationTotal = r2(p.totalSI + escalationAmt);
        const terrorismSlabs = [[0, 500, 0.21], [500, 1000, 0.18], [1000, 1500, 0.18], [1500, 2500, 0.13], [2500, 5000, 0.09], [5000, 10000, 0.07], [10000, Infinity, 0.05]];
        const escalationCr = escalationTotal / 10000000;
        let terrorismAmt = 0;
        if (p.terrorismEnabled) {
            terrorismSlabs.forEach(slab => {
                if (escalationCr > slab[0]) {
                    const rupees = (Math.min(escalationCr, slab[1]) - slab[0]) * 10000000;
                    const rate = (slab[2] / 12) * p.period;
                    terrorismAmt += Math.round(rupees * rate / 1000);
                }
            });
        }
        const longTermAmt = r2(terrorismAmt * longTermDiscount / 100);
        const net = r2(afterNatcat + terrorismAmt - longTermAmt);
        const gst = r2(net * p.gstRate / 100);
        const payable = r2(net + gst);

        put3("earFMonthTotal", fMonthTotal);
        put3("earTenMonthTotal", tenMonthTotal);
        put3("ear24MonthTotal", t24MonthTotal);
        put3("earBasicRate", basicRate);
        put3("earDiscountAmount", discountAmt);
        put3("earRateAfterDiscount", rateAfterDiscount);
        put3("earBasicPremiumRate", rateAfterDiscount);
        put2("earBasicPremium", basicPremium);
        put2("earTotalEarPremium", basicPremium);
        put2("earStfiPremium", stfiAmt);
        put2("earEqPremium", eqAmt);
        put2("earNatcatTotal", natcatTotal);
        put2("earNatcatDiscountAmt", natcatDiscountAmt);
        put2("earAfterNatcat", afterNatcat);
        put2("earEscalationAmt", escalationAmt);
        put2("earEscalationTotal", escalationTotal);
        put2("earTerrorismAmt", terrorismAmt);
        put2("earLongTermAmt", longTermAmt);
        put2("earNetPremium", net);
        put2("earGst", gst);
        put2("earPayable", payable);

        const premiumInclGstInput = document.getElementById("premiumInclGst");
        if (premiumInclGstInput) {
            premiumInclGstInput.readOnly = true;
            premiumInclGstInput.value = payable.toFixed(2);
        }

        this.premiumResponseFields = [
            ["EAR_RATE_FMONTH", rateFMonth],
            ["EAR_RATE_TENMONTH", rateTenMonth],
            ["EAR_RATE_24MONTH", rate24Month],
            ["EAR_BASIC_RATE", basicRate],
            ["EAR_DISCOUNT", discount],
            ["EAR_RATE_AFTER_DISCOUNT", rateAfterDiscount],
            ["EAR_BASIC_PREMIUM", basicPremium],
            ["EAR_STFI_RATE", stfiRate],
            ["EAR_STFI_PREMIUM", stfiAmt],
            ["EAR_EQ_RATE", p.eqRate],
            ["EAR_EQ_PREMIUM", eqAmt],
            ["EAR_NATCAT_DISCOUNT", natcatDiscount],
            ["EAR_AFTER_NATCAT", afterNatcat],
            ["EAR_TERRORISM_PREMIUM", terrorismAmt],
            ["EAR_LONG_TERM_DISCOUNT", longTermDiscount],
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
                    <input type="text" id="premiumInclGst" placeholder="Auto calculated from Premium Payable"
                           style="width:100%; height:38px; box-sizing:border-box; padding:6px 12px;" />
                </div>
                <div>
                    <label for="bagicCapacity">Capacity</label>
                    <input type="number" id="bagicCapacity" placeholder="Enter Capacity" min="0" max="100" step="0.01"
                           style="display:block; width:100%; max-width:100%; box-sizing:border-box; height:38px; padding:8px 10px; border:1px solid #ced4da; border-radius:4px; font:inherit;" />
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

        // Capacity must stay within 0-100%, including pasted values (same rule as the IAR page).
        const capacityInput = document.getElementById("bagicCapacity");
        if (capacityInput) {
            capacityInput.oninput = function () {
                if (this.value === "") return;
                const value = Number(this.value);
                if (!Number.isFinite(value)) this.value = "";
                else if (value > 100) this.value = "100";
                else if (value < 0) this.value = "0";
            };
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

        // The occupancy the insurer selected for each location (IAR saves IAR_OCCUPANCY_ID / IAR_OCCUPANCY_NAME).
        const occupancyFields = [];
        document.querySelectorAll(".ear-occupancy-select").forEach((select, index) => {
            const selectedOption = select.options[select.selectedIndex];
            if (!select.value) return;
            occupancyFields.push(
                { fieldCode: `EAR_OCCUPANCY_ID_${index + 1}`, fieldValue: String(select.value) },
                { fieldCode: `EAR_OCCUPANCY_NAME_${index + 1}`, fieldValue: selectedOption?.text || String(select.value) });
        });

        const overallRemark = document.getElementById("overallRemark")?.value?.trim() || "";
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
                    fieldCode: "OVERALL_REMARK",
                    fieldValue: overallRemark
                },
                ...occupancyFields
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

            try {
                localStorage.setItem("ear-rfq-response-updated", JSON.stringify({
                    quoteId: record.quoteId,
                    quotationId: record.quotationId,
                    submittedAt: Date.now()
                }));
            } catch (error) {
                console.warn("EAR response was saved, but comparison refresh could not be signaled:", error);
            }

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
            if (overallRemark) overallRemark.value = saved.overallRemark ?? saved.OverallRemark ?? "";

            const savedFields = Array.isArray(saved.fields) ? saved.fields : (Array.isArray(saved.Fields) ? saved.Fields : []);
            const findField = code => savedFields.find(
                x => String(x.fieldCode ?? x.FieldCode ?? "").toUpperCase() === code
            );
            const getFieldVal = code => {
                const f = findField(code);
                return f ? (f.fieldValue ?? f.FieldValue ?? "") : "";
            };

            const premiumInclGst = document.getElementById("premiumInclGst");
            const bagicCapacity = document.getElementById("bagicCapacity");
            if (premiumInclGst) premiumInclGst.value = getFieldVal("PREMIUM_INCL_GST");
            if (bagicCapacity) {
                const savedCapacity = getFieldVal("BAGIC_CAPACITY") || getFieldVal("CAPACITY");
                const parsedCapacity = savedCapacity === "" ? null : Number(savedCapacity);
                bagicCapacity.value = parsedCapacity !== null && Number.isFinite(parsedCapacity)
                    ? String(Math.min(100, Math.max(0, parsedCapacity)))
                    : "";
            }

            // Restore the occupancy the insurer selected for each location and apply its rates.
            const occupancySelects = Array.from(document.querySelectorAll(".ear-occupancy-select"));
            for (let index = 0; index < occupancySelects.length; index++) {
                const select = occupancySelects[index];
                const savedId = findField(`EAR_OCCUPANCY_ID_${index + 1}`)?.fieldValue;
                if (!savedId) continue;
                const savedName = findField(`EAR_OCCUPANCY_NAME_${index + 1}`)?.fieldValue || savedId;

                let option = Array.from(select.options).find(o => o.value === String(savedId));
                if (!option) {
                    option = new Option(savedName, String(savedId));
                    select.appendChild(option);
                }
                select.value = option.value;

                const search = document.getElementById(`earOccupancySearch${index + 1}`);
                if (search) search.value = option.text || savedName;

                await this.applyOccupancyRates(index, option.value, option.text || savedName);
            }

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
    },

    async loadOccupancyDropdown(selectedOccupancy) {
        const selects = Array.from(document.querySelectorAll(".ear-occupancy-select"));
        if (!selects.length) return;

        const status = document.getElementById("earOccupancyStatus");
        selects.forEach(select => {
            select.disabled = true;
            select.replaceChildren(new Option("Loading occupancy list...", ""));
        });
        if (status) status.textContent = "";

        try {
            const lookups = await PortalApi.get("/EngineeringAboveRisk/FormLookups");
            const rawList = lookups?.occupancies ?? lookups?.Occupancies ?? [];
            const options = Array.isArray(rawList)
                ? rawList.map(item => {
                    if (typeof item === "string") return { value: item, text: item };
                    const val = item?.value ?? item?.Value ?? item?.id ?? item?.Id ?? item?.text ?? item?.Text ?? item?.name ?? item?.Name ?? "";
                    const txt = item?.text ?? item?.Text ?? item?.name ?? item?.Name ?? String(val);
                    return { value: String(val), text: String(txt) };
                }).filter(option => option.value && option.text)
                : [];

            if (!options.length) throw new Error("No Engineering occupancy options were returned.");

            selects.forEach((select, index) => {
                const current = String(select.dataset.selectedOccupancy || selectedOccupancy || "").trim();
                select.replaceChildren(new Option("Select Occupancy", ""));
                options.forEach(option => select.appendChild(new Option(option.text, option.value)));

                if (current) {
                    let matched = Array.from(select.options).find(option => option.value === current || option.text === current);
                    if (!matched) {
                        matched = new Option(current, current);
                        select.appendChild(matched);
                    }
                    select.value = matched.value;
                }
                select.disabled = false;
                select.onchange = () => {
                    const selected = select.options[select.selectedIndex];
                    if (selected && selected.value) {
                        this.applyOccupancyRates(index, selected.value, selected.text);
                    }
                };
                this.setupOccupancyCombo(select, index + 1);
            });
            if (status) status.textContent = `${options.length} occupancy option(s) loaded.`;
        } catch (error) {
            console.warn("Unable to load EAR occupancy dropdown options:", error);
            selects.forEach((select, index) => {
                const current = String(select.dataset.selectedOccupancy || selectedOccupancy || "").trim();
                select.replaceChildren(new Option(current || "Unable to load occupancy list", current));
                select.disabled = true;
                this.setupOccupancyCombo(select, index + 1);
            });
            if (status) status.textContent = error.message || "Unable to load Engineering occupancy options.";
        }
    },

    setupOccupancyCombo(select, index) {
        const U = PortalUtils;
        const comboId = `earOccupancyCombo${index}`;
        const searchId = `earOccupancySearch${index}`;
        const optionsId = `earOccupancyOptions${index}`;
        let combo = document.getElementById(comboId);
        if (!combo) {
            combo = document.createElement("div");
            combo.id = comboId;
            combo.className = "iar-occupancy-combo";
            combo.innerHTML = `
                <input id="${searchId}" type="text" autocomplete="off" role="combobox"
                       aria-label="Search occupancy" aria-expanded="false" aria-controls="${optionsId}"
                       placeholder="Select or search occupancy..." />`;
            select.parentElement.insertBefore(combo, select);
        }

        let optionsPanel = document.getElementById(optionsId);
        if (!optionsPanel) {
            optionsPanel = document.createElement("div");
            optionsPanel.id = optionsId;
            optionsPanel.className = "iar-occupancy-options";
            optionsPanel.setAttribute("role", "listbox");
            optionsPanel.hidden = true;
        }
        if (optionsPanel.parentElement !== document.body) document.body.appendChild(optionsPanel);

        select.style.position = "absolute";
        select.style.width = "1px";
        select.style.height = "1px";
        select.style.opacity = "0";
        select.style.pointerEvents = "none";
        select.style.left = "-10000px";

        const search = combo.querySelector(`#${searchId}`);
        if (!search) return;
        const selectedOption = select.options[select.selectedIndex];
        search.value = selectedOption && selectedOption.value ? selectedOption.text : "";
        search.disabled = select.disabled;

        const closeOptions = () => {
            optionsPanel.hidden = true;
            search.setAttribute("aria-expanded", "false");
        };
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
        const renderOptions = filter => {
            const term = String(filter || "").trim().toLowerCase();
            const matches = [...select.options].filter(option => option.value && option.text.toLowerCase().includes(term));
            optionsPanel.innerHTML = matches.length ? matches.map(option =>
                `<button type="button" class="iar-occupancy-option" role="option" data-value="${U.esc(option.value)}">${U.esc(option.text)}</button>`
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
        optionsPanel.onclick = event => {
            const optionButton = event.target.closest(".iar-occupancy-option");
            if (!optionButton) return;
            select.value = optionButton.dataset.value;
            search.value = select.options[select.selectedIndex]?.text || "";
            closeOptions();
            select.dispatchEvent(new Event("change", { bubbles: true }));
        };
        search.onkeydown = event => {
            if (event.key === "Escape") closeOptions();
            if (event.key === "Enter") {
                event.preventDefault();
                optionsPanel.querySelector(".iar-occupancy-option")?.click();
            }
        };

        optionsPanel._earCleanup?.();
        const outsideClick = event => {
            if (!combo.contains(event.target) && !optionsPanel.contains(event.target)) closeOptions();
        };
        const reposition = () => positionOptions();
        document.addEventListener("click", outsideClick);
        window.addEventListener("scroll", reposition, true);
        window.addEventListener("resize", reposition);
        optionsPanel._earCleanup = () => {
            document.removeEventListener("click", outsideClick);
            window.removeEventListener("scroll", reposition, true);
            window.removeEventListener("resize", reposition);
        };
    },

    async applyOccupancyRates(locationIndex, occupancyId, occupancyName) {
        const status = document.getElementById("earOccupancyStatus");
        const model = this.originalModel;
        const locations = Array.isArray(model?.locations) ? model.locations : [];
        if (!locations.length) return;

        const targetLocation = locations[locationIndex] || locations[0];
        if (!targetLocation) return;

        const get = (obj, ...keys) => {
            if (!obj || typeof obj !== "object") return null;
            for (const candidate of keys) {
                const key = Object.keys(obj).find(k => k.toLowerCase() === candidate.toLowerCase());
                if (key && obj[key] !== null && obj[key] !== undefined) return obj[key];
            }
            return null;
        };

        const stateId = Number(get(targetLocation, "stateId", "state") || 0);
        const districtId = Number(get(targetLocation, "districtId", "district") || 0);
        const inceptionDate = String(get(model, "policySDate", "inceptionDate", "startDate") || "");
        const policyMonths = Number(get(model, "policyPeriod") || 12) || 12;
        const occName = String(occupancyName || occupancyId || "").trim();

        if (status) status.textContent = "Updating EAR rates and premium...";
        try {
            const query = new URLSearchParams({
                occupancy: occName,
                stateId: String(stateId),
                districtId: String(districtId),
                inceptionDate,
                policyMonths: String(policyMonths)
            });
            const num = value => {
                const parsed = Number(String(value ?? "").replace(/,/g, ""));
                return Number.isFinite(parsed) ? parsed : 0;
            };
            const rawRates = await PortalApi.get(`/EngineeringAboveRisk/LocationRates?${query.toString()}`);
            const rates = rawRates?.data ?? rawRates?.Data ?? rawRates;
            if (!rates) throw new Error("No rates returned for selected occupancy.");

            const rFMonth = num(get(rates, "rateFMonth", "RateFMonth"));
            const rTenMonth = num(get(rates, "rateTenMonth", "RateTenMonth"));
            const r24Month = num(get(rates, "rate24Month", "Rate24Month"));
            const rStfi = num(get(rates, "stfiRate", "StfiRate"));
            const rEq = num(get(rates, "eqRate", "EqRate"));
            const rZone = get(rates, "zone", "Zone");

            targetLocation.occupancy = occName;
            targetLocation.Occupancy = occName;
            targetLocation.rateFMonth = rFMonth;
            targetLocation.rateTenMonth = rTenMonth;
            targetLocation.rate24Month = r24Month;
            targetLocation.stfiRate = rStfi;
            targetLocation.eqRate = rEq;
            if (rZone) targetLocation.eqZone = String(rZone);

            const savedDiscount = document.getElementById("earDiscount")?.value ?? "0";
            const slipLocations = this.currentSlipLocations || [];
            const gstRate = this.currentGstRate || Number(get(model, "gstRate")) || 18;
            const totalSI = this.currentTotalSI || locations.reduce((s, l) => s + Number(get(l, "totalSI") || 0), 0);

            this.locationPremiumRows = locations.map((location, idx) => ({
                source: location,
                slip: slipLocations[idx] || {},
                calc: this.calculateLocationPremium(location, policyMonths, gstRate)
            }));

            this.renderLocationPremiumDetails(this.locationPremiumRows, get(model, "occupancies") || []);
            this.renderPremiumSummary(this.currentDetail || {}, totalSI, this.locationPremiumRows, gstRate);

            const discountInput = document.getElementById("earDiscount");
            if (discountInput) discountInput.value = savedDiscount;
            this.calculatePremiumSummary();

            if (status) status.textContent = `Rates updated for "${occName}".`;
        } catch (error) {
            console.error("Unable to update EAR occupancy rates:", error);
            if (status) status.textContent = `Unable to update rates for "${occName}": ${error.message || "Error"}`;
        }
    }
};