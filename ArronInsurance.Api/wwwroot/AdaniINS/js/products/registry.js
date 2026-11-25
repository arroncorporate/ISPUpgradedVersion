// Product registry: every product has an isolated renderer module.
// Add a product by creating js/products/<code>.js and registering it here.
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

            document.getElementById("rfqNo").textContent =
                detail.uniqueNumber || record.quoteNumber;

            document.getElementById("customerName").textContent =
                detail.insuredName || record.customer;

            await ProductIAR.render(record, detail);

            PortalRouter.navigate("rfqDetail");
        }
    },
  CGL: ProductCGL
  // Example future registrations:
  // EAR: ProductEAR, MARINE: ProductMarine, SAT: ProductSAT, PEEI: ProductPEEI
};
