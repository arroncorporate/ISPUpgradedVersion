
// window.PortalSubmitted = {

//     async load() {
//         const body = document.getElementById("submittedRows");
//         if (!body) return;

//         body.innerHTML =
//             '<tr><td colspan="10">Loading submitted RFQs...</td></tr>';

//         try {
//             const result = await PortalApi.get(
//                 PortalConfig.endpoints.submittedIarRfqs
//             );

//             if (!result || result.success !== true) {
//                 throw new Error(
//                     result?.message || "Unable to load submitted RFQs."
//                 );
//             }

//             const rfqs = result.data || [];

//             if (!rfqs.length) {
//                 body.innerHTML =
//                     '<tr><td colspan="10">No submitted IAR RFQs found.</td></tr>';
//                 return;
//             }

//             // body.innerHTML = rfqs.map((item, index) =>

//                 body.innerHTML = rfqs.map((item, index) => `
//     <tr>
//         <td>${this.escape(item.quoteNumber)}</td>
//         <td>${this.formatDate(item.sentDate)}</td>
//         <td>${this.escape(item.insuredName)}</td>
//         <td>${this.escape(item.productCode || "IAR")}</td>
//         <td>${this.escape(item.period)}</td>
//         <td>${this.formatDate(item.submittedDate)}</td>
//         <td>${this.getAgreedSummary(item.details)}</td>
//         <td>${this.escape(item.overallRemark || "-")}</td>
//         <td>
//             <span class="status-badge">
//                 ${this.escape(item.responseStatus || "Submitted")}
//             </span>
//         </td>
//         <td>
//             <button type="button"
//                 class="btn btn-sm btn-primary"
//                 data-submitted-view="${index}">
//                 View
//             </button>
//         </td>
//     </tr>
//     <tr id="submittedDetails_${index}" style="display:none;">
//         <td colspan="10">
//             ${this.renderResponseDetails(item)}
//         </td>
//     </tr>
// `).join("");



//             // `
//             //     <tr>
//             //         <td>${index + 1}</td>
//             //         <td>${this.escape(item.quoteNumber)}</td>
//             //         <td>${this.formatDate(item.sentDate)}</td>
//             //         <td>${this.escape(item.insuredName)}</td>
//             //         <td>${this.escape(item.productCode || "IAR")}</td>
//             //         <td>${this.escape(item.period)}</td>
//             //         <td>${this.formatDate(item.submittedDate)}</td>
//             //         <td>${this.getAgreedSummary(item.details)}</td>
//             //         <td>
//             //             <span class="status-badge">
//             //                 ${this.escape(item.responseStatus || "Submitted")}
//             //             </span>
//             //         </td>
//             //         <td>
//             //             <button type="button"
//             //                 class="btn btn-sm btn-primary"
//             //                 data-submitted-view="${index}">
//             //                 View
//             //             </button>
//             //         </td>
//             //     </tr>
//             //     <tr id="submittedDetails_${index}" style="display:none;">
//             //         <td colspan="10">
//             //             ${this.renderResponseDetails(item)}
//             //         </td>
//             //     </tr>
//             // `).join("");

//             body.querySelectorAll("[data-submitted-view]")
//                 .forEach(button => {
//                     button.addEventListener("click", () => {
//                         const index = button.dataset.submittedView;
//                         const detailRow = document.getElementById(
//                             `submittedDetails_${index}`
//                         );

//                         if (!detailRow) return;

//                         const isHidden =
//                             detailRow.style.display === "none";

//                         detailRow.style.display =
//                             isHidden ? "table-row" : "none";

//                         button.textContent =
//                             isHidden ? "Hide" : "View";
//                     });
//                 });

//         } catch (error) {
//             console.error("Submitted IAR RFQ loading error:", error);

//             body.innerHTML = `
//                 <tr>
//                     <td colspan="10">
//                         Unable to load submitted RFQs:
//                         ${this.escape(error.message)}
//                     </td>
//                 </tr>
//             `;
//         }
//     },

//     getAgreedSummary(details) {
//         if (!Array.isArray(details) || !details.length) {
//             return "-";
//         }

//         const agreed = details.filter(x => x.agreed === true).length;
//         const notAgreed = details.filter(x => x.agreed === false).length;

//         return `${agreed} Agreed / ${notAgreed} Not Agreed`;
//     },

//     renderResponseDetails(item) {
//         const fields = item.fields || [];
//         const details = item.details || [];

//         return `
//             <div class="submitted-response-details">

//                 <h4>Insurance Company Submitted Response</h4>

//                 <p>
//                     <strong>Sum Insured:</strong>
//                     ${this.escape(item.sumInsured)}
//                 </p>

//                 <h5>Premium & Other Fields</h5>

//                 <table class="table table-bordered">
//                     <thead>
//                         <tr>
//                             <th>Field</th>
//                             <th>Submitted Value</th>
//                         </tr>
//                     </thead>
//                     <tbody>
//                         ${fields.length ? fields.map(field => `
//                             <tr>
//                                 <td>${this.escape(field.fieldCode)}</td>
//                                 <td>${this.escape(field.fieldValue)}</td>
//                             </tr>
//                         `).join("") : `
//                             <tr><td colspan="2">No fields found.</td></tr>
//                         `}
//                     </tbody>
//                 </table>

//                 <h5>Add-on Covers / Clauses / Special Conditions</h5>

//                 <table class="table table-bordered">
//                     <thead>
//                         <tr>
//                             <th>Section</th>
//                             <th>Description</th>
//                             <th>Agreed</th>
//                             <th>Remark</th>
//                         </tr>
//                     </thead>
//                     <tbody>
//                         ${details.length ? details.map(detail => `
//                             <tr>
//                                 <td>${this.escape(detail.sectionCode)}</td>
//                                 <td>${this.escape(
//             detail.itemDescription || detail.itemKey
//         )}</td>
//                                 <td>
//                                     ${detail.agreed === true
//                 ? "Agreed"
//                 : detail.agreed === false
//                     ? "Not Agreed"
//                     : "-"}
//                                 </td>
//                                 <td>${this.escape(detail.remark)}</td>
//                             </tr>
//                         `).join("") : `
//                             <tr><td colspan="4">No response details found.</td></tr>
//                         `}
//                     </tbody>
//                 </table>

//                 <h5>Overall Remark</h5>
//                 <p>${this.escape(item.overallRemark || "-")}</p>

//             </div>
//         `;
//     },

//     formatDate(value) {
//         if (!value) return "-";

//         const date = new Date(value);

//         if (isNaN(date.getTime())) return "-";

//         return date.toLocaleDateString("en-IN", {
//             day: "2-digit",
//             month: "short",
//             year: "numeric"
//         });
//     },

//     escape(value) {
//         return String(value ?? "").replace(/[&<>"']/g, char => ({
//             "&": "&amp;",
//             "<": "&lt;",
//             ">": "&gt;",
//             '"': "&quot;",
//             "'": "&#39;"
//         })[char]);
//     }
// };




window.PortalSubmitted = {

    records: [],

    async load() {
        const body = document.getElementById("submittedRows");
        if (!body) return;

        body.innerHTML =
            '<tr><td colspan="10">Loading submitted RFQs...</td></tr>';

        try {
            const result = await PortalApi.get(
                PortalConfig.endpoints.submittedIarRfqs
            );

            if (!result || result.success !== true) {
                throw new Error(
                    result?.message || "Unable to load submitted RFQs."
                );
            }

            this.records = result.data || [];

            this.render();

        } catch (error) {
            console.error("Submitted RFQ loading failed:", error);

            body.innerHTML = `
                <tr>
                    <td colspan="10">
                        Unable to load submitted RFQs:
                        ${this.escape(error.message)}
                    </td>
                </tr>
            `;
        }
    },

    render() {
        const body = document.getElementById("submittedRows");
        if (!body) return;

        const search = (
            document.getElementById("submittedSearch")?.value || ""
        ).toLowerCase();

        const statusFilter =
            document.getElementById("submittedStatusFilter")?.value || "";

        const rows = this.records.filter(item => {
            const matchesSearch = !search || [
                item.quoteNumber,
                item.insuredName,
                item.productCode
            ].some(value =>
                String(value || "").toLowerCase().includes(search)
            );

            const matchesStatus =
                !statusFilter ||
                item.responseStatus === statusFilter;

            return matchesSearch && matchesStatus;
        });

        if (!rows.length) {
            body.innerHTML =
                '<tr><td colspan="10">No submitted IAR RFQs found.</td></tr>';
            return;
        }

        body.innerHTML = rows.map((item, index) => `
            <tr>
                <td>${this.escape(item.quoteNumber)}</td>
                <td>${this.formatDate(item.sentDate)}</td>
                <td>${this.escape(item.insuredName)}</td>
                <td>${this.escape(item.productCode || "IAR")}</td>
                <td>${this.escape(item.period)}</td>
                <td>${this.formatDate(item.submittedDate)}</td>
                <td>${this.getAgreedSummary(item.details)}</td>
                <td>${this.escape(item.overallRemark || "-")}</td>
                <td>${this.escape(item.responseStatus || "Submitted")}</td>
                <td>
                    <button type="button"
                        class="rfq-view-btn"
                        data-submitted-view="${index}">
                        View
                    </button>
                </td>
            </tr>
        `).join("");

        body.querySelectorAll("[data-submitted-view]")
            .forEach(button => {
                button.addEventListener("click", async () => {
                    const index = Number(
                        button.dataset.submittedView
                    );

                    const item = rows[index];
                    if (!item) return;

                    try {
                        button.disabled = true;

                        await window.PortalRfq.openSubmitted(item);

                    } catch (error) {
                        console.error(
                            "Submitted RFQ detail error:",
                            error
                        );

                        PortalUtils.showMessage(
                            `Unable to open RFQ: ${error.message}`
                        );
                    } finally {
                        button.disabled = false;
                    }
                });
            });
    },

    getAgreedSummary(details) {
        if (!Array.isArray(details) || !details.length) {
            return "-";
        }

        const agreed =
            details.filter(x => x.agreed === true).length;

        const notAgreed =
            details.filter(x => x.agreed === false).length;

        return `${agreed} Agreed / ${notAgreed} Not Agreed`;
    },

    formatDate(value) {
        if (!value) return "-";

        const date = new Date(value);

        if (isNaN(date.getTime())) return "-";

        return date.toLocaleDateString("en-IN", {
            day: "2-digit",
            month: "short",
            year: "numeric"
        });
    },

    escape(value) {
        return String(value ?? "").replace(/[&<>"']/g, char => ({
            "&": "&amp;",
            "<": "&lt;",
            ">": "&gt;",
            '"': "&quot;",
            "'": "&#39;"
        })[char]);
    }
};
