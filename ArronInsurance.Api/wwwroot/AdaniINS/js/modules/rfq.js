window.PortalRfq = {
    records: [],

    // Loads every assigned RFQ. When the combined "ALL" request fails on the server (for example one product's
    // rows cannot be read), each product is requested separately so the healthy ones still show,
    // and the products that failed are reported.
    async fetchRows() {
        const toRows = data => Array.isArray(data) ? data : (data?.data || data?.items || []);

        this.failedProducts = [];

        try {
            return toRows(await PortalApi.get(PortalConfig.endpoints.rfqs));
        } catch (allError) {
            console.warn("Combined RFQ request failed, loading product by product:", allError);

            // An older API only accepts ALL, IAR and CGL; a 400 "Invalid product code" is skipped, not reported.
            const codes = ["IAR", "CGL", "PEEI", "SAT", "MARINE", "EAR"];
            const base = PortalConfig.endpoints.rfqs.replace(/productCode=[^&]*/i, "productCode=");
            const results = await Promise.allSettled(
                codes.map(code => PortalApi.get(base + encodeURIComponent(code))));

            const rows = [];
            const failed = [];
            this.failedProducts = failed;
            results.forEach((result, i) => {
                if (result.status === "fulfilled") {
                    rows.push(...toRows(result.value));
                } else if (result.reason?.status === 400) {
                    console.info(`Product ${codes[i]} is not supported by the RFQ API yet - skipped.`);
                } else {
                    console.error(`RFQ load failed for ${codes[i]}:`, result.reason);
                    failed.push(codes[i]);
                }
            });

            // nothing could be read at all (every product failed) -> report the original error
            if (failed.length && !results.some(result => result.status === "fulfilled")) throw allError;
            if (failed.length) {
                PortalUtils.showMessage(`Some RFQs could not be loaded (${failed.join(", ")}). Showing the rest.`);
            }
            return rows;
        }
    },

    async load() {
        const body = document.getElementById("rfqListRows");
        if (!body) return;

        body.innerHTML = '<tr><td colspan="9">Loading RFQs...</td></tr>';

        try {
            const rows = await this.fetchRows();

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

                    product: (code => code.startsWith("MARINE") ? "MARINE" : (code === "EAR" || code.startsWith("EAR_") || code.startsWith("ENGINEERING")) ? "EAR" : code)(String(
                        q.productCode ?? q.ProductCode ?? q.product ?? "CGL"
                    ).toUpperCase()),

                    period: q.period ?? q.policyPeriod ?? "",

                    sumInsured: q.sumInsured ?? q.limit ?? "",

                    // status: q.status ?? "New",
                    status: r.status ?? r.Status ?? q.status ?? q.Status ?? "New",

                    raw: q
                };
            });

            this.render();

            // PEEI / SAT rows can arrive without quote number / insured / period / sum insured.
            // Fill them from the product's own quotation API, then redraw the grid.
            await this.enrichRecords();

        } catch (e) {
            console.error("RFQ load failed", e);

            body.innerHTML =
                '<tr><td colspan="9">Unable to load RFQs. Check login/token and API access.</td></tr>';

            PortalUtils.showMessage(`RFQ loading failed: ${e.message}`);
        }
    },

    async enrichRecords() {
        const incomplete = r => !r.quoteNumber || !r.customer || !r.period || !r.sumInsured;
        const targets = this.records.filter(r =>
            (r.product === "PEEI" || r.product === "SAT" || r.product === "IAR" || r.product === "MARINE" || r.product === "EAR") && incomplete(r));
        if (!targets.length) return;

        const formatDate = value => {
            if (!value) return "";
            const [year, month, day] = String(value).slice(0, 10).split("-").map(Number);
            if (!year || !month || !day) return String(value);
            return new Date(Date.UTC(year, month - 1, day)).toLocaleDateString("en-GB", {
                day: "2-digit", month: "short", year: "numeric", timeZone: "UTC"
            }).replace(/ /g, "-");
        };

        await Promise.allSettled(targets.map(async r => {
            if (r.product === "PEEI") {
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
                return;
            }

            if (r.product === "MARINE") {
                if (!r.quoteId || !r.quotationId) {
                    console.warn("MARINE RFQ row has no quoteId/quotationId, cannot load details:", r.raw);
                    return;
                }
                const marine = await PortalApi.get(
                    `/api/marine/view-marine-quotation/${encodeURIComponent(r.quoteId)}` +
                    `?quotationId=${encodeURIComponent(r.quotationId)}`
                );
                if (!marine) return;
                const pick = (obj, key) => {
                    if (!obj || typeof obj !== "object") return null;
                    const k = Object.keys(obj).find(x => x.toLowerCase() === key.toLowerCase());
                    return k ? obj[k] : null;
                };
                const start = pick(marine.details, "Marine_policy_period");
                const end = pick(marine.details, "Marine_policy_period_too");
                const si = pick(marine.details, "Marine_Total_Sum_Insured") ?? pick(marine.details, "Marine_Amount");
                r.quoteNumber = r.quoteNumber || pick(marine.header, "Marine_QuoteNumber") || "";
                r.customer = r.customer || pick(marine.header, "Marine_InsuredName") || "";
                r.period = r.period || (start && end && new Date(end) > new Date("1800-01-01")
                    ? `${formatDate(start)} to ${formatDate(end)}`
                    : (start ? `${formatDate(start)} to Till the end of transit` : ""));
                r.sumInsured = r.sumInsured || (si != null
                    ? new Intl.NumberFormat("en-IN", { maximumFractionDigits: 2 }).format(si) : "");
                return;
            }

            if (r.product === "EAR") {
                if (!r.quoteId || !r.quotationId) {
                    console.warn("EAR RFQ row has no quoteId/quotationId, cannot load details:", r.raw);
                    return;
                }
                const ear = await PortalApi.get(
                    `/EngineeringAboveGenerateSlip/CompareData?quoteId=${encodeURIComponent(r.quoteId)}` +
                    `&quotationId=${encodeURIComponent(r.quotationId)}&productId=0`
                );
                if (!ear) return;
                r.quoteNumber = r.quoteNumber || ear.uniqueNumber || "";
                r.customer = r.customer || ear.insuredName || "";
                r.period = r.period || ear.policyPeriod || "";
                r.sumInsured = r.sumInsured || (ear.totalSI != null
                    ? new Intl.NumberFormat("en-IN", { maximumFractionDigits: 2 }).format(ear.totalSI) : "");
                return;
            }

            if (r.product === "IAR") {
                if (!r.quoteId || !r.quotationId) return;
                const iar = await PortalApi.get(
                    `/api/generate-slip?quoteId=${encodeURIComponent(r.quoteId)}` +
                    `&quotationId=${encodeURIComponent(r.quotationId)}&productId=0`
                );
                if (!iar || iar.errorMessage) return;
                r.quoteNumber = r.quoteNumber || iar.uniqueNumber || "";
                r.customer = r.customer || iar.insuredName || "";
                return;
            }

            // SAT only keys off the quotation id.
            const satId = r.quotationId || r.quoteId;
            if (!satId) {
                console.warn("SAT RFQ row has no quotationId, cannot load details:", r.raw);
                return;
            }
            const quote = await PortalApi.get(`/api/sat/quotes/${encodeURIComponent(satId)}`);
            if (!quote) return;
            r.quoteNumber = r.quoteNumber || quote.quoteNumber || "";
            r.customer = r.customer || quote.insuredName || "";
            r.period = r.period || (quote.periodFrom && quote.periodTo
                ? `${formatDate(quote.periodFrom)} to ${formatDate(quote.periodTo)}` : "");
            r.sumInsured = r.sumInsured || (quote.sumInsured != null
                ? new Intl.NumberFormat("en-IN", { maximumFractionDigits: 2 }).format(quote.sumInsured) : "");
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
            (this.failedProducts?.length
                ? `<tr><td colspan="9">Unable to load ${U.esc(this.failedProducts.join(", "))} RFQs (server error). ` +
                `Please check the API log and try again.</td></tr>`
                : '<tr><td colspan="9">No RFQs found.</td></tr>');

        body.querySelectorAll("[data-open-rfq]").forEach(button => {
            button.addEventListener("click", () => {
                this.open(button.dataset.openRfq);
            });
        });
    },

    // Empties the shared RFQ detail view (IAR / PEEI / SAT / MARINE) before a product fills it.
    clearSharedView() {
        ["iarRows", "iarAddonsRows", "iarClausesRows", "iarSpecialConditions", "iarNotes",
            "annexureRows", "iarPremiumSummary", "claimsSections"].forEach(id => {
                const element = document.getElementById(id);
                if (element) element.innerHTML = "";
            });
        ["premiumInclGst", "bagicCapacity", "overallRemark"].forEach(id => {
            const element = document.getElementById(id);
            if (element) element.value = "";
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


            if (r.product === "IAR" || r.product === "PEEI" || r.product === "SAT" || r.product === "MARINE" || r.product === "EAR") {

                // Populate RFQ header details (IAR, PEEI, SAT, MARINE and EAR share the rfqDetail view)
                document.getElementById("rfqNo").textContent =
                    r.quoteNumber || "-";

                document.getElementById("customerName").textContent =
                    r.customer || "-";

                document.getElementById("iarReceivedDate").textContent =
                    r.received || detail?.receivedDate || detail?.sentDate || "-";

                document.getElementById("iarPolicyPeriod").textContent =
                    r.period || detail?.policyPeriod || detail?.period || "-";

                // Start from a blank view so nothing from the previously opened RFQ is shown.
                this.clearSharedView();

                // A product that cannot load some of its data still opens (blank fields) instead of failing.
                try {
                    await window.ProductRegistry[r.product].render(r, detail);
                } catch (renderError) {
                    console.error(`${r.product} RFQ view failed`, renderError);
                    U.showMessage(`${r.product} details could not be fully loaded.`);
                }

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