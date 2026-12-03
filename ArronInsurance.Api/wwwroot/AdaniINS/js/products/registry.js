// Product registry: every product has an isolated renderer module.
// Add a product by creating js/products/<code>.js and registering it here.

// The IAR and PEEI products share the #rfqView page. This switches its product-specific labels.
function setRfqViewLabels(code, title) {
    const view = document.getElementById("rfqView");
    if (!view) return;

    const h1 = view.querySelector(".page-heading h1");
    if (h1) h1.textContent = `RFQ Details – ${title}`;

    const tabNames = [`1. RFQ-${code}`, `2. ${code} Annexure 1`, `3. ${code} Claim exp.`];
    const tabs = view.querySelectorAll(".tabs .tab");
    tabs.forEach((tab, i) => {
        if (tabNames[i]) tab.textContent = tabNames[i];
        tab.classList.toggle("active", i === 0);
    });
    view.querySelectorAll(".tab-panel").forEach((panel, i) => {
        panel.classList.toggle("active", i === 0);
    });

    const annexureTitle = view.querySelector("#annexure .section-title");
    if (annexureTitle) annexureTitle.textContent = `${code} ANNEXURE 1 - Location Wise Sum Insured`;
}

window.ProductRegistry = {
    IAR: {
        async render(record) {
            const quoteId = record.quoteId;
            const quotationId = record.quotationId;

            if (!quoteId || !quotationId) {
                throw new Error("IAR Quote ID or Quotation ID is missing.");
            }

            const url =
                `/api/generate-slip?quoteId=${encodeURIComponent(quoteId)}` +
                `&quotationId=${encodeURIComponent(quotationId)}` +
                `&productId=0`;

            const detail = await PortalApi.get(url);

            if (!detail || detail.errorMessage) {
                throw new Error(detail?.errorMessage || "Unable to load IAR quotation.");
            }

            setRfqViewLabels("IAR", "Industrial All Risk (IAR)");

            document.getElementById("rfqNo").textContent =
                detail.uniqueNumber || record.quoteNumber;

            document.getElementById("customerName").textContent =
                detail.insuredName || record.customer;

            await ProductIAR.render(record, detail);
            // rfq.js navigates to "rfqDetail" after render.
        }
    },

    PEEI: {
        async render(record) {
            const quoteId = record.quoteId;
            const quotationId = record.quotationId;

            if (!quoteId || !quotationId) {
                throw new Error("PEEI Quote ID or Quotation ID is missing.");
            }

            const url =
                `/api/peei/slip?quoteId=${encodeURIComponent(quoteId)}` +
                `&quotationId=${encodeURIComponent(quotationId)}`;

            const detail = await PortalApi.get(url);

            if (!detail || detail.errorMessage || detail.message && !detail.insuredName) {
                throw new Error(detail?.errorMessage || detail?.message || "Unable to load PEEI quotation.");
            }

            setRfqViewLabels("PEEI", "PEEI");

            await ProductPEEI.render(record, detail);
            // rfq.js navigates to "rfqDetail" after render.
        }
    },

    CGL: ProductCGL
    // Example future registrations:
    // EAR: ProductEAR, MARINE: ProductMarine, SAT: ProductSAT
};