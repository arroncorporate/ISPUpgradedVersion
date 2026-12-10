
// // IAR-specific dynamic rendering
// window.ProductIAR = {
//     render(record, detail) {
//         const U = PortalUtils;

//         if (!detail) {
//             throw new Error("IAR quotation details are not available.");
//         }

//         // 1. RFQ-IAR details
//         const items = [
//             ["1", "Name of Insured", detail.insuredName],
//             ["2", "Address", detail.address],
//             ["3", "Additional Insured", "-"],
//             ["4", "Occupancy", detail.occupancy],
//             ["5", "Type of Policy", detail.policyType],
//             ["6", "Policy Period", detail.policyPeriod],
//             ["7", "Subject Matter Insured", detail.subjectMatter],
//             ["8", "Coverage", detail.coverage],
//             ["9", "Business Interruption cover", "-"],
//             ["10", "Indemnity Period", "-"],
//             ["11", "Sum Insured", detail.sumInsured]
//         ];

//         document.getElementById("iarRows").innerHTML =
//             items.map((x, i) => `
//                 <tr>
//                     <td class="num">${x[0]}</td>
//                     <td class="particular">${U.esc(x[1])}</td>
//                     <td>${U.esc(U.value({ v: x[2] }, "v"))}</td>
//                     ${U.responseCells("iar", i)}
//                 </tr>
//             `).join("");

//         // 2. Annexure - Location-wise Sum Insured
//         const locations = detail.locations || [];

//         const annexureTable = document.getElementById("annexureTable");

//         annexureTable.querySelector("thead").innerHTML = `
//             <tr>
//                 <th>Company Name</th>
//                 <th>Building</th>
//                 <th>Plant & Machinery</th>
//                 <th>Stock</th>
//                 <th>Furniture</th>
//                 <th>Other</th>
//                 <th>Total</th>
//                 <th class="agreed-col">Agreed</th>
//                 <th class="remark-col">Remark</th>
//             </tr>
//         `;

//         document.getElementById("annexureRows").innerHTML =
//             locations.map((x, i) => `
//                 <tr>
//                     <td>${U.esc(x.companyName)}</td>
//                     <td>${U.esc(x.building)}</td>
//                     <td>${U.esc(x.plantAndMachinery)}</td>
//                     <td>${U.esc(x.stock)}</td>
//                     <td>${U.esc(x.furniture)}</td>
//                     <td>${U.esc(x.other)}</td>
//                     <td>${U.esc(x.total)}</td>
//                     ${U.responseCells("iarAnnexure", i)}
//                 </tr>
//             `).join("") ||
//             `<tr><td colspan="9">No Annexure details available.</td></tr>`;

//         document.getElementById("annexureFoot").innerHTML = `
//             <tr>
//                 <th>Total</th>
//                 <th>${U.esc(detail.totalBuilding)}</th>
//                 <th>${U.esc(detail.totalPlantAndMachinery)}</th>
//                 <th>${U.esc(detail.totalStock)}</th>
//                 <th>${U.esc(detail.totalFurniture)}</th>
//                 <th>${U.esc(detail.totalOther)}</th>
//                 <th>${U.esc(detail.grandTotal)}</th>
//                 <th></th>
//                 <th></th>
//             </tr>
//         `;

//         // 3. Claims Experience
//         const companies = detail.claimCompanies || [];

//         document.getElementById("claimsSections").innerHTML =
//             companies.map(company => `
//                 <div class="table-wrap">
//                     <h4>${U.esc(company.companyName)}</h4>
//                     <table>
//                         <thead>
//                             <tr>
//                                 <th>Year</th>
//                                 <th>Premium</th>
//                                 <th>Incurred</th>
//                                 <th>Ratio (%)</th>
//                             </tr>
//                         </thead>
//                         <tbody>
//                             ${(company.rows || []).map(row => `
//                                 <tr>
//                                     <td>${U.esc(row.year)}</td>
//                                     <td>${U.esc(row.premium)}</td>
//                                     <td>${U.esc(row.incurred)}</td>
//                                     <td>${U.esc(row.ratio)}</td>
//                                 </tr>
//                             `).join("")}
//                         </tbody>
//                     </table>
//                 </div>
//             `).join("") ||
//             `<div class="notice">No claims experience available.</div>`;
//     }
// };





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


        // 2. Add-on Covers - inside RFQ-IAR tab
        const addons = detail.addons || [];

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
                                <th>Premium</th>
                                <th>Incurred</th>
                                <th>Ratio (%)</th>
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

            iarFooter.innerHTML = `
        <div class="overall-remark">
            <label for="overallRemark">
                Overall Remark by Insurance Company
                <span class="required">*</span>
            </label>

            <textarea
                id="overallRemark"
                rows="3"
                placeholder="Enter overall remark..."
                required
            ></textarea>
        </div>

        <div class="action-row">
            <button id="iarSaveRemarkBtn"
                    class="btn primary"
                    type="button">
                Save Overall Remark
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

        // Load saved Overall Remark
        await this.loadOverallRemark(record.assignmentId);

        // Save button
        document.getElementById("iarSaveRemarkBtn")
            ?.addEventListener("click", () => this.saveOverallRemark());


    },

    
async loadOverallRemark(assignmentId) {
        if (!assignmentId) return;

        try {
            const response = await PortalApi.get(
                `/api/insurance-company-rfq/rfqs/${assignmentId}/iar-overall-remark`
            );

            const remark =
                response.overallRemark ??
                response.data?.overallRemark ??
                "";

            const textarea = document.getElementById("overallRemark");

            if (textarea) {
                textarea.value = remark;
            }
        } catch (error) {
            console.error("Unable to load IAR Overall Remark:", error);
        }
    },

    async saveOverallRemark() {
        const record = this.currentRecord;

        if (!record?.assignmentId) {
            PortalUtils.showMessage("Assignment ID is missing.");
            return;
        }

        const textarea = document.getElementById("overallRemark");
        const overallRemark = textarea?.value.trim() || "";

        if (!overallRemark) {
            PortalUtils.showMessage("Please enter Overall Remark.");
            textarea?.focus();
            return;
        }

        const button = document.getElementById("iarSaveRemarkBtn");

        try {
            if (button) {
                button.disabled = true;
                button.textContent = "Saving...";
            }

            await PortalApi.post(
                `/api/insurance-company-rfq/rfqs/${record.assignmentId}/iar-overall-remark`,
                {
                    overallRemark: overallRemark
                }
            );

            PortalUtils.showMessage("IAR Overall Remark saved successfully.");
        } catch (error) {
            console.error("Save IAR Overall Remark failed:", error);
            PortalUtils.showMessage("Unable to save Overall Remark.");
        } finally {
            if (button) {
                button.disabled = false;
                button.textContent = "Save Overall Remark";
            }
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

