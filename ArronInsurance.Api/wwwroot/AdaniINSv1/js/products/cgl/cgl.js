// CGL owns CGL-only lookup mapping, quote fields and annexure rendering.
window.ProductCGL = {
  lookupDescriptions(lookup, ids) {
    const rows = Array.isArray(lookup) ? lookup : (lookup?.data || lookup?.items || []);
    const map = new Map(rows.map(x => [
      String(x.id ?? x.Id),
      x.itemText ?? x.ItemText ?? x.description ?? x.Description ?? ""
    ]));
    return (ids || []).map(id => map.get(String(id)) || `ID ${id}`);
    },


    lookupItems(lookup, ids) {
        const rows = Array.isArray(lookup)
            ? lookup
            : (lookup?.data || lookup?.items || []);

        const map = new Map(rows.map(x => [
            String(x.id ?? x.Id),
            x.itemText ?? x.ItemText ??
            x.description ?? x.Description ?? ""
        ]));

        return (ids || []).map(id => ({
            id: id,
            description: map.get(String(id)) || `ID ${id}`
        }));
    },
  renderDescriptionList(items) {
    const values = (items || []).filter(Boolean);
    if (!values.length) return "-";
    return `<div class="cgl-description-list">${values.map(value =>
      `<div>${PortalUtils.esc(value)}</div>`
    ).join("")}</div>`;
    },



    async render(record, detail) {
        this.responseItems = [];
        this.currentRecord = record;
        const U = PortalUtils;

        const [clauses, special] = await Promise.all([
            PortalApi.get(PortalConfig.endpoints.cglClauses),
            PortalApi.get(PortalConfig.endpoints.cglSpecialRequirements)
        ]);

        const clauseItems = this.lookupItems(
            clauses,
            detail.clauseIds ?? detail.ClauseIds
        );

        const specialItems = this.lookupItems(
            special,
            detail.specialRequirementIds ?? detail.SpecialRequirementIds
        );

        const fields = [
            ["Insured", U.value(detail, "insuredName", "insured")],
            ["Occupancy", U.value(detail, "occupancy")],
            ["Limit", "Various, as per Annexure"],
            ["Turnover (Values in Rs.)", "Various, as per Annexure"],
            ["Paid-up capital (Values in Rs.)", "Various, as per Annexure"],
            ["Territory", "Worldwide incl. USA"],
            ["Notes", U.value(detail, "notes")]
        ];

        const tbody = document.getElementById("productResponseRows");

        let rowIndex = 0;
        let html = "";

        // Normal CGL fields
        fields.forEach((field, i) => {
            const index = rowIndex++;

            if (i < 5) {
                // First five rows: merge Description, Agreed and Remark columns
                html += `<tr>
                <td>${index + 1}</td>
                <td><strong>${U.esc(field[0])}</strong></td>
                <td colspan="3" class="cgl-full-description">
                    ${U.esc(field[1])}
                </td>
            </tr>`;
            } else {
                // Territory and Notes: show Agreed and Remark


                this.responseItems.push({
                    sectionCode: "CGL",
                    itemKey: field[0],
                    itemDescription: field[1],
                    inputName: `cgl${record.id}`,
                    index: index
                });

                html += `<tr>
                <td>${index + 1}</td>
                <td><strong>${U.esc(field[0])}</strong></td>
                <td>${U.esc(field[1])}</td>
                ${U.responseCells(`cgl${record.id}`, index)}
            </tr>`;
            }
        });

        // Clauses - one merged heading and serial number 8
        if (clauseItems.length > 0) {
            clauseItems.forEach((item, i) => {
                const index = rowIndex++;

                this.responseItems.push({
                    sectionCode: "CLAUSE",
                    itemKey: String(item.id),
                    itemDescription: item.description,
                    inputName: `cgl${record.id}`,
                    index: index
                });

                html += `<tr>
                ${i === 0 ? `
                    <td rowspan="${clauseItems.length}">8</td>
                    <td rowspan="${clauseItems.length}" class="cgl-merged-cell">
                        <strong>Clauses</strong>
                    </td>
                ` : ""}
                <td>${U.esc(item.description)}</td>
                ${U.responseCells(`cgl${record.id}`, index)}
            </tr>`;
            });
        }

        // Special Requirements - one merged heading and serial number 9
        if (specialItems.length > 0) {
            specialItems.forEach((item, i) => {
                const index = rowIndex++;

                this.responseItems.push({
                    sectionCode: "SPECIAL_REQUIREMENT",
                    itemKey: String(item.id),
                    itemDescription: item.description,
                    inputName: `cgl${record.id}`,
                    index: index
                });

                html += `<tr>
                ${i === 0 ? `
                    <td rowspan="${specialItems.length}">9</td>
                    <td rowspan="${specialItems.length}" class="cgl-merged-cell">
                        <strong>Special Requirements</strong>
                    </td>
                ` : ""}
                <td>${U.esc(item.description)}</td>
                ${U.responseCells(`cgl${record.id}`, index)}
            </tr>`;
            });
        }

        tbody.innerHTML = html;

        // Existing Annexure rendering
        this.renderAnnexure(detail, `cglAnnexure${record.id}`);

        // Load saved response for the selected AssignmentId
        await this.loadSavedResponse(record.assignmentId);

        const submitBtn = document.getElementById("productSubmitBtn");

        if (submitBtn) {
            submitBtn.onclick = () => this.submitResponse();
        }
    },



    // async render(record, detail) {
    //     const U = PortalUtils;

    //     const [clauses, special] = await Promise.all([
    //         PortalApi.get(PortalConfig.endpoints.cglClauses),
    //         PortalApi.get(PortalConfig.endpoints.cglSpecialRequirements)
    //     ]);

    //     const clauseItems = this.lookupItems(
    //         clauses,
    //         detail.clauseIds ?? detail.ClauseIds
    //     );

    //     const specialItems = this.lookupItems(
    //         special,
    //         detail.specialRequirementIds ?? detail.SpecialRequirementIds
    //     );

    //     const fields = [
    //         ["Insured", U.value(detail, "insuredName", "insured")],
    //         ["Occupancy", U.value(detail, "occupancy")],
    //         ["Limit", "Various, as per Annexure"],
    //         ["Turnover (Values in Rs.)", "Various, as per Annexure"],
    //         ["Paid-up capital (Values in Rs.)", "Various, as per Annexure"],
    //         ["Territory", "Worldwide incl. USA"],
    //         ["Notes", U.value(detail, "notes")]
    //     ];

    //     const tbody = document.getElementById("productResponseRows");

    //     let rowIndex = 0;
    //     let html = "";

    //     // Normal CGL fields
    //     fields.forEach((field, i) => {
    //         const index = rowIndex++;

    //         html += `<tr>
    //         <td>${index + 1}</td>
    //         <td><strong>${U.esc(field[0])}</strong></td>
    //         <td>${U.esc(field[1])}</td>
    //         ${i < 5
    //                 ? `<td colspan="2"></td>`
    //                 : U.responseCells(`cgl${record.id}`, index)
    //             }
    //     </tr>`;
    //     });

    //     // Clauses - merged number 8 and heading
    //     if (clauseItems.length > 0) {
    //         clauseItems.forEach((item, i) => {
    //             const index = rowIndex++;

    //             html += `<tr>
    //             ${i === 0 ? `
    //                 <td rowspan="${clauseItems.length}">8</td>
    //                 <td rowspan="${clauseItems.length}" class="cgl-merged-cell">
    //                     <strong>Clauses</strong>
    //                 </td>
    //             ` : ""}
    //             <td>${U.esc(item.description)}</td>
    //             ${U.responseCells(`cgl${record.id}`, index)}
    //         </tr>`;
    //         });
    //     }

    //     // Special Requirements - merged number 9 and heading
    //     if (specialItems.length > 0) {
    //         specialItems.forEach((item, i) => {
    //             const index = rowIndex++;

    //             html += `<tr>
    //             ${i === 0 ? `
    //                 <td rowspan="${specialItems.length}">9</td>
    //                 <td rowspan="${specialItems.length}" class="cgl-merged-cell">
    //                     <strong>Special Requirements</strong>
    //                 </td>
    //             ` : ""}
    //             <td>${U.esc(item.description)}</td>
    //             ${U.responseCells(`cgl${record.id}`, index)}
    //         </tr>`;
    //         });
    //     }

    //     tbody.innerHTML = html;

    //     this.renderAnnexure(detail, `cglAnnexure${record.id}`);
    // },


    // async render(record, detail) {
    //     const U = PortalUtils;

    //     const [clauses, special] = await Promise.all([
    //         PortalApi.get(PortalConfig.endpoints.cglClauses),
    //         PortalApi.get(PortalConfig.endpoints.cglSpecialRequirements)
    //     ]);

    //     const clauseItems = this.lookupItems(
    //         clauses,
    //         detail.clauseIds ?? detail.ClauseIds
    //     );

    //     const specialItems = this.lookupItems(
    //         special,
    //         detail.specialRequirementIds ?? detail.SpecialRequirementIds
    //     );

    //     // Existing CGL particulars
    //     const fields = [
    //         ["Insured", U.value(detail, "insuredName", "insured")],
    //         ["Occupancy", U.value(detail, "occupancy")],
    //         ["Limit", "Various, as per Annexure"],
    //         ["Turnover (Values in Rs.)", "Various, as per Annexure"],
    //         ["Paid-up capital (Values in Rs.)", "Various, as per Annexure"],
    //         ["Territory", "Worldwide incl. USA"],
    //         ["Notes", U.value(detail, "notes")]
    //     ];

    //     const tbody = document.getElementById("productResponseRows");

    //     let rowIndex = 0;
    //     let html = "";

    //     // Normal CGL fields: numbering 1 to 7
    //     fields.forEach(field => {
    //         const index = rowIndex++;

    //         html += `<tr>
    //         <td>${index + 1}</td>
    //         <td><strong>${U.esc(field[0])}</strong></td>
    //         <td>${U.esc(field[1])}</td>
    //         ${U.responseCells(`cgl${record.id}`, index)}
    //     </tr>`;
    //     });

    //     // All Clauses: single merged number 8 and single merged heading
    //     if (clauseItems.length > 0) {
    //         clauseItems.forEach((item, i) => {
    //             const index = rowIndex++;

    //             html += `<tr>
    //             ${i === 0 ? `
    //                 <td rowspan="${clauseItems.length}">8</td>
    //                 <td rowspan="${clauseItems.length}" class="cgl-merged-cell">
    //                     <strong>Clauses</strong>
    //                 </td>
    //             ` : ""}
    //             <td>${U.esc(item.description)}</td>
    //             ${U.responseCells(`cgl${record.id}`, index)}
    //         </tr>`;
    //         });
    //     }

    //     // All Special Requirements: single merged number 9 and heading
    //     if (specialItems.length > 0) {
    //         specialItems.forEach((item, i) => {
    //             const index = rowIndex++;

    //             html += `<tr>
    //             ${i === 0 ? `
    //                 <td rowspan="${specialItems.length}">9</td>
    //                 <td rowspan="${specialItems.length}" class="cgl-merged-cell">
    //                     <strong>Special Requirements</strong>
    //                 </td>
    //             ` : ""}
    //             <td>${U.esc(item.description)}</td>
    //             ${U.responseCells(`cgl${record.id}`, index)}
    //         </tr>`;
    //         });
    //     }

    //     tbody.innerHTML = html;

    //     // Existing CGL Annexure
    //     this.renderAnnexure(detail, `cglAnnexure${record.id}`);
    // },

    async loadSavedResponse(assignmentId) {
        const U = PortalUtils;

        // Clear previous RFQ values first
        const overallRemark = document.getElementById("productOverallRemark");
        if (overallRemark) overallRemark.value = "";

        [
            "cglPremiumGST",
            "cglCapacity",
            "cglClaimYear",
            "cglClaimAmountPaid"
        ].forEach(id => {
            const element = document.getElementById(id);
            if (element) element.value = "";
        });

        // Clear all previous Agreed and Remark values
        this.responseItems.forEach(item => {
            const agreedName = `${item.inputName}_agreed_${item.index}`;
            const remarkName = `${item.inputName}_remark_${item.index}`;

            document.querySelectorAll(`input[name="${agreedName}"]`)
                .forEach(input => input.checked = false);

            const remarkInput = document.querySelector(
                `input[name="${remarkName}"]`
            );

            if (remarkInput) remarkInput.value = "";
        });

        try {
            const response = await PortalApi.get(
                PortalConfig.endpoints.getCglResponse(assignmentId)
            );

            if (!response) return;

            const details = response.details ?? response.Details ?? [];
            const fields = response.fields ?? response.Fields ?? [];

            // Restore Agreed and individual Remarks
            this.responseItems.forEach(item => {
                const saved = details.find(x =>
                    String(x.sectionCode ?? x.SectionCode) === String(item.sectionCode) &&
                    String(x.itemKey ?? x.ItemKey) === String(item.itemKey)
                );

                if (!saved) return;

                const agreedName = `${item.inputName}_agreed_${item.index}`;
                const remarkName = `${item.inputName}_remark_${item.index}`;

                const agreedValue = saved.agreed ?? saved.Agreed;

                const agreedInput = document.querySelector(
                    `input[name="${agreedName}"][value="${agreedValue ? "Yes" : "No"}"]`
                );

                if (agreedInput) agreedInput.checked = true;

                const remarkInput = document.querySelector(
                    `input[name="${remarkName}"]`
                );

                if (remarkInput) {
                    remarkInput.value = saved.remark ?? saved.Remark ?? "";
                }
            });

            // Restore Overall Remark and commercial fields
            const fieldMap = {
                OverallRemark: "productOverallRemark",
                PremiumGST: "cglPremiumGST",
                Capacity: "cglCapacity",
                ClaimYear: "cglClaimYear",
                ClaimAmountPaid: "cglClaimAmountPaid"
            };

            fields.forEach(field => {
                const code = field.fieldCode ?? field.FieldCode;
                const elementId = fieldMap[code];

                if (!elementId) return;

                const element = document.getElementById(elementId);

                if (element) {
                    element.value = field.fieldValue ?? field.FieldValue ?? "";
                }
            });

        } catch (error) {
            console.error("CGL saved response loading error:", error);
            U.showMessage("Unable to load saved RFQ response.");
        }
    },

    async submitResponse() {
        const record = this.currentRecord;

        if (!record?.assignmentId || Number(record.assignmentId) <= 0) {
            PortalUtils.showMessage("Assignment ID is missing. Please reload the RFQ.");
            return;
        }

        const overallRemark =
            document.getElementById("productOverallRemark")?.value?.trim() || "";

        if (!overallRemark) {
            PortalUtils.showMessage("Please enter Overall Remark.");
            return;
        }

        const details = this.responseItems.map(item => {
            const agreedName =
                `${item.inputName}_agreed_${item.index}`;

            const remarkName =
                `${item.inputName}_remark_${item.index}`;

            const agreed = document.querySelector(
                `input[name="${agreedName}"]:checked`
            )?.value || "No";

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

        const fields = [
            {
                fieldCode: "OverallRemark",
                fieldValue: overallRemark
            },
            {
                fieldCode: "PremiumGST",
                fieldValue: document.getElementById("cglPremiumGST")?.value || ""
            },
            {
                fieldCode: "Capacity",
                fieldValue: document.getElementById("cglCapacity")?.value?.trim() || ""
            },
            {
                fieldCode: "ClaimYear",
                fieldValue: document.getElementById("cglClaimYear")?.value || ""
            },
            {
                fieldCode: "ClaimAmountPaid",
                fieldValue: document.getElementById("cglClaimAmountPaid")?.value || ""
            }
        ];

        const payload = {
            details: details,
            fields: fields
        };

        try {
            const result = await PortalApi.post(
                PortalConfig.endpoints.saveCglResponse(record.assignmentId),
                payload
            );

            PortalUtils.showMessage(
                result?.message || "CGL response submitted successfully."
            );
        } catch (error) {
            console.error("CGL response save error:", error);
            PortalUtils.showMessage("Unable to submit CGL response. Please try again.");
        }
    },


    renderAnnexure(detail, responseKey) {
        document.getElementById("cglAnnexureBlock")?.remove();

        const rows = detail.locations || detail.Locations ||
            detail.annexure || detail.Annexure || [];

        if (!Array.isArray(rows) || !rows.length) return;

        const host = document.getElementById("productResponseRows")?.closest("table");
        if (!host) return;

        const U = PortalUtils;

        const n = value =>
            Number(String(value ?? 0).replace(/,/g, "")) || 0;

        const fmt = value =>
            value == null || value === ""
                ? "-"
                : n(value).toLocaleString("en-IN", {
                    minimumFractionDigits: 2,
                    maximumFractionDigits: 2
                });

        const total = key =>
            rows.reduce((sum, row) =>
                sum + n(row[key] ?? row[key.charAt(0).toUpperCase() + key.slice(1)]), 0
            );

        const block = document.createElement("div");
        block.id = "cglAnnexureBlock";
        block.className = "table-wrap cgl-annexure-wrap";
        block.style.marginTop = "18px";

        block.innerHTML = `
        <h3>CGL Annexure</h3>

        <table class="cgl-annexure-table">
            <thead>
                <tr>
                    <th>Type of plant</th>
                    <th>Ops / Project</th>
                    <th>Entity</th>
                    <th>SPV Name</th>
                    <th>Location</th>
                    <th>Site</th>
                    <th>MW-AC</th>
                    <th>Limit (Rs.)</th>
                    <th>Annual Turnover (Rs.)</th>
                </tr>
            </thead>

            <tbody>
                ${rows.map(row => `
                    <tr>
                        <td>${U.esc(U.value(row, "typeOfPlant", "TypeOfPlant"))}</td>
                        <td>${U.esc(U.value(row, "opsProject", "OpsProject"))}</td>
                        <td>${U.esc(U.value(row, "entityName", "EntityName"))}</td>
                        <td>${U.esc(U.value(row, "spvName", "SpvName", "entityName", "EntityName"))}</td>
                        <td>${U.esc(U.value(row, "location", "Location"))}</td>
                        <td>${U.esc(U.value(row, "site", "Site"))}</td>
                        <td>${fmt(row.mwAc ?? row.MwAc)}</td>
                        <td>${fmt(row.limitInCr ?? row.LimitInCr)}</td>
                        <td>${fmt(row.annualTurnoverInCr ?? row.AnnualTurnoverInCr)}</td>
                    </tr>
                `).join("")}
            </tbody>

            <tfoot>
                <tr class="total-row">
                    <td colspan="6"><strong>TOTAL</strong></td>
                    <td><strong>${fmt(total("mwAc"))}</strong></td>
                    <td><strong>${fmt(total("limitInCr"))}</strong></td>
                    <td><strong>${fmt(total("annualTurnoverInCr"))}</strong></td>
                </tr>
            </tfoot>
        </table>

        <div class="cgl-commercial-details">

            <h3>Commercial Details</h3>

            <div class="cgl-manual-fields">

                <div class="cgl-field">
                    <label for="cglPremiumGST">Premium incl. GST</label>
                    <input
                        type="number"
                        id="cglPremiumGST"
                        class="cgl-manual-input"
                        placeholder="Enter Premium incl. GST"
                        min="0"
                        step="0.01">
                </div>

                <div class="cgl-field">
                    <label for="cglCapacity">Your Capacity</label>
                    <input
                        type="text"
                        id="cglCapacity"
                        class="cgl-manual-input"
                        placeholder="Enter Your Capacity">
                </div>

                <div class="cgl-field">
                    <label for="cglClaimYear">Claim Year</label>
                    <input
                        type="number"
                        id="cglClaimYear"
                        class="cgl-manual-input"
                        placeholder="Enter Claim Year"
                        min="1900"
                        max="2100">
                </div>

                <div class="cgl-field">
                    <label for="cglClaimAmountPaid">Claim Amount Paid (Rs.)</label>
                    <input
                        type="number"
                        id="cglClaimAmountPaid"
                        class="cgl-manual-input"
                        placeholder="Enter Claim Amount Paid"
                        min="0"
                        step="0.01">
                </div>

            </div>



        </div>
    `;

        host.insertAdjacentElement("afterend", block);
    },

  renderAnnexureOld(detail, responseKey) {
    document.getElementById("cglAnnexureBlock")?.remove();

    const rows = detail.locations || detail.Locations || detail.annexure || detail.Annexure || [];
    if (!Array.isArray(rows) || !rows.length) return;

    const host = document.getElementById("productResponseRows")?.closest("table");
    if (!host) return;

    const U = PortalUtils;
    const n = value => Number(String(value ?? 0).replace(/,/g, "")) || 0;
    const fmt = value => value == null || value === ""
      ? "-"
      : n(value).toLocaleString("en-IN", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    const total = key => rows.reduce((sum, row) => sum + n(row[key]), 0);

    const block = document.createElement("div");
    block.id = "cglAnnexureBlock";
    block.className = "table-wrap cgl-annexure-wrap";
    block.style.marginTop = "18px";

    block.innerHTML = `<h3>CGL Annexure</h3>
      <table class="cgl-annexure-table">
        <thead><tr>
          <th>Type of plant</th>
          <th>Ops / Project</th>
          <th>Entity</th>
          <th>SPV Name</th>
          <th>Location</th>
          <th>Site</th>
          <th>MW-AC</th>
          <th>Limit (Rs.)</th>
          <th>Annual Turnover (Rs.)</th>
          <th>Agreed</th>
          <th>Remark</th>
        </tr></thead>
        <tbody>${rows.map((row, index) => `<tr>
          <td>${U.esc(U.value(row, "typeOfPlant", "TypeOfPlant"))}</td>
          <td>${U.esc(U.value(row, "opsProject", "OpsProject"))}</td>
          <td>${U.esc(U.value(row, "entityName", "EntityName"))}</td>
          <td>${U.esc(U.value(row, "spvName", "SpvName", "entityName", "EntityName"))}</td>
          <td>${U.esc(U.value(row, "location", "Location"))}</td>
          <td>${U.esc(U.value(row, "site", "Site"))}</td>
          <td>${fmt(row.mwAc ?? row.MwAc)}</td>
          <td>${fmt(row.limitInCr ?? row.LimitInCr)}</td>
          <td>${fmt(row.annualTurnoverInCr ?? row.AnnualTurnoverInCr)}</td>
          ${U.responseCells(responseKey, index)}
        </tr>`).join("")}</tbody>
        <tfoot><tr class="total-row">
          <td colspan="6"><strong>TOTAL</strong></td>
          <td><strong>${fmt(total("mwAc"))}</strong></td>
          <td><strong>${fmt(total("limitInCr"))}</strong></td>
          <td><strong>${fmt(total("annualTurnoverInCr"))}</strong></td>
          <td colspan="2"></td>
        </tr></tfoot>
      </table>`;

    host.insertAdjacentElement("afterend", block);
  }
};
