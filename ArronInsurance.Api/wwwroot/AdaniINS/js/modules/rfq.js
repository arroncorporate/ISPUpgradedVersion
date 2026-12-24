// window.PortalRfq = {
//   records:[],
//   async load() {
//     const body=document.getElementById("rfqListRows"); if (!body) return;
//     body.innerHTML='<tr><td colspan="9">Loading RFQs...</td></tr>';
//     try {
//       const data=await PortalApi.get(PortalConfig.endpoints.rfqs);
//       const rows=Array.isArray(data)?data:(data.data||data.items||[]);
//       this.records=rows.map(r=>({
//         id:String(r.id ?? r.rfqId ?? r.quoteId ?? r.quotationId ?? ""),
//         quoteId:r.quoteId ?? r.QuoteId ?? r.id ?? r.rfqId,
//         quotationId:r.quotationId ?? r.QuotationId ?? null,
//         quoteNumber:r.quoteNumber ?? r.QuoteNumber ?? r.quoteNo ?? r.rfqNo ?? r.id,
//         received:r.received ?? r.receivedDate ?? r.ReceivedDate ??
//           r.sentDate ?? r.SentDate ?? r.sentOn ?? r.SentOn ??
//           r.sent_date ?? r.createdDate ?? r.CreatedDate ?? "",
//         customer:r.customer ?? r.insured ?? r.insuredName ?? "",
//         product:String(r.product ?? r.productCode ?? "CGL").toUpperCase(),
//         period:r.period ?? r.policyPeriod ?? "",
//         sumInsured:r.sumInsured ?? r.limit ?? "",
//         status:r.status ?? "New", raw:r
//       }));
//       this.render();
//     } catch(e) {
//       console.error("RFQ load failed",e);
//       body.innerHTML='<tr><td colspan="9">Unable to load RFQs. Check login/token and API access.</td></tr>';
//       PortalUtils.showMessage(`RFQ loading failed: ${e.message}`);
//     }
//   },
//   render() {
//     const U=PortalUtils, body=document.getElementById("rfqListRows");
//     const q=(document.getElementById("rfqSearch")?.value||"").toLowerCase();
//     const product=document.getElementById("productFilter")?.value||"";
//     const status=document.getElementById("rfqStatusFilter")?.value||"";
//     const rows=this.records.filter(r=>(!q||[r.quoteNumber,r.id,r.customer,r.product].some(v=>String(v||"").toLowerCase().includes(q)))&&(!product||r.product===product)&&(!status||r.status===status));
//     body.innerHTML=rows.map((r,i)=>`<tr><td>${i+1}</td><td><strong>${U.esc(r.quoteNumber)}</strong></td>
//       <td>${U.esc(r.received)}</td><td>${U.esc(r.customer)}</td><td>${U.esc(r.product)}</td>
//       <td>${U.esc(r.period)}</td><td>${U.esc(r.sumInsured)}</td><td>${U.esc(r.status)}</td>
//       <td><button class="rfq-view-btn" data-open-rfq="${U.esc(r.id)}">View</button></td></tr>`).join("")
//       ||'<tr><td colspan="9">No RFQs found.</td></tr>';
//     body.querySelectorAll("[data-open-rfq]").forEach(b=>b.addEventListener("click",()=>this.open(b.dataset.openRfq)));
//   },
//   async open(id) {
//     const r=this.records.find(x=>x.id===id); if(!r)return;
//     const U=PortalUtils;
//     document.getElementById("productFormTitle").textContent=`RFQ Details – ${r.product}`;
//     document.getElementById("productRfqNo").textContent=r.quoteNumber;
//     document.getElementById("productCustomer").textContent=r.customer;
//     document.getElementById("productName").textContent=r.product;
//     document.getElementById("productStatus").textContent=r.status;
//     document.getElementById("productResponseHeading").textContent=`${r.product} – Insurance Company Response`;
//     let detail=r.raw;
//     try {
//       if (r.product === "IAR") {
//         await window.ProductRegistry.IAR.render(r, detail);
//         return;
//       }
//       if(r.product==="CGL") {
//         const url=r.quotationId ? `${PortalConfig.endpoints.cglQuote(r.quoteId)}?quotationId=${encodeURIComponent(r.quotationId)}` : PortalConfig.endpoints.cglQuote(r.quoteId);
//         detail=await PortalApi.get(url);
//       }
//       const handler=window.ProductRegistry[r.product] || window.ProductGeneric;
//       await handler.render(r,detail);
//     } catch(e) {
//       console.error(`${r.product} RFQ detail failed`,e);
//       document.getElementById("productResponseRows").innerHTML=`<tr><td colspan="5">Unable to load ${U.esc(r.product)} details: ${U.esc(e.message)}</td></tr>`;
//       U.showMessage(`${r.product} detail load failed: ${e.message}`);
//     }
//     PortalRouter.navigate("product");
//   }
// };


window.PortalRfq = {
    records: [],

    async load() {
        const body = document.getElementById("rfqListRows");
        if (!body) return;

        body.innerHTML = '<tr><td colspan="9">Loading RFQs...</td></tr>';

        try {
            const data = await PortalApi.get(PortalConfig.endpoints.rfqs);
            const rows = Array.isArray(data) ? data : (data.data || data.items || []);

            this.records = rows.map(r => {
                // New API response: { quote: {...}, sentDate: ... }
                // Old API response: direct quote object
                const q = r.quote ?? r.Quote ?? r;

                const quoteId = q.quoteId ?? q.QuoteId ?? r.quoteId ?? r.QuoteId ?? q.id ?? q.rfqId;
                const quotationId = q.quotationId ?? q.QuotationId ?? r.quotationId ?? r.QuotationId ?? null;
                const assignmentId =
                    r.assignmentId ?? r.AssignmentId ?? null;

                return {
                    // id: String(quoteId ?? quotationId ?? ""),
                    id: String(assignmentId ?? quoteId ?? quotationId ?? ""),
                    assignmentId,
                    quoteId,
                    quotationId,

                    quoteNumber:
                        q.quoteNumber ?? q.QuoteNumber ?? q.quoteNo ?? q.rfqNo ?? "",

                    received:
                        r.sentDate ?? r.SentDate ??
                        q.receivedDate ?? q.ReceivedDate ??
                        q.sentDate ?? q.SentDate ?? "",

                    customer:
                        q.insuredName ?? q.InsuredName ??
                        q.customer ?? q.insured ?? "",

                    product: String(
                        q.productCode ?? q.ProductCode ?? q.product ?? "CGL"
                    ).toUpperCase(),

                    period: q.period ?? q.policyPeriod ?? "",

                    sumInsured: q.sumInsured ?? q.limit ?? "",

                    // status: q.status ?? "New",
                    status: r.status ?? r.Status ?? q.status ?? q.Status ?? "New",

                    raw: q
                };
            });

            this.render();
            this.enrichPeei();     // PEEI rows come without quote details - fill them from the PEEI slip
            this.enrichEar();      // EAR assignments likewise need the quotation slip for display details

        } catch (e) {
            console.error("RFQ load failed", e);

            body.innerHTML =
                '<tr><td colspan="9">Unable to load RFQs. Check login/token and API access.</td></tr>';

            PortalUtils.showMessage(`RFQ loading failed: ${e.message}`);
        }
    },

    // PEEI RFQs arrive from the shared list without quote number / insured / period / sum insured.
    // Read them from the PEEI slip and refresh the list.
    async enrichPeei() {
        const targets = this.records.filter(r => r.product === "PEEI" && r.quoteId && r.quotationId);
        if (!targets.length) return;

        await Promise.allSettled(targets.map(async r => {
            const slip = await PortalApi.get(
                `${PortalConfig.endpoints.peeiSlip}?quoteId=${encodeURIComponent(r.quoteId)}` +
                `&quotationId=${encodeURIComponent(r.quotationId)}`);
            if (!slip) return;
            r.quoteNumber = slip.quoteNumber || r.quoteNumber;
            r.customer = slip.insuredName || r.customer;
            r.period = String(slip.policyPeriod || r.period || "").replace(/\s*\(.*?\)\s*$/, "");
            r.sumInsured = slip.sumInsured || r.sumInsured;
        }));

        this.render();
    },

    async loadEarSlip(record) {
        if (!record.quoteId || !record.quotationId) {
            throw new Error("EAR Quote ID or Quotation ID is missing.");
        }

        if (!record.earSlipPromise) {
            const params = new URLSearchParams({
                quoteId: String(record.quoteId),
                quotationId: String(record.quotationId),
                productId: String(record.productId || 0)
            });
            record.earSlipPromise = PortalApi.get(
                `/EngineeringAboveGenerateSlip/CompareData?${params}`
            ).then(slip => {
                if (!slip || typeof slip !== "object") {
                    throw new Error("EAR quotation details were not returned.");
                }
                record.earSlip = slip;
                return slip;
            }).catch(error => {
                record.earSlipPromise = null;
                throw error;
            });
        }

        return record.earSlipPromise;
    },

    applyEarDetails(record, slip) {
        record.quoteNumber = slip.uniqueNumber || slip.UniqueNumber || record.quoteNumber;
        record.customer = slip.insuredName || slip.InsuredName || record.customer;
        record.period = slip.policyPeriod || slip.PolicyPeriod || record.period;

        const sumInsured = slip.totalSI ?? slip.TotalSI;
        if (sumInsured !== null && sumInsured !== undefined && String(sumInsured).trim() !== "") {
            const amount = Number(String(sumInsured).replace(/,/g, ""));
            record.sumInsured = Number.isFinite(amount)
                ? amount.toLocaleString("en-IN", { maximumFractionDigits: 2 })
                : String(sumInsured);
        }
    },

    async enrichEar() {
        const targets = this.records.filter(record =>
            record.product === "EAR" && record.quoteId && record.quotationId
        );
        if (!targets.length) return;

        const results = await Promise.all(targets.map(async record => {
            try {
                const slip = await this.loadEarSlip(record);
                this.applyEarDetails(record, slip);
                return true;
            } catch (error) {
                console.error("EAR RFQ details could not be loaded:", {
                    quoteId: record.quoteId,
                    quotationId: record.quotationId,
                    error
                });
                return false;
            }
        }));

        this.render();
        if (results.some(loaded => !loaded)) {
            PortalUtils.showMessage("Some EAR RFQ details could not be loaded. Refresh the RFQ list and try again.");
        }
    },

    render() {
        const U = PortalUtils;
        const body = document.getElementById("rfqListRows");

        if (!body) return;

        const q = (
            document.getElementById("rfqSearch")?.value || ""
        ).toLowerCase();

        const product =
            document.getElementById("productFilter")?.value || "";

        const status =
            document.getElementById("rfqStatusFilter")?.value || "";

        const rows = this.records.filter(r =>
            (!q || [
                r.quoteNumber,
                r.id,
                r.customer,
                r.product
            ].some(v =>
                String(v || "").toLowerCase().includes(q)
            )) &&
            (!product || r.product === product) &&
            (!status || r.status === status)
        );

        body.innerHTML = rows.map((r, i) => `
        <tr>
            <td>${i + 1}</td>
            <td><strong>${U.esc(r.quoteNumber)}</strong></td>
            <td>${U.esc(r.received)}</td>
            <td>${U.esc(r.customer)}</td>
            <td>${U.esc(r.product)}</td>
            <td>${U.esc(r.period)}</td>
            <td>${U.esc(r.sumInsured)}</td>
            <td>${U.esc(r.status)}</td>
            <td>
                <button class="rfq-view-btn"
                    data-open-rfq="${U.esc(r.id)}">
                    View
                </button>
            </td>
        </tr>
    `).join("") ||
            '<tr><td colspan="9">No RFQs found.</td></tr>';

        body.querySelectorAll("[data-open-rfq]").forEach(button => {
            button.addEventListener("click", () => {
                this.open(button.dataset.openRfq);
            });
        });
    },

    async open(id) {
        const r = this.records.find(x => x.id === id);
        if (!r) return;
        this.currentRecord = r;
        if (r.assignmentId) {
            sessionStorage.setItem("portalRfqAssignmentId", String(r.assignmentId));
        }
        const U = PortalUtils;

        if (r.product === "EAR" || r.product === "IAR") {
            const isEar = r.product === "EAR";
            const rfqView = document.getElementById("rfqView");
            const heading = rfqView?.querySelector(".page-heading h1");
            if (heading) {
                heading.textContent = isEar
                    ? "RFQ Details – Engineering / Erection All Risk (EAR)"
                    : "RFQ Details – Industrial All Risk (IAR)";
            }
            const tabLabels = isEar
                ? ["1. RFQ-EAR", "2. EAR Annexure & Premium"]
                : ["1. RFQ-IAR", "2. IAR Annexure 1", "3. IAR Claim exp."];
            const claimTab = rfqView?.querySelector('.tabs .tab[data-tab="claims"]');
            const claimPanel = rfqView?.querySelector("#claims");
            if (claimTab) claimTab.hidden = isEar;
            if (claimPanel) claimPanel.hidden = isEar;
            if (isEar && claimTab?.classList.contains("active")) {
                rfqView?.querySelectorAll(".tabs .tab, .tab-panel").forEach(element => element.classList.remove("active"));
                rfqView?.querySelector('.tabs .tab[data-tab="iar"]')?.classList.add("active");
                rfqView?.querySelector("#iar")?.classList.add("active");
            }
            rfqView?.querySelectorAll(".tabs .tab").forEach((tab, index) => {
                if (tabLabels[index]) tab.textContent = tabLabels[index];
            });
            const annexureTitle = document.querySelector("#annexure > .section-title");
            if (annexureTitle) {
                annexureTitle.textContent = isEar
                    ? "EAR ANNEXURE – Location Wise Sum Insured and Premium"
                    : "IAR ANNEXURE 1 - Location Wise Sum Insured";
            }
        }

        document.getElementById("productFormTitle").textContent =
            `RFQ Details – ${r.product}`;

        document.getElementById("productRfqNo").textContent = r.quoteNumber;
        document.getElementById("productCustomer").textContent = r.customer;
        document.getElementById("productName").textContent = r.product;
        document.getElementById("productStatus").textContent = r.status;

        document.getElementById("earOccupancySection")?.setAttribute("hidden", "");
        document.getElementById("earQuotationDetails")?.setAttribute("hidden", "");
        document.getElementById("productNotice")?.removeAttribute("hidden");
        document.getElementById("productResponsePanel")?.removeAttribute("hidden");
        document.getElementById("productTypeMeta")?.removeAttribute("hidden");
        document.getElementById("productStatusMeta")?.removeAttribute("hidden");
        document.getElementById("earReceivedMeta")?.setAttribute("hidden", "");
        document.getElementById("earPolicyPeriodMeta")?.setAttribute("hidden", "");
        document.getElementById("productResponseHeading").textContent =
            `${r.product} – Insurance Company Response`;

        let detail = r.raw;

        try {
            // if (r.product === "IAR") {
            //     await window.ProductRegistry.IAR.render(r, detail);
            //     PortalRouter.navigate("rfqDetail");
            //     return;
            // }


            if (r.product === "IAR") {

                // Populate IAR RFQ Header Details
                document.getElementById("rfqNo").textContent =
                    r.quoteNumber || "-";

                document.getElementById("customerName").textContent =
                    r.customer || "-";

                document.getElementById("iarReceivedDate").textContent =
                    r.received || detail.receivedDate || detail.sentDate || "-";

                document.getElementById("iarPolicyPeriod").textContent =
                    r.period || detail.policyPeriod || detail.period || "-";

                await window.ProductRegistry.IAR.render(r, detail);

                PortalRouter.navigate("rfqDetail");

                return;
            }


            if (r.product === "EAR") {
                // EAR always opens on the RFQ detail page. Whatever cannot be loaded stays blank,
                // and the problem is reported with a short message instead of an error page.
                let earLoaded = true;
                try {
                    detail = await this.loadEarSlip(r);
                } catch (earError) {
                    console.warn("EAR compare data could not be loaded, trying the slip data:", earError);
                    detail = null;
                    try {
                        const slipParams = new URLSearchParams({
                            quoteId: String(r.quoteId || 0),
                            quotationId: String(r.quotationId || 0),
                            productId: String(r.productId || 0)
                        });
                        detail = await PortalApi.get(`${PortalConfig.endpoints.earSlip}?${slipParams}`);
                    } catch (slipError) {
                        console.warn("EAR slip data could not be loaded:", slipError);
                    }
                    if (!detail || typeof detail !== "object") {
                        detail = {};
                        earLoaded = false;
                    }
                }

                if (earLoaded) this.applyEarDetails(r, detail);
                else U.showMessage("EAR quotation details could not be loaded. Showing blank fields.");

                try {
                    await window.ProductRegistry.EAR.render(r, detail);
                } catch (renderError) {
                    console.error("EAR RFQ view failed", renderError);
                    U.showMessage("EAR details could not be fully loaded.");
                }

                PortalRouter.navigate("rfqDetail");
                return;
            }

            if (r.product === "PEEI") {
                // PEEI has its own page, designed like the IAR page
                await window.ProductRegistry.PEEI.render(r, detail);
                PortalRouter.navigate("peeiDetail");
                return;
            }

            if (r.product === "CGL") {
                const url = r.quotationId
                    ? `${PortalConfig.endpoints.cglQuote(r.quoteId)}?quotationId=${encodeURIComponent(r.quotationId)}`
                    : PortalConfig.endpoints.cglQuote(r.quoteId);

                detail = await PortalApi.get(url);
            }

            if (r.product === "SAT" && r.quotationId) {
                detail = await PortalApi.get(`/api/sat/quotes/${encodeURIComponent(r.quotationId)}`);
            }

            const handler =
                window.ProductRegistry[r.product] || window.ProductGeneric;

            await handler.render(r, detail);

        } catch (e) {
            console.error(`${r.product} RFQ detail failed`, e);

            document.getElementById("productResponseRows").innerHTML =
                `<tr><td colspan="5">Unable to load ${U.esc(r.product)} details: ${U.esc(e.message)}</td></tr>`;

            U.showMessage(`${r.product} detail load failed: ${e.message}`);
        }

        PortalRouter.navigate("product");
    },

    async restoreDetail(assignmentId) {
        const requestedId = String(assignmentId || "").trim();
        if (!/^\d+$/.test(requestedId)) {
            throw new Error("RFQ assignment ID is invalid.");
        }

        const submittedResult = await PortalApi.get(
            PortalConfig.endpoints.submittedIarRfqs
        );
        if (!submittedResult || submittedResult.success !== true) {
            throw new Error(submittedResult?.message || "Unable to reload submitted RFQs.");
        }

        const submittedItem = (submittedResult.data || []).find(item =>
            String(item.assignmentId ?? item.AssignmentId ?? "") === requestedId
        );
        if (submittedItem) {
            await this.openSubmitted(submittedItem);
            return;
        }

        await this.load();
        const record = this.records.find(item =>
            String(item.assignmentId ?? item.id ?? "") === requestedId
        );
        if (!record) {
            throw new Error("The requested RFQ is no longer available.");
        }

        await this.open(record.id);
    }
};




window.PortalRfq.openSubmitted = async function (item) {

    if (!item) {
        throw new Error("Submitted RFQ data not found.");
    }

    const assignmentId = item.assignmentId ?? item.AssignmentId;
    const quoteId = item.quoteId ?? item.QuoteId;
    const quotationId = item.quotationId ?? item.QuotationId;

    if (!assignmentId || !quoteId || !quotationId) {
        throw new Error(
            "AssignmentId, QuoteId or QuotationId is missing."
        );
    }

    const submittedRecord = {
        id: String(assignmentId),
        assignmentId: assignmentId,
        quoteId: quoteId,
        quotationId: quotationId,
        quoteNumber: item.quoteNumber || item.QuoteNumber || "",
        received: item.sentDate || item.SentDate || "",
        customer: item.insuredName || item.InsuredName || "",
        product: String(item.productCode || item.ProductCode || "IAR").toUpperCase(),
        period: item.period || item.Period || "",
        sumInsured: item.sumInsured || item.SumInsured || "",
        status: "Responded",
        raw: item
    };

    const originalRecords = window.PortalRfq.records || [];

    window.PortalRfq.records = [
        ...originalRecords.filter(
            x => String(x.id) !== String(assignmentId)
        ),
        submittedRecord
    ];

    try {
        await window.PortalRfq.open(String(assignmentId));
    } finally {
        window.PortalRfq.records = originalRecords;
    }
};


// Open an already submitted IAR RFQ using the existing RFQ detail screen.
// Existing RFQ and CGL functionality remains unchanged.
// window.PortalRfq.openSubmitted = async function (item) {

//     if (!item || !item.assignmentId || !item.quoteId ||
//         !item.quotationId) {
//         throw new Error("Submitted RFQ identifiers are missing.");
//     }

//     const submittedRecord = {
//         id: String(item.assignmentId),
//         assignmentId: item.assignmentId,
//         quoteId: item.quoteId,
//         quotationId: item.quotationId,

//         quoteNumber: item.quoteNumber || "",
//         received: item.sentDate || "",
//         customer: item.insuredName || "",
//         product: String(item.productCode || item.ProductCode || "IAR").toUpperCase(),
//         period: item.period || "",
//         sumInsured: item.sumInsured || "",
//         status: "Responded",

//         raw: item
//     };

//     const originalRecords = window.PortalRfq.records;

//     try {
//         window.PortalRfq.records = [
//             ...originalRecords,
//             submittedRecord
//         ];

//         await window.PortalRfq.open(submittedRecord.id);

//     } finally {
//         window.PortalRfq.records = originalRecords;
//     }
// };