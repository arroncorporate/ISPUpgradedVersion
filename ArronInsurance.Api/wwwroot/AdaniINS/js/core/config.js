window.PortalConfig = Object.freeze({
  apiBaseUrl: "", // Same-origin API. Change only if API is hosted elsewhere.
  endpoints: {
      // rfqs: "/api/cgl/insurance-company/rfqs",
      rfqs: "/api/insurance-company-rfq/rfqs?productCode=ALL",
    cglQuote: id => `/api/cgl/quotes/${encodeURIComponent(id)}`,
    cglClauses: "/api/cgl/lookups/clauses?type=Clause",
      cglSpecialRequirements: "/api/cgl/lookups/clauses?type=SpecialRequirement",
      saveCglResponse: assignmentId =>
          `/api/cgl/insurance-company/rfqs/${encodeURIComponent(assignmentId)}/response`,
      getCglResponse: assignmentId =>
          `/api/cgl/insurance-company/rfqs/${encodeURIComponent(assignmentId)}/response`,
  },
  loginUrl: "./login.html",
  logoutUrl: null // Set this to the real server logout endpoint when available.
});
