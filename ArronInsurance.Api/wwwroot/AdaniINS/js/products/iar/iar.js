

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

            const premiumField = savedFields.find(
                x => x.fieldCode === "PREMIUM_INCL_GST"
            );

            const capacityField = savedFields.find(
                x => x.fieldCode === "BAGIC_CAPACITY"
            );

            document.getElementById("premiumInclGst").value =
                premiumField?.fieldValue || "";

            document.getElementById("bagicCapacity").value =
                capacityField?.fieldValue || "";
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

