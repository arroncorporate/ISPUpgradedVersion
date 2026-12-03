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

                const quoteId = q.quoteId ?? q.QuoteId ?? q.id ?? q.rfqId ??
                    r.quoteId ?? r.QuoteId ?? null;
                const quotationId = q.quotationId ?? q.QuotationId ??
                    r.quotationId ?? r.QuotationId ?? null;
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

            // PEEI rows can arrive without quote number / insured / period / sum insured.
            // Fill them from the PEEI slip API, then redraw the grid.
            await this.enrichPeeiRecords();

        } catch (e) {
            console.error("RFQ load failed", e);

            body.innerHTML =
                '<tr><td colspan="9">Unable to load RFQs. Check login/token and API access.</td></tr>';

            PortalUtils.showMessage(`RFQ loading failed: ${e.message}`);
        }
    },

    async enrichPeeiRecords() {
        const targets = this.records.filter(r =>
            r.product === "PEEI" &&
            (!r.quoteNumber || !r.customer || !r.period || !r.sumInsured)
        );
        if (!targets.length) return;

        await Promise.allSettled(targets.map(async r => {
            if (!r.quoteId || !r.quotationId) {
                console.warn("PEEI RFQ row has no quoteId/quotationId, cannot load details:", r.raw);
                return;
            }
            const slip = await PortalApi.get(
                `/api/peei/slip?quoteId=${encodeURIComponent(r.quoteId)}` +
                `&quotationId=${encodeURIComponent(r.quotationId)}`
            );
            if (!slip) return;
            r.quoteNumber = r.quoteNumber || slip.quoteNumber || "";
            r.customer = r.customer || slip.insuredName || "";
            r.period = r.period || slip.policyPeriod || "";
            r.sumInsured = r.sumInsured || slip.sumInsured || "";
        }));

        this.render();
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
        const U = PortalUtils;

        document.getElementById("productFormTitle").textContent =
            `RFQ Details – ${r.product}`;

        document.getElementById("productRfqNo").textContent = r.quoteNumber;
        document.getElementById("productCustomer").textContent = r.customer;
        document.getElementById("productName").textContent = r.product;
        document.getElementById("productStatus").textContent = r.status;

        document.getElementById("productResponseHeading").textContent =
            `${r.product} – Insurance Company Response`;

        let detail = r.raw;

        try {
            // if (r.product === "IAR") {
            //     await window.ProductRegistry.IAR.render(r, detail);
            //     PortalRouter.navigate("rfqDetail");
            //     return;
            // }


            if (r.product === "IAR" || r.product === "PEEI") {

                // Populate RFQ header details (IAR and PEEI share the rfqDetail view)
                document.getElementById("rfqNo").textContent =
                    r.quoteNumber || "-";

                document.getElementById("customerName").textContent =
                    r.customer || "-";

                document.getElementById("iarReceivedDate").textContent =
                    r.received || detail.receivedDate || detail.sentDate || "-";

                document.getElementById("iarPolicyPeriod").textContent =
                    r.period || detail.policyPeriod || detail.period || "-";

                await window.ProductRegistry[r.product].render(r, detail);

                PortalRouter.navigate("rfqDetail");

                return;
            }


            if (r.product === "CGL") {
                const url = r.quotationId
                    ? `${PortalConfig.endpoints.cglQuote(r.quoteId)}?quotationId=${encodeURIComponent(r.quotationId)}`
                    : PortalConfig.endpoints.cglQuote(r.quoteId);

                detail = await PortalApi.get(url);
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
    }
};